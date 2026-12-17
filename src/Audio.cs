using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;
using P=System.IntPtr;

class Pcm {
 int hz,ch,bits;bool fp;double phase;
 public Pcm(byte[] b){
  int fmt=BitConverter.ToUInt16(b,0);ch=BitConverter.ToUInt16(b,2);hz=BitConverter.ToInt32(b,4);bits=BitConverter.ToUInt16(b,14);
  if(fmt==65534&&b.Length>=40)fmt=BitConverter.ToUInt16(b,24);fp=fmt==3;
  if((fmt!=1&&!fp)||hz<8000||hz>384000||ch<1||ch>32||(fp&&bits!=32)||(!fp&&bits!=16&&bits!=24&&bits!=32))throw new Exception("请使用 PCM 16/24/32 位或浮点 32 位 WAV");
 }
 public float[] Convert(byte[] b,int count){
  var o=new List<float>();int step=ch*(bits/8);
  for(int i=0;i+step<=count;i+=step){
   phase+=16000;if(phase<hz)continue;
   float v=0;
   for(int k=i;k<i+step;k+=bits/8)v+=fp?BitConverter.ToSingle(b,k):bits==16?BitConverter.ToInt16(b,k)/32768f:bits==32?BitConverter.ToInt32(b,k)/2147483648f:((b[k]<<8)|(b[k+1]<<16)|(b[k+2]<<24))/2147483648f;
   v/=ch;if(float.IsNaN(v)||float.IsInfinity(v))v=0;
   while(phase>=hz){phase-=hz;o.Add(Math.Min(1,Math.Max(-1,v)));}
  }return o.ToArray();
 }
 public static IEnumerable<float[]> Wav(string path){
  using(var f=File.OpenRead(Store.Local(path)))using(var r=new BinaryReader(f)){
   if(r.ReadUInt32()!=0x46464952)throw new Exception("仅支持 WAV");r.ReadInt32();if(r.ReadUInt32()!=0x45564157)throw new Exception("无效 WAV");
   Pcm p=null;
   while(f.Position+8<=f.Length){
    uint id=r.ReadUInt32(),n=r.ReadUInt32();long pos=f.Position;
    if(n>f.Length-pos)throw new Exception("WAV 不完整");
    if(id==0x20746d66&&n>=16&&n<65536)p=new Pcm(r.ReadBytes((int)n));
    if(id==0x61746164&&p!=null&&n>0){
     int step=p.ch*p.bits/8;while(n>0){int len=(int)Math.Min((long)n,step*4096);var b=r.ReadBytes(len);if(b.Length!=len)throw new Exception("录音不完整");yield return p.Convert(b,len);n-=(uint)len;}yield break;
    }
    f.Position=pos+n+n%2;
   }throw new Exception("未找到 WAV 音频");
  }
 }
 public static float[] Part(string path,int ms,int end){
  using(var f=new FileStream(Store.Local(path),FileMode.Open,FileAccess.Read,FileShare.ReadWrite))using(var r=new BinaryReader(f)){
   if(ms<0||end<=ms||f.Length<44)throw new InvalidOperationException("录音片段无效");
   if(r.ReadUInt32()!=0x46464952)throw new InvalidOperationException("录音不是 WAV");
   r.ReadUInt32();
   if(r.ReadUInt32()!=0x45564157||r.ReadUInt32()!=0x20746d66||r.ReadInt32()!=16||
      r.ReadInt32()!=65537||r.ReadInt32()!=16000||r.ReadInt32()!=32000||
      r.ReadInt16()!=2||r.ReadInt16()!=16||r.ReadUInt32()!=0x61746164)throw new InvalidOperationException("录音格式不支持声纹定位");
   if(f.Length<44+32L*end)throw new InvalidOperationException("这一段录音尚未完整写入");
   f.Position=44+32L*ms;int n=(int)Math.Min(16000*20,(end-(long)ms)*16);
   if(n<14400)throw new InvalidOperationException("请选择至少一秒的清晰发言");var a=new float[n];for(int i=0;i<n;i++)a[i]=r.ReadInt16()/32768f;return a;
  }
 }
}
class WaveWriter:IDisposable{
 BinaryWriter w;int count,last,durable;
 public WaveWriter(string path){
  w=new BinaryWriter(new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read));
  w.Write(0x46464952);w.Write(36);w.Write(0x45564157);w.Write(0x20746d66);w.Write(16);w.Write(65537);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);w.Write(0x61746164);w.Write(0);
 }
 public void Add(float[] a){
  if(count>2000000000)throw new Exception("单场超出 WAV 时长上限");
  byte[] b=new byte[a.Length*2];for(int i=0;i<a.Length;i++){short v=(short)(a[i]*32767);b[i*2]=(byte)v;b[i*2+1]=(byte)(v>>8);}w.Write(b);count+=b.Length;
  if(count-durable>=64000)Checkpoint();
 }
 public void Publish(){if(count!=last)Sync();}
 void Sync(){w.Seek(4,SeekOrigin.Begin);w.Write(36+count);w.Seek(40,SeekOrigin.Begin);w.Write(count);w.Seek(0,SeekOrigin.End);w.Flush();last=count;}
 void Checkpoint(){
  Sync();((FileStream)w.BaseStream).Flush(true);durable=count;
 }
 public void Dispose(){try{Checkpoint();}finally{w.Dispose();}}
}

