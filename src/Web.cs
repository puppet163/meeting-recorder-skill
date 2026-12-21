using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

static class MeetingWeb
{
    // GET / serves the embedded page. POST /api/<op> requires the exact Origin,
    // X-Meeting-Token and a JSON object encoded as UTF-8. Errors return {error}.
    // detail accepts {id,feed,offset,revision}. Feed is text, translation, or empty.
    // Use lines.next and lines.revision on the next poll. Clear the feed on lines.reset.
    // local accepts {id,mode} for rules/minutes or {mode:"analysis",scope,question}.
    // Poll local-status for its results and jobs for the separate Agent queue.
    public static void Run(string[] a)
    {
        new Server().Run();
    }

    sealed class Server
    {
        const int HeaderLimit = 16384;
        const int BodyLimit = 262144;
        const int FeedLimit = 65536;
        const int IdleMinutes = 30;
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        static readonly string[] Api = {
            "list", "detail", "notes", "start", "pause", "resume", "stop", "export",
            "roster", "roster-import", "speaker-lines", "speaker-label", "speaker-remember",
            "speaker-preview", "speaker-apply", "speaker-undo",
            "route", "local", "local-status", "jobs", "enqueue", "retry", "cancel", "exit"
        };

        readonly string token = Secret();
        readonly string nonce = Secret();
        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<LocalWork> local = new List<LocalWork>();
        long lastRequest;
        int connections, mutations;
        bool starting;
        bool quitting;
        string host, origin;
        byte[] page;

        public void Run()
        {
            string icon;
            using (var image = Assembly.GetExecutingAssembly().GetManifestResourceStream("Meeting.png"))
            using (var buffer = new MemoryStream())
            {
                image.CopyTo(buffer);
                icon = Convert.ToBase64String(buffer.ToArray());
            }
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Web.html"))
            {
                if (resource == null) throw new Exception("缺少内嵌的 Web.html");
                using (var reader = new StreamReader(resource, StrictUtf8))
                    page = Store.Utf.GetBytes(reader.ReadToEnd().Replace("__WEB_NONCE__", nonce).Replace("__MEETING_ICON__", icon));
            }

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Server.ExclusiveAddressUse = true;
            listener.Start(24);
            try
            {
                host = "127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                origin = "http://" + host;
                WebLaunch.Ready(origin + "/#" + token);
                lock (gate) lastRequest = clock.ElapsedMilliseconds;

                while (true)
                {
                    lock (gate)
                    {
                        if (quitting || (!Busy() && clock.ElapsedMilliseconds - lastRequest >= IdleMinutes * 60000L))
                            break;
                    }
                    if (!listener.Pending())
                    {
                        Thread.Sleep(75);
                        continue;
                    }
                    var client = listener.AcceptTcpClient();
                    if (Interlocked.Increment(ref connections) > 12)
                    {
                        client.Close();
                        Interlocked.Decrement(ref connections);
                        continue;
                    }
                    ThreadPool.QueueUserWorkItem(_ => Serve(client));
                }
            }
            finally { listener.Stop(); }
        }

        bool Busy()
        {
            return AgentJobs.Busy || mutations != 0 || local.Any(x => x.state == "处理中");
        }

