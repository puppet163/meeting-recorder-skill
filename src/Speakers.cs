using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

class Person { public string id,name,role; public float[] voice; }
class SpeakerLine { public int line; public string time,who,text; }
class SpeakerChange { public int line; public string time,before,after,text; public double score; }
class SpeakerReview { public string revision; public SpeakerChange[] changes; public int skipped; }

static class Speakers {
 static readonly Regex Header=new Regex(@"(?m)^(?<time>[0-9]{2,}:[0-9]{2}:[0-9]{2})  (?<who>[^\r\n]+?)  ");
 static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;

 static string Field(string value,bool required){
  string s=(value??"").Trim();
  if(s.Length>40||(required&&s.Length==0)||s.Any(Char.IsControl))throw new Exception("请检查姓名和角色，每项最多四十字");
  return Regex.Replace(s,@"\s+"," ");
 }

 public static Person[] Roster(){
  return Store.Locked(People.Folder,()=>People.Profiles().OrderBy(p=>p.name,Names)
   .Select(p=>new Person{id=p.id,name=p.name,role=p.role}).ToArray());
 }

 public static int Import(string text){
  var entries=new Dictionary<string,Person>(Names);
  int index=0;
  foreach(string row in (text??"").TrimStart('\uFEFF').Split('\n')){
   if(String.IsNullOrWhiteSpace(row))continue;
   var columns=row.TrimEnd('\r').Replace('，',',').Split(row.Contains("\t")?'\t':',');
   if(columns.Length>2)throw new Exception("名单每行请输入姓名，或用逗号、制表符分隔姓名和角色");
   string name=Field(columns[0],true),role=Field(columns.Length==2?columns[1]:"",false);
   if(index++==0&&(name=="姓名"||Names.Equals(name,"name"))&&
     (role==""||role=="角色"||Names.Equals(role,"role")))continue;
   entries[name+"\t"+role]=new Person{name=name,role=role};
  }
  return Store.Locked(People.Folder,()=>{
   var existing=new HashSet<string>(People.Profiles().Select(p=>p.name+"\t"+p.role),Names);
   int added=0;
   foreach(var pair in entries){
    if(existing.Add(pair.Key)){People.Put(pair.Value);added++;}
   }
   return added;
  });
 }

 sealed class Block {
  public int labelAt,bodyAt;
  public string time,who,body;
 }
 sealed class Segment {
  public int line;
  public Row raw;
  public Block block;
  public bool Untouched { get { return block!=null&&block.who==raw.who&&Newlines(block.body)==Newlines(raw.text); } }
 }
 sealed class Snapshot {
  public string script,raw,state;
  public Segment[] segments;
  public int count;
 }

 static string Newlines(string value){return value.Replace("\r\n","\n");}
 static bool Ended(string state){
  return state=="已完成"||state=="待补转"||state=="已中止"||state=="未完成";
 }
 static void RequireEnded(string state){
  if(!Ended(state))throw new Exception("请先结束会议，再重新匹配姓名");
 }

 static Snapshot Read(string id){
  string rawPath=Store.P(id,"segments.jsonl");
  var snap=new Snapshot{script=Store.Text(id),raw=File.Exists(rawPath)?Store.Read(rawPath):"",state=Store.State(id)};
  var headers=Header.Matches(snap.script);
  var blocks=new List<Block>();
  for(int i=0;i<headers.Count;i++){
   Match h=headers[i];
   int bodyAt=h.Index+h.Length,end=i+1<headers.Count?headers[i+1].Index:snap.script.Length;
   if(end>bodyAt&&snap.script[end-1]=='\n')end--;
   if(end>bodyAt&&snap.script[end-1]=='\r')end--;
   blocks.Add(new Block{labelAt=h.Groups["who"].Index,bodyAt=bodyAt,time=h.Groups["time"].Value,
    who=h.Groups["who"].Value,body=snap.script.Substring(bodyAt,end-bodyAt)});
  }
  var segments=new List<Segment>();
  string[] lines=snap.raw.Split('\n');
  snap.count=lines.Length-1;
  if(Ended(snap.state)&&lines[lines.Length-1].Trim()!="")snap.count++;
  for(int i=0;i<snap.count;i++){
   Row row;
   try{row=Store.Parse<Row>(lines[i]);}catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
   if(row==null||row.ms<0||row.end<=row.ms||String.IsNullOrWhiteSpace(row.text)||String.IsNullOrWhiteSpace(row.who))continue;
   segments.Add(new Segment{line=i+1,raw=row});
  }
  var byTime=blocks.ToLookup(b=>b.time);
  foreach(var group in segments.GroupBy(s=>s.raw.Time)){
   var atTime=byTime[group.Key].ToArray();
   if(atTime.Length==0)continue;
   if(atTime.Length==1&&group.Count()==1){group.First().block=atTime[0];continue;}
   // Timestamps have second precision. A shared timestamp also needs unique matching text.
   var byBody=atTime.ToLookup(b=>Newlines(b.body));
   foreach(var sameBody in group.GroupBy(s=>Newlines(s.raw.text))){
    var matches=byBody[sameBody.Key];
    if(sameBody.Count()==1&&matches.Count()==1)sameBody.First().block=matches.First();
   }
  }
  snap.segments=segments.ToArray();
  return snap;
 }