[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class DeviceEnum{}
[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Enumerator{void Skip();void GetDefaultAudioEndpoint(int flow,int role,out Device d);}
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Device{void Activate(ref Guid g,uint ctx,P param,[MarshalAs(UnmanagedType.IUnknown)]out object v);
 void OpenPropertyStore(uint mode,out P store);
 void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
}
[ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Client{
 void Initialize(int mode,uint flags,long duration,long periodicity,P fmt,P session);
 void A();void B();void C();void D();void GetMixFormat(out P fmt);void E();void Start();void Stop();void F();void G();void GetService(ref Guid id,[MarshalAs(UnmanagedType.IUnknown)]out object cap);
}
[ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Capture{void GetBuffer(out P data,out uint n,out uint flags,P pos,P time);void ReleaseBuffer(uint n);void GetNextPacketSize(out uint n);}
class Input:IAudioInput{
 Enumerator devices;Device device;Client client;Capture cap;Pcm pcm;int align;bool running;
 public Input(bool desktop){
  try{
   devices=(Enumerator)new DeviceEnum();devices.GetDefaultAudioEndpoint(desktop?0:1,0,out device);
   Guid id=typeof(Client).GUID;object obj;device.Activate(ref id,23,P.Zero,out obj);client=(Client)obj;P fmt;client.GetMixFormat(out fmt);
   try{
    var b=new byte[18+(ushort)Marshal.ReadInt16(fmt,16)];Marshal.Copy(fmt,b,0,b.Length);align=BitConverter.ToUInt16(b,12);pcm=new Pcm(b);
    client.Initialize(0,desktop?0x20000u:0u,10000000,0,fmt,P.Zero);
   }finally{Marshal.FreeCoTaskMem(fmt);}
   id=typeof(Capture).GUID;client.GetService(ref id,out obj);cap=(Capture)obj;client.Start();running=true;
  }catch{Dispose();throw;}
 }
 public bool IsDefault(bool desktop){
  Device current;devices.GetDefaultAudioEndpoint(desktop?0:1,0,out current);
  try{
   string a,b;device.GetId(out a);current.GetId(out b);
   return String.Equals(a,b,StringComparison.Ordinal);
  }finally{Marshal.ReleaseComObject(current);}
 }
 public void Drain(Queue<float> q){
  for(int i=0;i<100;i++){
   uint n,flags;cap.GetNextPacketSize(out n);if(n==0)break;P data;cap.GetBuffer(out data,out n,out flags,P.Zero,P.Zero);
   try{byte[] b=new byte[n*align];if((flags&2)==0&&data!=P.Zero)Marshal.Copy(data,b,0,b.Length);foreach(float x in pcm.Convert(b,b.Length))q.Enqueue(x);}
   finally{cap.ReleaseBuffer(n);}
  }
 }
 public void Dispose(){if(running)try{client.Stop();}catch(COMException){}foreach(object x in new object[]{cap,client,device,devices})if(x!=null)Marshal.ReleaseComObject(x);}
}