        void Serve(TcpClient client)
        {
            bool mutation = false;
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 4000;
                    var wire = client.GetStream();
                    try
                    {
                        var input = new BufferedStream(wire, 4096);
                        var req = ReadHeaders(input, Stopwatch.StartNew());
                        if (req.Header("Host") != host)
                            throw new Rejection(403, "请求地址不受信任");
                        string source = req.Header("Origin");
                        if (source != null && source != origin)
                            throw new Rejection(403, "拒绝跨域请求");
                        if (req.Method == "GET" && req.Path == "/" && req.Length == 0)
                        {
                            Send(wire, 200, "text/html; charset=utf-8", page);
                            return;
                        }

                        if (!req.Path.StartsWith("/api/", StringComparison.Ordinal) ||
                            !Api.Contains(req.Path.Substring(5)))
                            throw new Rejection(404, "接口不存在");
                        if (req.Method != "POST") throw new Rejection(405, "接口只接受 POST");
                        var site = req.Header("Sec-Fetch-Site");
                        if (source != origin || (site != null && site != "same-origin") ||
                            !MatchesToken(req.Header("X-Meeting-Token")))
                            throw new Rejection(403, "网页会话未授权，请使用启动链接");
                        var type = req.Header("Content-Type");
                        if (!String.Equals(type, "application/json", StringComparison.OrdinalIgnoreCase) &&
                            !String.Equals(type, "application/json; charset=utf-8", StringComparison.OrdinalIgnoreCase))
                            throw new Rejection(415, "请求须使用 UTF-8 JSON");
                        var body = ReadBody(input, req.Length);
                        string op = req.Path.Substring(5);
                        lock (gate)
                        {
                            if (quitting) throw new Rejection(409, "浏览器服务正在退出");
                            lastRequest = clock.ElapsedMilliseconds;
                            mutation = op.StartsWith("speaker-",StringComparison.Ordinal) || op=="roster-import" ||
                                op == "start" || op == "pause" || op == "resume" || op == "stop" ||
                                op == "export" || op == "local" || op == "enqueue" || op == "retry" || op == "cancel";
                            if (mutation) mutations++;
                        }
                        if (op == "exit")
                        {
                            lock (gate)
                            {
                                if (Busy()) throw new Rejection(409, "请等待正在处理的操作完成");
                                Json(wire, 200, new { ok = true });
                                quitting = true;
                            }
                            return;
                        }
                        object result;
                        try { result = Dispatch(op, body); }
                        catch (Rejection) { throw; }
                        catch (Exception e) { throw new Rejection(400, PublicError(e)); }
                        Json(wire, 200, result);
                    }
                    catch (Rejection e) { Json(wire, e.Code, new { error = e.Message }); }
                    catch (IOException) { }
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            finally
            {
                if (mutation) lock (gate) mutations--;
                Interlocked.Decrement(ref connections);
            }
        }

        static string PublicError(Exception error)
        {
            if (error is WebException) return "本机模型连接失败，请检查设置和运行状态";
            if (error is IOException || error is UnauthorizedAccessException)
                return "本机文件暂时无法读取或写入，请稍后重试";
            return error.Message;
        }

        object Dispatch(string op, Dictionary<string, object> body)
        {
            string id = Field(body, "id", 120);
            switch (op)
            {
                case "roster":
                    return Speakers.Roster().Select(p => new { p.name, p.role }).ToArray();
                case "roster-import":
                    return new { added = Speakers.Import(Field(body,"text",64000)) };
                case "speaker-lines":
                    return Speakers.Lines(id);
                case "speaker-label":
                case "speaker-remember":
                    int line;
                    if(!int.TryParse(Field(body,"line",10),out line) || line < 1)
                        throw new Exception("请选择一段完整发言");
                    string result=Speakers.Assign(id,line,Field(body,"name",40),Field(body,"role",40),op=="speaker-remember");
                    return new { message=result };
                case "speaker-preview":
                    return Speakers.Preview(id);
                case "speaker-apply":
                    string[] selected=Field(body,"lines",64000).Split(',');
                    int[] ids=new int[selected.Length];
                    for(int j=0;j<ids.Length;j++)
                        if(!Int32.TryParse(selected[j],out ids[j])||ids[j]<1)throw new Exception("请选择有效的建议");
                    return new { count=Speakers.Apply(id,Field(body,"revision",200),ids) };
                case "speaker-undo":
                    return new { count=Speakers.Undo(id) };
                case "route": return new{mode=AgentJobs.Mode()};
                case "list":
                    return Store.Ids().Select(key => {
                        try { return new { id = key, title = Store.Title(key), state = Store.State(key) }; }
                        catch (Exception) { return new { id = key, title = key, state = "不可读" }; }
                    }).ToArray();
                case "detail": return Detail(id, body);
                case "notes":
                    var notes = Store.ReadNotes(id);
                    return new { text = notes.Text, stale = notes.Stale, status = notes.Status };
                case "start":
                    return Start(Field(body, "title", 80));
                case "pause":
                case "resume":
                case "stop":
                    string state = Store.State(id);
                    if ((op == "pause" && state != "录音中") ||
                        (op == "resume" && state != "已暂停") ||
                        (op == "stop" && state != "录音中" && state != "已暂停"))
                        throw new Exception("当前会议状态不支持此操作");
                    Store.New(Store.P(id, "ctl-" + Store.Stamp() + "-" + op), op);
                    return new { requested = op };
                case "export":
                    string format = Field(body, "format", 4);
                    if (format != "html" && format != "docx" && format != "pdf")
                        throw new Exception("仅支持 Word、PDF 和 HTML");
                    return new { path = format == "html" ? Minutes.Html(id) : Store.Export(id, format) };
                case "local": return QueueLocal(id, body);
                case "local-status":
                    lock (gate) return local.Select(x => x.Snapshot()).ToArray();
                case "jobs": return AgentJobs.Web(op, "", "", "");
                case "enqueue":
                    if (id != "") RequireComplete(id);
                    return AgentJobs.Web(op, id, id == "" ? Scope(body) : "",
                        id == "" ? Question(body) : "");
                case "retry":
                    return AgentJobs.Web(op, JobId(id), "", "");
                case "cancel": return AgentJobs.Web(op, JobId(id), "", "");
                default: throw new Rejection(404, "接口不存在");
            }
        }

