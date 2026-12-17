using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

// CLI ids are stable. Older settings store localized engine names.
static class Models {
 static readonly Dictionary<string,string> engines=new Dictionary<string,string>{
  {"auto","自动"},{"zhpro","zhpro"},{"zhmeet","zhmeet"},{"sense","sense"},{"xasr","xasr"},
  {"zh","中文"},{"bi","中英"},{"system","系统"},{"off","仅录音"}
 };
 static readonly Dictionary<string,string> labels=new Dictionary<string,string>{
  {"自动","自动"},{"zhpro","中文精转 · Zipformer CTC"},{"zhmeet","中文实时 · Zipformer"},
  {"sense","多语种 · SenseVoice"},{"xasr","中英标点 · X-ASR"},
  {"中文","中文轻量 · 旧版"},{"中英","中英 · 旧版"},{"系统","系统"},{"仅录音","仅录音"}
 };
 public static string Label(string engine){return labels[engine];}
 public static string Id(string engine){return engines.Single(p=>p.Value==engine).Key;}
 static string[] Files(string engine){
  string[] core={"onnxruntime.dll","sherpa-onnx-c-api.dll"};
  switch(engine){
   case "自动":case "系统":case "仅录音":return new string[0];
   case "中文":return core.Concat(new[]{"tokens.txt","model.int8.onnx"}).ToArray();
   case "中英":return core.Concat(new[]{"bi/encoder.onnx","bi/decoder.onnx","bi/joiner.onnx","bi/tokens.txt"}).ToArray();
   default:return core.Concat(Speech.Required(engine)).ToArray();
  }
 }
 static bool Present(string engine){return Files(engine).All(Speech.Has);}
 public static string[] Options(string current){return engines.Values.Where(e=>e==current||Present(e)).ToArray();}
 public static string Resolve(string engine){
  if(!labels.ContainsKey(engine))throw new Exception("无法识别当前模型设置");
  if(engine!="自动")return engine;
  return new[]{"sense","zhpro","xasr","zhmeet","中英","中文"}.FirstOrDefault(Present)??"自动";
 }
 static string Parse(string id){
  string e;if(!engines.TryGetValue(id,out e))throw new Exception("未知模型，请运行 models list");
  return e;
 }
 static string Probe(string engine){
  if(!Present(engine))throw new Exception("缺少模型或运行库，配置未更改");
  using(var speech=new Speech(Resolve(engine))){
   if(speech.name!=engine&&engine!="自动")throw new Exception("指定引擎不可用");
   if(speech.name!="系统"&&speech.name!="仅录音")speech.Decode(new float[16000]);
   return speech.name;
  }
 }
 static T Locked<T>(Func<T> run){
  using(var gate=new Mutex(false,@"Local\MeetingRecorder_Settings_03")){
   try{if(!gate.WaitOne(15000))throw new Exception("设置正在更新，请稍后重试");}
   catch(AbandonedMutexException){}
   try{return run();}finally{gate.ReleaseMutex();}
  }
 }
 static void Change(Settings s,string engine){
  if(engine!=s.engine){s.previousEngine=s.engine;s.engine=engine;}
 }
 public static Settings SaveOptions(Settings old,Settings edited){
  return Locked(()=>{
   var live=Store.Load();
   if(Store.Json(live)!=Store.Json(old))throw new Exception("设置已更改，请重新打开设置");
   if(edited.engine!=live.engine)Probe(edited.engine);
   string next=edited.engine;edited.engine=live.engine;edited.previousEngine=live.previousEngine;
   Change(edited,next);Store.Save(Store.Config,Store.Json(edited));return edited;
  });
 }
 static void Recommend(string scene){
  string[] order;
  switch(scene){
   case "meeting":order=new[]{"sense","zhpro","zhmeet","xasr","bi","zh"};break;
   case "mandarin":order=new[]{"zhpro","sense","zhmeet","zh"};break;
   case "bilingual":order=new[]{"xasr","sense","bi"};break;
   case "multilingual":order=new[]{"sense"};break;
   case "light":order=new[]{"zh","zhmeet"};break;
   default:throw new Exception("场景请选择 meeting、mandarin、bilingual、multilingual 或 light");
  }
  var available=order.Where(i=>Present(engines[i])).ToArray();
  Store.Tell(new{scene=scene,preferred=order[0],candidate=available.FirstOrDefault(),available=available});
 }
 public static void Cli(string[] a){
  if(a.Length==3&&a[1]=="recommend"){Recommend(a[2]);return;}
  string op=a.Length==1?"list":a[1];
  if(op=="list"&&a.Length<=2){
   var s=Store.Load();
   Store.Tell(new{selected=Id(s.engine),previous=s.previousEngine==null?null:Id(s.previousEngine),
    directory=Store.Models,items=engines.Select(p=>new{id=p.Key,label=Label(p.Value),
    present=Present(p.Value),missing=Files(p.Value).Where(n=>!Speech.Has(n)).ToArray()}).ToArray()});return;
  }
  if(op=="check"&&a.Length==3){
   var resolved=Probe(Parse(a[2]));Store.Tell(new{id=a[2],loaded=Id(resolved),ok=true});return;
  }
  if((op=="use"&&a.Length==3)||(op=="rollback"&&a.Length==2)){
   Locked(()=>{
    var s=Store.Load();
    string next=op=="rollback"?s.previousEngine:Parse(a[2]);
    if(next==null)throw new Exception("没有上次的模型设置");
    var actual=Probe(next);
    string old=s.engine;
    if(next!=old){Change(s,next);Store.Save(Store.Config,Store.Json(s));}
    Store.Tell(new{selected=Id(next),loaded=Id(actual),changed=next!=old,scope="next-session"});
    return true;
   });return;
  }
  throw new Exception("models list | recommend SCENE | check ID | use ID | rollback");
 }
 public static string OneShot(string[] args,int first){
  if(args.Length<=first+1&&!(args.Length>first&&args[first]=="--model"))return null;
  int i=args.Length-2;
  if(i<first||i>first+1||args[i]!="--model")throw new Exception("请在命令末尾使用 --model ID");
  string engine=Parse(args[i+1]);Probe(engine);return engine;
 }
 public static Settings Session(string id){
  var s=Store.Load();var p=Store.P(id,"asr.txt");
  if(File.Exists(p))s.engine=Parse(Store.Read(p));
  s.engine=Resolve(s.engine);
  return s;
 }
 public static void Pin(string id,string engine){
  if(engine!=null)Store.New(Store.P(id,"asr.txt"),Id(engine));
 }
}
