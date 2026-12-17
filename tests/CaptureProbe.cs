// Build together with src/Audio.cs, CaptureHealth.cs and Media.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;

class Store {
 public static string Local(string p){return p;}
 public static string P(string id,string name){return Path.Combine(id,name);}
 public static string Read(string path){return File.ReadAllText(path);}
}
class Fake:IAudioInput {
 public bool current=true,disposed,packets=true;
 public void Drain(Queue<float> q){if(packets)q.Enqueue(.2f);}
 public bool IsDefault(bool pc){return current;}
 public void Dispose(){disposed=true;}
}
class CaptureProbe {
 static void Require(bool v,string label){if(!v)throw new Exception(label);}
 static void Main(string[] args){
  int attempts=0;
  Fake device=null;
  using(var ch=new CaptureChannel(false,pc=>{
   if(++attempts==1)throw new COMException();
   return device=new Fake();
  })){
   Require(ch.Poll(0).Contains("断开")&&ch.Poll(1250).Contains("断开"),"retry");
   Require(ch.Poll(1500).Contains("已重新连接")&&ch.Samples.Count==1,"connect");
   var old=device;old.current=false;
   ch.Poll(3100);Require(old.disposed&&device!=old&&ch.Samples.Count==1,"default switch");
   device.packets=false;
   Require(ch.Poll(6200).Contains("断开")&&ch.Samples.Count==0,"stall");
   Require(ch.Poll(7800).Contains("已重新连接"),"recover");
  }
  Require(device.disposed,"release");
  var watch=new CaptureHealth();
  Require(watch.Sound(new float[160000]).Contains("无声"),"silence");
  Require(watch.Sound(new float[]{.5f})=="","normal");
  Require(watch.Sound(Enumerable.Repeat(.001f,240000).ToArray()).Contains("低音量"),"quiet");
  Require(CaptureHealth.Disk(200000000).Contains("不足")&&CaptureHealth.Disk(500000000)=="","disk");
  try{CaptureHealth.Disk(1000000);throw new Exception("disk guard");}catch(IOException){}
  Console.WriteLine("PASS reconnect, endpoint switch, stall, silence, quiet, disk");
  var filter=new EchoFilter();var rng=new Random(5);
  var source=Enumerable.Range(0,480*40).Select(i=>(float)(rng.NextDouble()-.5)).ToArray();
  for(int k=0;k<40;k++){
   var pc=new float[480];var mic=new float[480];var raw=new float[480];
   for(int i=0;i<480;i++){
    int t=k*480+i;
    pc[i]=source[t];mic[i]=t<1021?0:source[t-1021]*.6f;
    if(k>=25)mic[i]+=(float)(rng.NextDouble()-.5);
    raw[i]=mic[i]+pc[i];
   }
   var original=(float[])raw.Clone();
   var clean=filter.ForSpeech(mic,pc,raw);
   Require(raw.SequenceEqual(original),"original mix");
   if(k>3&&k<25)Require(clean.Zip(pc,(a,b)=>Math.Abs(a-b)).Max()<.00001,"delayed echo");
   if(k>=25)Require(clean.SequenceEqual(raw),"double talk");
  }
  Console.WriteLine("PASS delayed echo 63.8 ms, overlapping independent signal, raw samples");
  if(args.Length==2&&args[0]=="--duration"){
   var frame=Enumerable.Repeat(.125f,480).ToArray();
   using(var w=new WaveWriter(args[1])){
    for(int i=0;i<240000;i++)w.Add(frame);
   }
   Require(new FileInfo(args[1]).Length==230400044,"size");
   Require(Pcm.Wav(args[1]).Sum(x=>x.Length)==115200000,"duration");
   Console.WriteLine("PASS two hours accelerated WAV write and read");return;
  }
  foreach(var path in args){
   long count=0;double energy=0;
   foreach(var block in Media.Read(path)){
    count+=block.Length;foreach(var v in block)energy+=v*v;
   }
   Require(count>80000&&count<96000&&energy>1,"decode");
   Console.WriteLine(Path.GetExtension(path)+" "+count);
  }
 }
}
