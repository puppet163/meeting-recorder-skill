using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// Only the launching process receives the capability URL. Never put it in WMI arguments or a file.
static class WebLaunch {
    class Address { public string url {get;set;} }
    static string pipe;
    internal static void Serve(string[] a){
        if(a[0]=="--web-child"){
            if(a.Length!=2 || !Regex.IsMatch(a[1],@"^MeetingWeb-[0-9a-f]{32}\z")) throw new Exception("启动参数无效");
            pipe=a[1];
        }
        AgentJobs.Start();
        MeetingWeb.Run(a);
    }
    internal static void Ready(string url){
        if(pipe==null){Store.Tell(new{url});Console.Out.Flush();return;}
        using(var c=new NamedPipeClientStream(".",pipe,PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Identification)){
            c.Connect(5000);
            using(var writer=new StreamWriter(c,Store.Utf))writer.WriteLine(Store.Json(new{url}));
        }
    }
    internal static string Open(){
        string name="MeetingWeb-"+Guid.NewGuid().ToString("N");
        var acl=new PipeSecurity();
        acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
        using(var server=new NamedPipeServerStream(name,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl)){
            string exe=Store.Local(Path.Combine(Store.Home,"meeting.exe"));
            if(!File.Exists(exe))throw new Exception("请把 meeting.exe 放在桌面程序旁边");
            using(var wmi=new ManagementClass("Win32_Process"))
            using(var startup=new ManagementClass("Win32_ProcessStartup").CreateInstance()){
                var p=wmi.GetMethodParameters("Create");
                p["CommandLine"]="\""+exe+"\" --web-child "+name;
                p["CurrentDirectory"]=Store.Home;
                startup["ShowWindow"]=(ushort)0;
                var vars=new System.Collections.Generic.List<string>{"MEETING_HOME="+Store.Root,"MEETING_MODELS="+Store.Models};
                foreach(var key in new[]{"SystemRoot","USERPROFILE","LOCALAPPDATA","APPDATA","TEMP","TMP","PATH","ProgramData","ProgramFiles","PROCESSOR_ARCHITECTURE","COMSPEC","PATHEXT","CODEX_HOME","HTTP_PROXY","HTTPS_PROXY","NO_PROXY","ALL_PROXY"}){
                    string value=Environment.GetEnvironmentVariable(key);
                    if(!String.IsNullOrEmpty(value))vars.Add(key+"="+value);
                }
                startup["EnvironmentVariables"]=vars.ToArray();
                p["ProcessStartupInformation"]=startup;
                if((uint)wmi.InvokeMethod("Create",p,null)["ReturnValue"]!=0)throw new Exception("无法启动独立网页服务，请用 web 前台运行");
            }
            var connection=server.BeginWaitForConnection(null,null);
            if(!connection.AsyncWaitHandle.WaitOne(13000))throw new Exception("未收到网页地址，请用 web 前台运行");
            server.EndWaitForConnection(connection);
            using(var reader=new StreamReader(server,Store.Utf)){
                var data=reader.ReadLineAsync();
                if(!data.Wait(5000))throw new Exception("网页服务没有响应");
                var a=Store.Parse<Address>(data.Result);
                if(!Regex.IsMatch(a.url,@"^http://127\.0\.0\.1:[0-9]{1,5}/#[A-Za-z0-9_=+/-]{24,180}\z"))throw new Exception("网页地址无效");
                return a.url;
            }
        }
    }
}