 public static SpeakerLine[] Lines(string id){
  return Store.Locked(Store.P(id,"逐字稿.txt"),()=>{
   return Read(id).segments.Where(s=>s.block!=null).Select(s=>new SpeakerLine{
    line=s.line,time=s.raw.Time,who=s.block.who,text=s.block.body}).ToArray();
  });
 }

 static Segment Pick(Snapshot snap,int line){
  Segment s=snap.segments.FirstOrDefault(x=>x.line==line);
  if(s==null)throw new Exception("请选择已完整转写的发言段");
  if(s.block==null)throw new Exception("这一段与当前逐字稿无法唯一对应");
  return s;
 }

 static float[] Voice(string id,Row row){
  string path=Store.P(id,"录音.wav");
  if(!File.Exists(path))throw new Exception("找不到这场会议的原始录音");
  float[] audio=Pcm.Part(path,row.ms,row.end);
  using(var speech=new Speech("声纹")){
   var voice=speech.Embed(audio);
   if(voice==null||voice.Length!=192)throw new Exception("登记声纹需要声纹组件和至少一秒清晰人声");
   return voice;
  }
 }

 static bool Same(Segment old,Segment current){
  return old.raw.ms==current.raw.ms&&old.raw.end==current.raw.end&&old.raw.text==current.raw.text&&
   old.block.who==current.block.who&&old.block.body==current.block.body;
 }

 static string Relabel(string script,Block block,string label){
  return script.Remove(block.labelAt,block.bodyAt-block.labelAt-2).Insert(block.labelAt,label);
 }

 static Person Register(string name,string role,float[] voice){
  return Store.Locked(People.Folder,()=>{
   Person p=People.Profiles().FirstOrDefault(x=>Names.Equals(x.name,name)&&Names.Equals(x.role,role))??new Person();
   p.name=name;p.role=role;
   if(voice!=null)p.voice=voice;
   People.Put(p);return p;
  });
 }

 public static string Assign(string id,int line,string name,string role,bool remember){
  name=Field(name,true);role=Field(role,false);
  string path=Store.P(id,"逐字稿.txt");
  Segment selected=Store.Locked(path,()=>Pick(Read(id),line));
  // Capture and inference run outside the transcript mutex and off the recording path.
  float[] voice=remember?Voice(id,selected.raw):null;
  return Store.Locked(path,()=>{
   Snapshot snap=Read(id);
   Segment current=Pick(snap,line);
   if(!Same(selected,current))throw new Exception("这段发言已被修改，请刷新后再登记");
   Person p=Register(name,role,voice);
   string label=People.Label(p);
   if(current.block.who!=label)Store.Save(path,Relabel(snap.script,current.block,label),
    Store.P(id,"登记前-"+Store.Stamp()+".txt"));
   return remember?"已登记姓名和声纹："+label:"已登记姓名："+label;
  });
 }

 internal static string Enroll(string id,int line,string name,string role){
  name=Field(name,true);role=Field(role,false);
  Row row=Store.Locked(Store.P(id,"逐字稿.txt"),()=>{
   Segment segment=Read(id).segments.FirstOrDefault(s=>s.line==line);
   if(segment==null)throw new Exception("请选择已完整转写的发言段");
   return segment.raw;
  });
  return Register(name,role,Voice(id,row)).id;
 }

 // original is the exact snapshot shown when the desktop editor opened.
 public static void Edit(string id,string original,string updated){
  string path=Store.P(id,"逐字稿.txt");
  Store.Locked(path,()=>{
   string current=Store.Text(id);
   if(original==null||updated==null||!current.StartsWith(original,StringComparison.Ordinal))
    throw new Exception("逐字稿已被修改，请刷新后重新校订");
   if(updated==original)return false;
   string tail=current.Substring(original.Length);
   if(tail.Length>0&&updated.Length>0&&!updated.EndsWith("\n",StringComparison.Ordinal)&&tail[0]!='\n'&&tail[0]!='\r')
    updated+="\r\n";
   Store.Save(path,updated+tail,Store.P(id,"校订前-"+Store.Stamp()+".txt"));
   return true;
  });
 }

