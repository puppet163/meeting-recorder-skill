using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

interface IAudioInput:IDisposable {
 void Drain(Queue<float> samples);
 bool IsDefault(bool desktop);
}

// Keep the other input and the meeting clock running during endpoint changes.
sealed class CaptureChannel:IDisposable {
 readonly bool desktop;
 readonly Func<bool,IAudioInput> open;
 IAudioInput input;
 long retry,check,lastPacket,notice;
 public readonly Queue<float> Samples=new Queue<float>();
 public CaptureChannel(bool desktop,Func<bool,IAudioInput> open){
  this.desktop=desktop;this.open=open;
 }
 public string Poll(long now){
  string label=desktop?"电脑声音":"麦克风";
  if(now>=retry){
   try{
    if(input!=null&&now>=check){
     check=now+1500;
     if(!input.IsDefault(desktop))Disconnect();
    }
    if(input==null){
     input=open(desktop);lastPacket=now;check=now+1500;
     if(now>0)notice=now+3000;
    }
    int n=Samples.Count;
    input.Drain(Samples);
    if(n!=Samples.Count)lastPacket=now;
    // Loopback may legitimately have no packets when nothing is playing.
    if(!desktop&&now-lastPacket>=3000)Retry(now);
   }catch(COMException){Retry(now);}
  }
  return input==null?label+"断开，正在重连，缺失处为静音":now<notice?label+"已重新连接":"";
 }
 void Retry(long now){Disconnect();retry=now+1500;}
 void Disconnect(){if(input!=null)input.Dispose();input=null;Samples.Clear();}
 public void Dispose(){Disconnect();}
}

sealed class CaptureHealth {
 int silent,low;
 public string Sound(float[] frame){
  double energy=0;
  foreach(float x in frame)energy+=x*x;
  double rms=Math.Sqrt(energy/frame.Length);
  silent=rms<.0001?silent+frame.Length:0;
  low=rms<.003?low+frame.Length:0;
  return silent>=160000?"连续 10 秒无声，请检查音源":low>=240000?"持续低音量，请靠近麦克风":"";
 }
 public static string Disk(long available){
  if(available<16L*1024*1024)throw new IOException("磁盘空间即将耗尽，录音已停止。请检查已保存的原声。");
  return available<256L*1024*1024?"磁盘空间不足 256 MB，请尽快腾出空间":"";
 }
 public static string Read(string id,string state){
  if(state!="录音中"&&state!="已暂停")return "";
  string p=Store.P(id,"capture-warning.txt");
  return File.Exists(p)?Store.Read(p):"";
 }
}

// Compare the mic with the last 180 ms of render audio. Only suppress a
// strongly correlated copy. Keep the original mix and independent speech.
sealed class EchoFilter {
 const int Lag=2880,N=480;
 readonly float[] history=new float[Lag+N];
 public float[] ForSpeech(float[] mic,float[] pc,float[] raw){
  Array.Copy(history,N,history,0,Lag);
  Array.Copy(pc,0,history,Lag,N);
  double power=0;
  for(int i=0;i<N;i++)power+=mic[i]*mic[i];
  if(power<.00002)return raw;
  double best=0;int offset=-1;
  for(int j=0;j<=Lag;j++){
   double dot=0,energy=0;
   for(int i=0;i<N;i+=12){
    float x=history[j+i];dot+=mic[i]*x;energy+=x*x;
   }
   if(energy<.00001||dot<=0)continue;
   double score=dot*dot/energy;
   if(score>best){best=score;offset=j;}
  }
  if(offset<0)return raw;
  double cross=0,refPower=0;
  for(int i=0;i<N;i++){
   float x=history[offset+i];cross+=mic[i]*x;refPower+=x*x;
  }
  if(cross<=0||cross>1.6*refPower||cross*cross<.81*power*refPower)return raw;
  double gain=cross/refPower;
  var clean=new float[N];
  for(int i=0;i<N;i++)clean[i]=(float)Math.Max(-1,Math.Min(1,(double)mic[i]+pc[i]-gain*history[offset+i]));
  return clean;
 }
}
