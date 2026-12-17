using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Windows.Forms;
using System.Globalization;

public class Row {
 public int ms,end; public string who,src,text,tr; public double score;
 public string Time { get { return Store.Time(ms); } }
 public string Display { get { return Time+"  "+who+"  "+text+(String.IsNullOrWhiteSpace(tr)?"":"\r\n           "+tr); } }
}
public class Settings {
 public string previousEngine;
 public int port=0; public string model="",language="英语",source="麦克风",engine="自动"; public bool translate=false;
}
class MeetingNotes {
 public string Text="", Status=Minutes.Unprocessed;
 public bool Stale;
}
public static class Store {
 public static string Home=AppDomain.CurrentDomain.BaseDirectory;
 public static string Root=Local(Environment.GetEnvironmentVariable("MEETING_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalMeeting"));
 public static string Models=Local(Environment.GetEnvironmentVariable("MEETING_MODELS")??(Directory.Exists(Path.Combine(Home,"models"))?Path.Combine(Home,"models"):Path.Combine(Root,"models")));
 public static string Base=Path.Combine(Root,"meetings");
 public static string Local(string p){
  if(!Regex.IsMatch(p,@"^[A-Za-z]:[\\/]")||p.IndexOf(':',2)>=0)throw new Exception("请用本机绝对路径");
  string q=Path.GetFullPath(p);
  if(new DriveInfo(q.Substring(0,3)).DriveType!=DriveType.Fixed)throw new Exception("只接受本机固定磁盘");
  for(string s=q;s!=null;s=Path.GetDirectoryName(s)){
   if((File.Exists(s)||Directory.Exists(s))&&(File.GetAttributes(s)&FileAttributes.ReparsePoint)!=0)throw new Exception("拒绝联接或符号链接");
  }
  return q;
 }
 public static UTF8Encoding Utf=new UTF8Encoding(false);
 public static string Json(object o){return new JavaScriptSerializer{MaxJsonLength=16777216}.Serialize(o);}
 public static T Parse<T>(string s){return new JavaScriptSerializer{MaxJsonLength=16777216}.Deserialize<T>(s);}
 internal static string Digest(string value){
  using(var sha=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Utf.GetBytes(value)));
 }
 internal static T Locked<T>(string path,Func<T> action){
  string key=Digest(Local(path).ToUpperInvariant()).Replace('/','_');
  using(var gate=new Mutex(false,@"Local\MeetingRecorder_"+key)){
   try{gate.WaitOne();}catch(AbandonedMutexException){}
   try{return action();}finally{gate.ReleaseMutex();}
  }
 }
 internal static T Sharing<T>(Func<T> action){
  for(int attempt=0;;attempt++){
   try{return action();}
   catch(IOException e){
    int code=e.HResult&65535;
    if(attempt>=30||(code!=32&&code!=33))throw;
    Thread.Sleep(10);
   }
  }
 }
 internal static FileStream OpenRead(string p){
  return new FileStream(Local(p),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
 }
 public static string Read(string p){
  using(var f=OpenRead(p))using(var r=new StreamReader(f,Utf))return r.ReadToEnd();
 }
 public static void New(string p,string s){using(var f=new FileStream(Local(p),FileMode.CreateNew,FileAccess.Write,FileShare.Read))using(var w=new StreamWriter(f,Utf))w.Write(s);}
 public static void Save(string p,string s){Save(p,s,null);}
 internal static void Save(string p,string s,string backup){
  Local(p);if(backup!=null)Local(backup);
  string tmp=p+"."+Guid.NewGuid().ToString("N")+".part";New(tmp,s);
  Sharing(()=>{
   if(File.Exists(p))File.Replace(tmp,p,backup);else File.Move(tmp,p);
   return true;
  });
 }
 internal static void Restore(string p,string source,string backup){
  string tmp=Local(p+"."+Guid.NewGuid().ToString("N")+".part");
  File.Copy(Local(source),tmp);
  File.SetLastWriteTimeUtc(tmp,DateTime.UtcNow);
  Sharing(()=>{File.Replace(tmp,Local(p),Local(backup));return true;});
 }
 static FileStream OpenAppend(string p){
  return Sharing(()=>new FileStream(p,FileMode.Open,FileAccess.ReadWrite,FileShare.Read|FileShare.Delete));
 }
 static void AppendLine(FileStream f,long originalLength,string s){
  if(originalLength>0){
   f.Position=originalLength-1;
   if(f.ReadByte()!='\n')f.WriteByte((byte)'\n');
  }
  byte[] bytes=Utf.GetBytes(s+"\r\n");f.Write(bytes,0,bytes.Length);
 }
 internal static void Record(string id,Row row){
  string script=P(id,"逐字稿.txt"),segments=P(id,"segments.jsonl");
  string json=Json(row);
  Locked(script,()=>{
   using(var raw=OpenAppend(segments))using(var text=OpenAppend(script)){
    long rawLength=raw.Length,textLength=text.Length;
    try{
     AppendLine(raw,rawLength,json);raw.Flush();
     AppendLine(text,textLength,row.Display);text.Flush();
    }catch{
     text.SetLength(textLength);raw.SetLength(rawLength);throw;
    }
   }
   return true;
  });
 }
 public static void Append(string p,string s){File.AppendAllText(Local(p),s+"\r\n",Utf);}
 public static string Time(int ms){return String.Format("{0:00}:{1:00}:{2:00}",ms/3600000,ms/60000%60,ms/1000%60);}
 public static string Stamp(){return DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);}
 public static string Create(string title){
  string id=Stamp(); string d=Local(Path.Combine(Base,id));Directory.CreateDirectory(d);
  New(Path.Combine(d,"title.txt"),String.IsNullOrWhiteSpace(title)?"会议 "+id.Substring(0,15):title.Replace('\n',' ').Replace('\r',' ').Trim());
  New(Path.Combine(d,"segments.jsonl"),"");New(Path.Combine(d,"逐字稿.txt"),"");New(Path.Combine(d,"state.txt"),"准备中");return id;
 }
 public static bool Valid(string id){return id!=null&&Regex.IsMatch(id,@"^\d{8}-\d{6}-\d{3}-[a-f0-9]{6}\z");}
 public static string D(string id){if(!Valid(id))throw new Exception("会议编号无效");string d=Local(Path.Combine(Base,id));if(!Directory.Exists(d))throw new Exception("未找到会议");return d;}
 public static string P(string id,string f){return Local(Path.Combine(D(id),f));}
 public static string[] Ids(){return Directory.GetDirectories(Local(Base)).Select(x=>Path.GetFileName(x)).Where(Valid).OrderByDescending(x=>x).ToArray();}
 public static string Title(string id){return Read(P(id,"title.txt"));}
 public static string Text(string id){return Read(P(id,"逐字稿.txt"));}
 public static string State(string id){return Recovery.Check(id,Read(P(id,"state.txt")));}
 public static void State(string id,string s){Save(P(id,"state.txt"),s);}
 public static string Last(string id,string glob){return Directory.GetFiles(D(id),glob).OrderByDescending(x=>x).FirstOrDefault();}
 internal static MeetingNotes ReadNotes(string id){
  string prefix=Minutes.Unprocessed+"-";
  string file=Directory.EnumerateFiles(D(id),"*纪要-*.md")
   .Select(path=>new{path,name=Path.GetFileName(path)})
   .Where(item=>item.name.StartsWith("纪要-",StringComparison.Ordinal)||item.name.StartsWith(prefix+"纪要-",StringComparison.Ordinal))
   .OrderByDescending(item=>item.name.StartsWith(prefix,StringComparison.Ordinal)?item.name.Substring(prefix.Length):item.name,StringComparer.Ordinal)
   .Select(item=>item.path).FirstOrDefault();
  if(file==null)return new MeetingNotes();
  string body=Read(file);
  string status=Path.GetFileName(file).StartsWith(prefix,StringComparison.Ordinal)?Minutes.Unprocessed:Minutes.Status(body);
  return new MeetingNotes{Text=String.IsNullOrWhiteSpace(body)?"":Minutes.WithStatus(id,body,status),Status=status,
   Stale=File.GetLastWriteTimeUtc(file)<File.GetLastWriteTimeUtc(P(id,"逐字稿.txt"))};
 }
 public static string PutNotes(string id,string body,string status){
  if(String.IsNullOrWhiteSpace(body))throw new Exception("纪要为空");
  string file=P(id,Minutes.MarkName("纪要-"+Stamp()+".md",status));
  New(file,Minutes.WithStatus(id,body,status));return file;
 }
 public static string Export(string id,string fmt){
  if(fmt!="docx"&&fmt!="pdf")throw new Exception("仅支持 docx/pdf");
  var notes=ReadNotes(id);
  if(notes.Stale)throw new Exception("原文已修改，请重新生成纪要后导出");
  string body=notes.Text==""?Text(id):notes.Text;
  if(String.IsNullOrWhiteSpace(body))throw new Exception("还没有可导出的文本");
  string name=notes.Text==""?"逐字稿":"会议记录";
  string path=P(id,Minutes.MarkName(name+"-"+Stamp()+"."+fmt,notes.Status));
  Documents.Write(path,Minutes.MarkTitle(Title(id),notes.Status),notes.Text==""?"逐字稿\r\n"+body:body);return path;
 }
 public static string Config {get{return Local(Path.Combine(Root,"settings.json"));}}
 public static Settings Load(){return File.Exists(Config)?Parse<Settings>(Read(Config)):new Settings();}
 public static void Init(){Directory.CreateDirectory(Local(Base));Directory.CreateDirectory(Local(Path.Combine(Root,"people")));Directory.CreateDirectory(Local(Models));}
 public static IEnumerable<string> Blocks(string id,int len){
  var b=new StringBuilder();using(var f=new StreamReader(OpenRead(P(id,"逐字稿.txt")),Utf)){
   string x;while((x=f.ReadLine())!=null){int k=0;do{int n=Math.Min(len-b.Length,x.Length-k);b.Append(x,k,n);k+=n;if(b.Length>=len){yield return b.ToString();b.Clear();}}while(k<x.Length);b.AppendLine();if(b.Length>=len){yield return b.ToString();b.Clear();}}
  }if(b.Length>0)yield return b.ToString();
 }
 public static string[] Scope(string spec){
  if(spec=="all")return Ids();
  if(Regex.IsMatch(spec,@"^\d{8}:\d{8}$")){var a=spec.Split(':');return Ids().Where(id=>String.CompareOrdinal(id.Substring(0,8),a[0])>=0&&String.CompareOrdinal(id.Substring(0,8),a[1])<=0).ToArray();}
  var ids=spec.Split(',').Distinct().ToArray();foreach(var i in ids)D(i);return ids;
 }
 public static void Batch(string spec,string match){
  foreach(var id in Scope(spec)){
   try{
    int n=0;if(State(id)!="已完成")throw new Exception();
    foreach(var b in Blocks(id,4200)){
     if(match==""||b.IndexOf(match,StringComparison.OrdinalIgnoreCase)>=0)Tell(new{id=id,block=n,text=b});n++;
    }
    Tell(new{id=id,blocks=n,state=n==0?"empty":"done"});
   }catch{Tell(new{id=id,state="skipped"});}
  }
 }
 public static void Tell(object o){Console.WriteLine(Json(o));}
}
