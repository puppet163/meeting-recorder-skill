using System;
using System.Threading;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Windows.Forms;
using System.Runtime.InteropServices;

static class Program{
 [DllImport("kernel32.dll")]static extern bool SetDefaultDllDirectories(uint mask);
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 public static int Main(string[] a){
  try{
   SetDefaultDllDirectories(0x800);if(AppDomain.CurrentDomain.FriendlyName.Equals("meeting.exe",StringComparison.OrdinalIgnoreCase)){Console.OutputEncoding=Store.Utf;Console.InputEncoding=Store.Utf;}Store.Init();
   string cmd=a.Length==0?"ui":a[0];string id=a.Length>1?a[1]:"";string arg=a.Length>2?a[2]:"";
   if(cmd=="ui"||cmd=="--record"||cmd=="--preview"){
    Exception fail=null;var ui=new Thread(()=>{try{SetProcessDPIAware();new Studio(cmd,id).Run();}catch(Exception e){fail=e;}});
    ui.SetApartmentState(ApartmentState.STA);ui.Start();ui.Join();if(fail!=null)throw fail;return 0;
   }
   switch(cmd){
    case "web":case "--web-child":WebLaunch.Serve(a);break;
    case "web-open":Store.Tell(new{url=WebLaunch.Open()});break;
    case "agent":AgentJobs.Cli(a);break;
    case "models":Models.Cli(a);break;
    case "doctor":using(var e=new Speech(Models.Resolve(Store.Load().engine)))Store.Tell(new{engine=e.name,voice=e.CanVoice,root=Store.Root,models=Store.Models,api=Store.Load().port>0,version="0.5.0"});break;
    case "list":foreach(var s in Store.Ids())try{Store.Tell(new{id=s,title=Store.Title(s),state=Store.State(s)});}catch{Store.Tell(new{id=s,state="不可读"});}break;
    case "import":
     var file=Store.Local(id);if(!File.Exists(file))throw new Exception("本机音视频文件不存在");
     string once=Models.OneShot(a,2);
     id=Store.Create(arg==""||arg=="--model"?Path.GetFileNameWithoutExtension(file):arg);Models.Pin(id,once);
     var options=Models.Session(id);options.source="文件";new Meeting(id,options).Run(file);Store.Tell(new{id=id,state=Store.State(id),model=Store.Read(Store.P(id,"asr-used.txt"))});break;
    case "start":case "rehearse":
     string chosen=cmd=="start"?Models.OneShot(a,1):null;
     string label=id=="--model"?"":id;string demo=cmd=="rehearse"?Store.Local(arg):null;
     if(demo!=null&&!File.Exists(demo))throw new Exception("缺少演练 WAV");
     id=Store.Create(label);Models.Pin(id,chosen);if(demo!=null)Store.New(Store.P(id,"replay.txt"),demo);
     Launch(id,demo!=null);break;
    case "--simulate":
     var m=new Meeting(id,Models.Session(id)){rehearse=true};
     using(var timer=new System.Threading.Timer(x=>Poll(m),null,20,80))m.Run(Store.Read(Store.P(id,"replay.txt")));break;
    case "status":string state=Store.State(id);Store.Tell(new{id=id,state=state,warning=CaptureHealth.Read(id,state),model=File.Exists(Store.P(id,"asr-used.txt"))?Store.Read(Store.P(id,"asr-used.txt")):null,seconds=File.Exists(Store.P(id,"录音.wav"))?Math.Max(0,new FileInfo(Store.P(id,"录音.wav")).Length-44)/32000:0});break;
    case "pause":case "resume":case "stop":
     string st=Store.State(id);
     if(st!="录音中"&&st!="已暂停")throw new Exception("本场没有在录音");
     Store.New(Store.P(id,"ctl-"+Store.Stamp()+"-"+cmd),cmd);
     Store.Tell(new{id=id,requested=cmd});break;
    case "read":case "batch":if(cmd=="read")Store.D(id);Store.Batch(id,arg);break;
    case "evidence":
     Store.D(id);int first=arg==""?1:Int32.Parse(arg);if(first<1)throw new Exception("从第1行开始");Store.Tell(new{prompt=Minutes.Prompt,first=first,lines=Minutes.Evidence(id,first-1,30)});break;
    case "notes":case "save-notes":
     if(Store.State(id)!="已完成")throw new Exception("须先结束录音并保存逐字稿");
     string body=cmd=="save-notes"?Console.In.ReadToEnd():null;
     if(body!=null&&body.Length>4000000)throw new Exception("输入过长");
     string path=Minutes.Make(id,arg=="local"?Store.Load():null,body);
     Store.Tell(new{path,status=Minutes.Status(Store.Read(path))});break;
    case "analyze":if(arg=="")throw new Exception("请指定范围和分析问题");Store.Tell(new{path=LocalAI.Analyze(id,arg,Store.Load())});break;
    case "export":
     Store.Tell(new{path=arg=="html"?Minutes.Html(id):Store.Export(id,arg)});break;
    case "roster":
     if(a.Length!=1)throw new Exception("用法：roster");
     foreach(var p in Speakers.Roster())Store.Tell(new{p.id,p.name,p.role});break;
    case "roster-import":
     if(a.Length!=2)throw new Exception("请指定一个本机 UTF-8 名单文件");
     string roster=Store.Local(id);
     if(!File.Exists(roster))throw new Exception("找不到本机名单文件");
     string rosterText;
     try{rosterText=new UTF8Encoding(false,true).GetString(File.ReadAllBytes(roster));}
     catch(DecoderFallbackException){throw new Exception("请将名单保存为 UTF-8 后再导入");}
     Store.Tell(new{added=Speakers.Import(rosterText)});break;
    case "speaker-lines":
     if(a.Length!=2)throw new Exception("请指定会议编号");
     foreach(var row in Speakers.Lines(id))Store.Tell(row);break;
    case "assign":
     if(a.Length!=5&&(a.Length!=6||a[5]!="--remember"))throw new Exception("请指定会议编号、段号、姓名和角色。同时记住声音请加 --remember");
     Store.Tell(new{message=Speakers.Assign(id,Number(arg),a[3],a[4],a.Length==6)});break;
    case "rematch":
     if(a.Length!=2)throw new Exception("请指定要重匹配的会议编号");
     Store.Tell(Speakers.Preview(id));break;
    case "rematch-apply":
     if(a.Length!=4)throw new Exception("请指定会议编号、预览版本和逗号分隔的段号");
     Store.Tell(new{applied=Speakers.Apply(id,arg,a[3].Split(',').Select(Number).ToArray())});break;
    case "rematch-undo":
     if(a.Length!=2)throw new Exception("请指定要撤销重匹配的会议编号");
     Store.Tell(new{undone=Speakers.Undo(id)});break;
    case "version":Store.Tell(new{version="0.5.0"});break;
    case "enroll":
     if(a.Length!=5&&(a.Length!=6||a[5]!="--consent"))throw new Exception("请指定会议编号、段号、姓名、角色");
     Store.Tell(new{profile=People.Enroll(id,Number(arg),a[3],a[4])});break;
    case "people":foreach(var p in People.All())Store.Tell(new{p.id,p.name,p.role});break;
    case "help":Console.WriteLine("doctor | models list/recommend SCENE/check ID/use ID/rollback | web-open | web | agent list/claim/evidence/complete/fail/renew/configure | list | start [标题] [--model ID] | status/pause/resume/stop 编号 | import WAV/MP3/M4A/AAC/MP4 [标题] [--model ID] | evidence 编号 [行] | read 编号 | batch 范围 [检索词] | notes 编号 [local] | save-notes 编号 < JSON | analyze 范围 问题 | export 编号 docx/pdf/html | roster | roster-import 本机名单 | speaker-lines 编号 | assign 编号 段号 姓名 角色 [--remember] | rematch 编号 | rematch-apply 编号 revision 段号,段号 | rematch-undo 编号 | people | enroll 编号 段号 姓名 角色");break;
    default:throw new Exception("未知指令，输入 help 查看");
   }return 0;
  }catch(Exception e){if(a.Length==0)MessageBox.Show(e.GetBaseException().Message,"无法启动");else Store.Tell(new{error=e.GetBaseException().Message});return 2;}
 }
 static int Number(string value){
  int line;if(!Int32.TryParse(value,out line)||line<1)throw new Exception("段号应为从 1 开始的整数");return line;
 }
 static HashSet<string> seen=new HashSet<string>();
 public static void Poll(Meeting m){
  try{lock(seen)foreach(var f in Directory.GetFiles(Store.D(m.id),"ctl-*").OrderBy(x=>x)){
   if(!seen.Add(f))continue;if(f.EndsWith("-stop"))m.stop=true;
   if(f.EndsWith("-pause"))m.paused=true;if(f.EndsWith("-resume"))m.paused=false;
  }}catch(IOException){}
 }
 static void Launch(string id,bool simulate){
  string exe=Store.Local(Path.Combine(Store.Home,"MeetingDesk.exe"));if(!File.Exists(exe))throw new Exception("缺少独立窗口");
  using(var wmi=new ManagementClass("Win32_Process"))using(var startup=new ManagementClass("Win32_ProcessStartup").CreateInstance()){
   var p=wmi.GetMethodParameters("Create");
   p["CommandLine"]="\""+exe+"\" "+(simulate?"--simulate ":"--record ")+id;
   p["CurrentDirectory"]=Store.Home;
   startup["EnvironmentVariables"]=new[]{"MEETING_HOME="+Store.Root,"MEETING_MODELS="+Store.Models,"SystemRoot="+Environment.GetEnvironmentVariable("SystemRoot"),"TEMP="+Environment.GetEnvironmentVariable("TEMP"),"TMP="+Environment.GetEnvironmentVariable("TMP"),"USERPROFILE="+Environment.GetEnvironmentVariable("USERPROFILE"),"LOCALAPPDATA="+Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PATH="+Environment.SystemDirectory};
   p["ProcessStartupInformation"]=startup;
   var result=wmi.InvokeMethod("Create",p,null);
   if((uint)result["ReturnValue"]!=0)throw new Exception("无法独立启动，请用桌面窗口开始");
   string state="";for(int i=0;i<200;i++){Thread.Sleep(80);state=Store.State(id);if(state=="录音中"||state=="未完成"||state=="未启动"||state=="已完成")break;}
   Store.Tell(new{id=id,state=state,pid=result["ProcessId"]});
   if(state!="录音中"&&state!="已完成")throw new Exception("尚未确认已开始，先查询状态，勿重复启动");
  }
 }
}