 sealed class Plan {
  public Plan(){}
  public string snapshot;
  public SpeakerReview review;
 }
 sealed class RematchBackup {
  public RematchBackup(){}
  public string after;
  public int count;
 }

 static string Fingerprint(string id,Snapshot snap,Person[] known){
  string wav=Store.P(id,"录音.wav");
  var file=new FileInfo(wav);
  return Store.Digest(Store.Json(new{snap.state,script=Store.Digest(snap.script),raw=Store.Digest(snap.raw),
   edited=File.GetLastWriteTimeUtc(Store.P(id,"逐字稿.txt")).Ticks,
   audio=file.Exists?file.Length:0,recorded=file.LastWriteTimeUtc.Ticks,known}));
 }

 public static SpeakerReview Preview(string id){
  string path=Store.P(id,"逐字稿.txt");
  Snapshot snap=null;
  Person[] known=null;
  string version=Store.Locked(path,()=>{
   snap=Read(id);RequireEnded(snap.state);
   known=People.All().ToArray();return Fingerprint(id,snap,known);
  });
  var changes=new List<SpeakerChange>();
  string wav=Store.P(id,"录音.wav");
  var eligible=snap.segments.Where(s=>s.Untouched&&s.raw.end-(long)s.raw.ms>=900).ToArray();
  if(known.Length>0&&eligible.Length>0&&File.Exists(wav)){
   using(var speech=new Speech("声纹")){
    if(!speech.CanVoice)throw new Exception("缺少声纹组件，暂时无法重匹配");
    foreach(Segment s in eligible){
     float[] audio;
     try{audio=Pcm.Part(wav,s.raw.ms,s.raw.end);}
     catch(IOException){continue;}
     catch(InvalidOperationException){continue;}
     double score;Person p=People.Match(known,speech.Embed(audio),out score);
     if(p==null)continue;
     string label=People.Label(p);
     if(label!=s.block.who)changes.Add(new SpeakerChange{line=s.line,time=s.raw.Time,before=s.block.who,after=label,text=s.block.body,score=score});
    }
   }
  }
  var review=new SpeakerReview{revision=Guid.NewGuid().ToString("N"),changes=changes.ToArray(),skipped=snap.count-changes.Count};
  return Store.Locked(path,()=>{
   if(version!=Fingerprint(id,Read(id),People.All().ToArray()))throw new Exception("逐字稿或声纹名单已变化，请重新预览");
   Store.Save(Store.P(id,"speaker-review.json"),Store.Json(new Plan{snapshot=version,review=review}));
   return review;
  });
 }

 public static int Apply(string id,string revision,int[] lines){
  string path=Store.P(id,"逐字稿.txt");
  return Store.Locked(path,()=>{
   Snapshot snap=Read(id);RequireEnded(snap.state);
   string planPath=Store.P(id,"speaker-review.json");
   if(!File.Exists(planPath))throw new Exception("请先预览重匹配建议");
   var plan=Store.Parse<Plan>(Store.Read(planPath));
   if(plan.review.revision!=revision||plan.snapshot!=Fingerprint(id,snap,People.All().ToArray()))
    throw new Exception("重匹配建议已过期，请重新预览");
   var selected=new HashSet<int>(lines??new int[0]);
   var changes=plan.review.changes.Where(c=>selected.Contains(c.line)).ToDictionary(c=>c.line);
   if(selected.Count!=changes.Count)throw new Exception("请选择预览中列出的发言段");
   if(changes.Count==0)return 0;
   string updated=snap.script;
   foreach(Segment s in snap.segments.Where(s=>selected.Contains(s.line)).OrderByDescending(s=>s.block.labelAt))
    updated=Relabel(updated,s.block,changes[s.line].after);
   string key="重匹配前-"+Store.Stamp();
   Store.New(Store.P(id,key+".json"),Store.Json(new RematchBackup{after=Store.Digest(updated),count=changes.Count}));
   Store.Save(path,updated,Store.P(id,key+".txt"));
   return changes.Count;
  });
 }

 public static int Undo(string id){
  string path=Store.P(id,"逐字稿.txt");
  return Store.Locked(path,()=>{
   RequireEnded(Store.State(id));
   string backup=Directory.GetFiles(Store.D(id),"重匹配前-*.txt").Where(f=>File.Exists(Path.ChangeExtension(f,".json")))
    .OrderByDescending(f=>f,StringComparer.Ordinal).FirstOrDefault();
   if(backup==null||File.Exists(backup+".undone"))throw new Exception("没有可以撤销的重匹配");
   var meta=Store.Parse<RematchBackup>(Store.Read(Path.ChangeExtension(backup,".json")));
   if(meta.after!=Store.Digest(Store.Text(id)))throw new Exception("重匹配后逐字稿又有改动，撤销可能覆盖校订，请先检查备份");
   Store.Restore(path,backup,backup+".undone");
   return meta.count;
  });
 }
}