        static void RequireComplete(string id)
        {
            if (Store.State(id) != "已完成") throw new Exception("请先结束录音并等待整理完成");
        }

        object Start(string title)
        {
            title = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (title.Any(Char.IsControl)) throw new Exception("标题含无效字符");
            lock (gate)
            {
                if (quitting || starting) throw new Rejection(409, "正在处理启动请求");
                starting = true;
            }
            try
            {
                string exe = Store.Local(Path.Combine(Store.Home, "meeting.exe"));
                if (!File.Exists(exe)) throw new Exception("缺少本机命令行入口");
                var start = new ProcessStartInfo(exe, "start " + QuoteArgument(title)) {
                    WorkingDirectory = Store.Home, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, StandardOutputEncoding = Store.Utf
                };
                using (var process = Process.Start(start))
                {
                    if (!process.WaitForExit(25000))
                        throw new Exception("等待录音窗口超时，请先刷新会议列表确认状态");
                    string id = "", state = "", error = "";
                    string line;
                    while ((line = process.StandardOutput.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        var result = Store.Parse<Dictionary<string, object>>(line);
                        if (result.ContainsKey("id")) id = Field(result, "id", 120);
                        if (result.ContainsKey("state")) state = Field(result, "state", 40);
                        if (result.ContainsKey("error")) error = Field(result, "error", 2048);
                    }
                    if (process.ExitCode != 0 || !Store.Valid(id))
                        throw new Exception(error == "" ? "尚未确认录音已开始，请刷新会议列表" : error);
                    return new { id = id, state = state };
                }
            }
            finally { lock (gate) starting = false; }
        }

        static string QuoteArgument(string value)
        {
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                quoted.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
                quoted.Append(ch);
                slashes = 0;
            }
            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }

        static object Detail(string id, Dictionary<string, object> body)
        {
            string title = Store.Title(id);
            string state = Store.State(id);
            string feed = Field(body, "feed", 12);
            string wav = Store.P(id, "录音.wav");
            long seconds = 0;
            var peaks = new int[48];
            if (File.Exists(wav))
            {
                using (var stream = File.Open(wav, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long samples = Math.Max(0, stream.Length - 44) / 2;
                    seconds = samples / 16000;
                    var buffer = new byte[256];
                    for (int i = 0; i < peaks.Length && samples > 0; i++)
                    {
                        stream.Position = 44 + 2 * (samples * i / peaks.Length);
                        int count = stream.Read(buffer, 0, buffer.Length);
                        for (int j = 0; j + 1 < count; j += 2)
                            peaks[i] = Math.Max(peaks[i], Math.Abs((int)BitConverter.ToInt16(buffer, j)));
                    }
                }
            }
            object lines = null;
            if (feed == "text" || feed == "translation")
            {
                object rawOffset;
                long offset = 0;
                if (body.TryGetValue("offset", out rawOffset) &&
                    (!Int64.TryParse(Convert.ToString(rawOffset, CultureInfo.InvariantCulture), out offset) || offset < 0))
                    throw new Exception("字幕位置无效");
                bool stable = state != "录音中" && state != "已暂停" && state != "整理中" &&
                    state != "转写中" && state != "准备中" && state != "正在启动";
                lines = Feed(id, feed == "text" ? "逐字稿.txt" : "译文.txt", offset,
                    Field(body, "revision", 24), stable);
            }
            else if (feed != "") throw new Exception("字幕类型无效");
            return new { id = id, title = title, state = state, warning = CaptureHealth.Read(id,state), seconds = seconds, peaks = peaks, lines = lines };
        }

        // Live appends keep the file identity. Relabeling atomically replaces it,
        // so other tabs must discard their old byte offsets even for equal-length names.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct FileIdentity {
            public uint attributes, creationLow, creationHigh, accessLow, accessHigh,
                writeLow, writeHigh, volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out FileIdentity info);

        static string LiveRevision(FileStream stream, string path)
        {
            FileIdentity info;
            return GetFileInformationByHandle(stream.SafeFileHandle, out info)
                ? info.indexHigh.ToString("x8") + info.indexLow.ToString("x8")
                : File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture);
        }