class People {
 public static string Folder {get{return Store.Local(Path.Combine(Store.Root,"people"));}}
 public static Person[] Profiles(){
  return Directory.GetFiles(Folder,"*.json").Select(f=>{
   Person p;
   try{p=Store.Parse<Person>(Store.Read(f));}catch(Exception e){
    if(e is IOException||e is ArgumentException||e is InvalidOperationException)return null;
    throw;
   }
   if(p==null||!Store.Valid(p.id)||p.id!=Path.GetFileNameWithoutExtension(f)||
      String.IsNullOrWhiteSpace(p.name)||p.name.Any(Char.IsControl))return null;
   p.name=Regex.Replace(p.name.Trim(),@"\s+"," ");
   p.role=(p.role??"").Trim();
   if(p.role.Any(Char.IsControl))p.role="";
   if(p.voice!=null&&(p.voice.Length!=192||p.voice.Any(x=>float.IsNaN(x)||float.IsInfinity(x))||
      !p.voice.Any(x=>x!=0)))p.voice=null;
   return p;
  }).Where(p=>p!=null).OrderByDescending(p=>p.id,StringComparer.Ordinal)
   .GroupBy(p=>p.name+"\t"+p.role,StringComparer.OrdinalIgnoreCase).Select(group=>{
    Person current=group.First();
    current.voice=group.Select(p=>p.voice).FirstOrDefault(v=>v!=null);
    return current;
   }).ToArray();
 }
 public static void Put(Person p){
  if(p.id==null)p.id=Store.Stamp();
  Store.Save(Path.Combine(Folder,p.id+".json"),Store.Json(p));
 }
 public static IEnumerable<Person> All(){
  return Store.Locked(Folder,()=>Profiles().Where(p=>p.voice!=null).ToArray());
 }
 public static string Enroll(string id,int line,string name,string role){return Speakers.Enroll(id,line,name,role);}
 public static string Label(Person p){return p.name+(String.IsNullOrEmpty(p.role)?"":" · "+p.role);}
 public static double Sim(float[] x,float[] y){
  if(x==null||y==null||x.Length!=y.Length)return -1;
  double d=0;for(int i=0;i<x.Length;i++)d+=x[i]*y[i];return d;
 }
 public static Person Match(IEnumerable<Person> known,float[] v,out double score){
  score=0;if(v==null)return null;
  Person best=null;double first=-1,second=-1;
  foreach(Person p in known){
   double s=Sim(v,p.voice);
   if(s>first){best=p;second=first;first=s;}else if(s>second)second=s;
  }
  if(best==null)return null;
  score=Math.Round(first,3);
  return first>=.60&&first-second>=.08?best:null;
 }
 readonly List<float[]> anon=new List<float[]>();
 // Anonymous voices are ephemeral. An isolated outlier stays unconfirmed.
 readonly List<float[]> pending=new List<float[]>();
 static float[] Blend(float[] anchor,float[] v,double weight){
  var mix=new float[v.Length];double norm=0;
  for(int i=0;i<mix.Length;i++){mix[i]=(float)(anchor[i]*(1-weight)+v[i]*weight);norm+=mix[i]*mix[i];}
  if(norm<1e-8)return anchor;
  double n=Math.Sqrt(norm);for(int i=0;i<mix.Length;i++)mix[i]=(float)(mix[i]/n);
  return mix;
 }
 public string Who(float[] v,out double score){
  score=0;if(v==null)return "待确认";
  // Read the latest deduplicated profiles on the recognition worker, never the capture thread.
  var p=Match(All(),v,out score);
  if(p!=null)return "候选 "+Label(p);
  int best=-1;double max=.48;for(int i=0;i<anon.Count;i++){double d=Sim(v,anon[i]);if(d>max){max=d;best=i;}}
  if(best<0){
   best=anon.Count;if(best>=100)return "待确认";
   if(best==0)anon.Add(v);
   else{
    int match=-1;double confidence=.60;
    for(int i=0;i<pending.Count;i++){double d=Sim(v,pending[i]);if(d>=confidence){match=i;confidence=d;}}
    if(match<0){
     if(pending.Count>=24)pending.RemoveAt(0);
     pending.Add(v);return "待确认";
    }
    anon.Add(Blend(pending[match],v,.5));pending.RemoveAt(match);
   }
  }else if(max>=.60)anon[best]=Blend(anon[best],v,.12);
  return "发言人 "+(best+1);
 }
}