        static object Feed(string id, string name, long offset, string previous, bool stable)
        {
            string path = Store.P(id, name);
            if (!File.Exists(path)) return new { text = "", next = 0L, reset = offset != 0, revision = "" };
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = stream.Length;
                string revision = stable ? File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture) : LiveRevision(stream,path);
                bool reset = offset > length || (offset != 0 && previous != revision);
                if (reset) offset = 0;
                stream.Position = offset;
                var bytes = new byte[(int)Math.Min(FeedLimit, length - offset)];
                int count = 0, n;
                while (count < bytes.Length && (n = stream.Read(bytes, count, bytes.Length - count)) > 0) count += n;
                if (count == FeedLimit)
                {
                    int newline = Array.LastIndexOf(bytes, (byte)'\n', count - 1);
                    if (newline >= 0) count = newline + 1;
                }
                while (count > 0)
                {
                    try
                    {
                        string text = StrictUtf8.GetString(bytes, 0, count);
                        return new { text = text, next = offset + count, reset = reset, revision = revision };
                    }
                    catch (DecoderFallbackException)
                    {
                        // An append or a page boundary can end mid-character.
                        if (bytes.Length - count >= 3)
                        {
                            string text = Store.Utf.GetString(bytes, 0, count);
                            return new { text = text, next = offset + count, reset = reset, revision = revision };
                        }
                        count--;
                    }
                }
                return new { text = "", next = offset, reset = reset, revision = revision };
            }
        }

        object QueueLocal(string id, Dictionary<string, object> body)
        {
            string mode = Field(body, "mode", 8);
            string scope = "", question = "";
            if (mode == "analysis") { scope = Scope(body); question = Question(body); }
            else if (mode == "minutes" || mode == "rules") RequireComplete(id);
            else throw new Exception("本机任务类型无效");

            var work = new LocalWork {
                job = Guid.NewGuid().ToString("N"), id = mode == "analysis" ? "" : id,
                kind = mode == "analysis" ? "分析" : "纪要", state = "处理中",
                message = mode == "rules" ? "规则摘录 · 未处理" : "本机 AI", result = ""
            };
            lock (gate)
            {
                if (quitting || local.Any(x => x.state == "处理中"))
                    throw new Rejection(409, "已有本机任务正在处理");
                local.Insert(0, work);
                if (local.Count > 10) local.RemoveAt(10);
                ThreadPool.QueueUserWorkItem(_ => CompleteLocal(work, mode, scope, question));
                return work.Snapshot();
            }
        }

        void CompleteLocal(LocalWork work, string mode, string scope, string question)
        {
            string result = "", error = "";
            try
            {
                var settings = mode == "rules" ? null : Store.Load();
                if (settings != null && (settings.port < 1 || settings.port > 65535 || String.IsNullOrWhiteSpace(settings.model)))
                    throw new Exception("请先在桌面设置本机模型端口和模型名");
                string path = mode == "analysis"
                    ? LocalAI.Analyze(scope, question, settings)
                    : Minutes.Make(work.id, settings, null);
                result = Store.Read(path);
            }
            catch (Exception e) { error = PublicError(e); }
            lock (gate)
            {
                work.result = result;
                work.state = error == "" ? "已完成" : "失败";
                if (error != "") work.message = error;
                else if (mode != "analysis") work.message = Minutes.Status(result);
                lastRequest = clock.ElapsedMilliseconds;
            }
        }

        static string Field(Dictionary<string, object> body, string key, int max)
        {
            object value;
            if (!body.TryGetValue(key, out value)) return "";
            var text = value as string;
            if (text == null || text.Length > max) throw new Exception("字段无效或过长");
            return text;
        }

        static string Scope(Dictionary<string, object> body)
        {
            string scope = Field(body, "scope", 800).Trim();
            if (scope == "") throw new Exception("请填写会议范围");
            if (Store.Scope(scope).Length == 0) throw new Exception("该范围内没有会议");
            return scope;
        }

        static string Question(Dictionary<string, object> body)
        {
            string question = Field(body, "question", 2000).Trim();
            if (question == "") throw new Exception("请填写分析问题");
            return question;
        }

        static string JobId(string id)
        {
            if (id == "" || id == "." || id == ".." ||
                id.Any(ch => !(ch >= 'a' && ch <= 'z' || ch >= 'A' && ch <= 'Z' ||
                               ch >= '0' && ch <= '9' || ch == '-' || ch == '_')))
                throw new Exception("任务编号无效");
            return id;
        }

        static string Secret()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        bool MatchesToken(string supplied)
        {
            if (supplied == null || supplied.Length != token.Length) return false;
            int different = 0;
            for (int i = 0; i < token.Length; i++) different |= token[i] ^ supplied[i];
            return different == 0;
        }

        static Request ReadHeaders(Stream stream, Stopwatch elapsed)
        {
            var bytes = new List<byte>();
            while (bytes.Count < HeaderLimit && elapsed.ElapsedMilliseconds < 3000)
            {
                int value = stream.ReadByte();
                if (value < 0) throw new IOException();
                if (value > 126 || (value < 32 && value != '\r' && value != '\n' && value != '\t'))
                    throw new Rejection(400, "请求格式无效");
                bytes.Add((byte)value);
                int i = bytes.Count - 1;
                if (i >= 3 && bytes[i - 3] == '\r' && bytes[i - 2] == '\n' &&
                    bytes[i - 1] == '\r' && bytes[i] == '\n') break;
            }
            if (bytes.Count >= HeaderLimit || elapsed.ElapsedMilliseconds >= 3000)
                throw new Rejection(400, "请求头过长或超时");
            var lines = Encoding.ASCII.GetString(bytes.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var parts = lines[0].Split(' ');
            if (parts.Length != 3 || parts[2] != "HTTP/1.1")
                throw new Rejection(400, "请求格式无效");
            var req = new Request { Method = parts[0], Path = parts[1] };
            for (int i = 1; i < lines.Length - 2; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon < 1) throw new Rejection(400, "请求头无效");
                string name = lines[i].Substring(0, colon);
                if (name.Any(ch => !(Char.IsLetterOrDigit(ch) || ch == '-')) ||
                    req.Headers.ContainsKey(name))
                    throw new Rejection(400, "请求头无效或重复");
                req.Headers.Add(name, lines[i].Substring(colon + 1).Trim(' ', '\t'));
            }
            if (req.Header("Transfer-Encoding") != null || req.Header("Expect") != null)
                throw new Rejection(400, "请求传输格式不受支持");
            string length = req.Header("Content-Length");
            if (length != null && (length.Length == 0 || length.Any(c => c < '0' || c > '9') ||
                !Int32.TryParse(length, out req.Length) || req.Length > BodyLimit))
                throw new Rejection(413, "请求体超出限制或长度无效");
            return req;
        }

        static Dictionary<string, object> ReadBody(Stream stream, int length)
        {
            var bytes = new byte[length];
            var elapsed = Stopwatch.StartNew();
            int count = 0;
            while (count < length && elapsed.ElapsedMilliseconds < 3000)
            {
                int n = stream.Read(bytes, count, length - count);
                if (n == 0) break;
                count += n;
            }
            if (count != length || length == 0) throw new Rejection(400, "请求体不完整");
            try
            {
                var body = Store.Parse<Dictionary<string, object>>(StrictUtf8.GetString(bytes));
                if (body != null) return body;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            throw new Rejection(400, "请求体须为 JSON 对象");
        }

        void Json(Stream stream, int code, object body)
        {
            byte[] bytes;
            try { bytes = Store.Utf.GetBytes(Store.Json(body)); }
            catch (InvalidOperationException) { throw new Rejection(413, "返回内容过长"); }
            Send(stream, code, "application/json; charset=utf-8", bytes);
        }

        void Send(Stream stream, int code, string type, byte[] bytes)
        {
            string status = code == 200 ? "OK" : code == 403 ? "Forbidden" : code == 404 ? "Not Found" :
                code == 405 ? "Method Not Allowed" : code == 409 ? "Conflict" : code == 413 ?
                "Content Too Large" : code == 415 ? "Unsupported Media Type" : "Bad Request";
            string csp = "default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'; " +
                "script-src 'nonce-" + nonce + "'; style-src 'nonce-" + nonce + "'; connect-src 'self'; img-src data:";
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " " + status +
                "\r\nContent-Type: " + type + "\r\nContent-Length: " + bytes.Length +
                "\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: same-origin" +
                "\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY" +
                "\r\nCross-Origin-Resource-Policy: same-origin" +
                "\r\nContent-Security-Policy: " + csp + "\r\n\r\n");
            stream.Write(head, 0, head.Length);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        sealed class Request
        {
            public string Method, Path;
            public int Length;
            public readonly Dictionary<string, string> Headers =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Header(string name)
            {
                string value;
                return Headers.TryGetValue(name, out value) ? value : null;
            }
        }

        sealed class Rejection : Exception
        {
            public readonly int Code;
            public Rejection(int code, string message) : base(message) { Code = code; }
        }

        sealed class LocalWork
        {
            public string job, id, kind, state, message, result;
            public object Snapshot() { return new { job, id, kind, state, message, result }; }
        }
    }
}
