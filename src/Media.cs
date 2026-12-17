using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

// Media Foundation, synchronous first audio stream. Open a fixed-disk
// byte stream, never a user-supplied URL. No temporary decoded files.
static class Media {
 const int Audio=-3,All=-2;
 static Guid Major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
 static Guid Subtype=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
 static Guid AudioType=new Guid("73647561-0000-0010-8000-00aa00389b71");
 static Guid Linear=new Guid("00000001-0000-0010-8000-00aa00389b71");
 static Guid Rate=new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
 static Guid Channels=new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
 static Guid Bits=new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
 [DllImport("mfplat.dll")]static extern int MFStartup(int version,int flags);
 [DllImport("mfplat.dll")]static extern int MFShutdown();
 [DllImport("mfplat.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int MFCreateFile(int access,int mode,int flags,string path,out IntPtr stream);
 [DllImport("mfplat.dll")]static extern int MFCreateMediaType(out MediaType type);
 [DllImport("mfreadwrite.dll")]static extern int MFCreateSourceReaderFromByteStream(IntPtr stream,IntPtr attributes,out Reader reader);
 [ComImport,Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Reader {
  void GetStreamSelection();void SetStreamSelection(int stream,int select);
  void GetNativeMediaType();void GetCurrentMediaType(int stream,out MediaType type);
  void SetCurrentMediaType(int stream,IntPtr reserved,MediaType type);
  void SetCurrentPosition();
  void ReadSample(int stream,int control,out int actual,out int flags,out long time,out Sample sample);
 }
 [ComImport,Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface MediaType {
  void A0();void A1();void A2();void A3();
  void GetUINT32(ref Guid key,out int value);
  void A5();void A6();void A7();void A8();void A9();void A10();void A11();void A12();void A13();void A14();
  void A15();void A16();void A17();void A18();void A19();void A20();
  void SetGUID(ref Guid key,ref Guid value);
 }
 [ComImport,Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Sample {
  // 30 IMFAttributes slots followed by eight IMFSample slots.
  void A0();void A1();void A2();void A3();void A4();void A5();void A6();void A7();void A8();void A9();
  void A10();void A11();void A12();void A13();void A14();void A15();void A16();void A17();void A18();void A19();
  void A20();void A21();void A22();void A23();void A24();void A25();void A26();void A27();void A28();void A29();
  void A30();void A31();void A32();void A33();void A34();void A35();void A36();void A37();
  void ConvertToContiguousBuffer(out Buffer buffer);
 }
 [ComImport,Guid("045fa593-8799-42b8-bc8d-8968c6453507"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Buffer { void Lock(out IntPtr data,out int max,out int count);void Unlock(); }
 static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
 static void Release(object o){if(o!=null)Marshal.ReleaseComObject(o);}
 static Pcm Format(Reader reader){
  MediaType type;reader.GetCurrentMediaType(Audio,out type);
  try{
   int rate,ch,bits;type.GetUINT32(ref Rate,out rate);type.GetUINT32(ref Channels,out ch);type.GetUINT32(ref Bits,out bits);
   var fmt=new byte[16];fmt[0]=1;
   BitConverter.GetBytes(checked((short)ch)).CopyTo(fmt,2);BitConverter.GetBytes(rate).CopyTo(fmt,4);BitConverter.GetBytes(checked((short)bits)).CopyTo(fmt,14);
   return new Pcm(fmt);
  }finally{Release(type);}
 }
 static byte[] Copy(Sample sample){
  Buffer buffer;sample.ConvertToContiguousBuffer(out buffer);
  try{
   IntPtr data;int max,count;buffer.Lock(out data,out max,out count);
   try{
    if(count<0||count>max||count>16777216)throw new InvalidDataException("音频帧异常");
    var bytes=new byte[count];Marshal.Copy(data,bytes,0,count);return bytes;
   }finally{buffer.Unlock();}
  }finally{Release(buffer);}
 }
 static IEnumerable<float[]> Decode(string path){
  Check(MFStartup(0x20070,0));
  IntPtr stream=IntPtr.Zero;Reader reader=null;MediaType type=null;
  try{
   Check(MFCreateFile(1,0,0,path,out stream));
   Check(MFCreateSourceReaderFromByteStream(stream,IntPtr.Zero,out reader));
   reader.SetStreamSelection(All,0);reader.SetStreamSelection(Audio,1);
   Check(MFCreateMediaType(out type));
   type.SetGUID(ref Major,ref AudioType);type.SetGUID(ref Subtype,ref Linear);
   reader.SetCurrentMediaType(Audio,IntPtr.Zero,type);
   Pcm pcm=Format(reader);bool any=false;
   while(true){
    int streamIndex,flags;long time;Sample sample;
    reader.ReadSample(Audio,0,out streamIndex,out flags,out time,out sample);
    try{
     if((flags&1)!=0)throw new InvalidDataException("音频读取失败");
     if((flags&32)!=0)pcm=Format(reader);
     if(sample!=null){
      byte[] bytes=Copy(sample);
      var data=pcm.Convert(bytes,bytes.Length);
      if(data.Length>0){any=true;yield return data;}
     }
     if((flags&2)!=0)break;
    }finally{Release(sample);}
   }
   if(!any)throw new InvalidDataException("没有可用的音轨");
  }finally{
   Release(type);Release(reader);if(stream!=IntPtr.Zero)Marshal.Release(stream);MFShutdown();
  }
 }
 public static IEnumerable<float[]> Read(string file){
  string path=Store.Local(file);
  string ext=Path.GetExtension(path).ToLowerInvariant();
  if(ext==".wav")return Pcm.Wav(path);
  if(ext!=".mp3"&&ext!=".m4a"&&ext!=".aac"&&ext!=".mp4")throw new InvalidDataException("仅支持 WAV、MP3、M4A、AAC 和 MP4");
  // Reject renamed playlists before invoking the system media reader.
  using(var input=File.OpenRead(path)){
   var h=new byte[12];
   bool full=input.Read(h,0,h.Length)==h.Length;
   string tag=System.Text.Encoding.ASCII.GetString(h);
   bool iso=tag.Substring(4,4)=="ftyp";
   bool audio=tag.StartsWith("ID3",StringComparison.Ordinal)||(h[0]==255&&(h[1]&224)==224);
   if(!full||((ext==".mp4"||ext==".m4a")?!iso:!audio))
    throw new InvalidDataException("音视频文件头无效，请检查格式或转为 PCM WAV");
  }
  return ReadCompressed(path);
 }
 static IEnumerable<float[]> ReadCompressed(string path){
  using(var it=Decode(path).GetEnumerator()){
   while(true){
    bool next;
    try{next=it.MoveNext();}
    catch(COMException e){throw new InvalidDataException("未能解码，请检查音轨或转为 PCM WAV（"+e.ErrorCode.ToString("X8")+"）");}
    catch(DllNotFoundException){throw new InvalidDataException("系统缺少媒体组件，请使用 PCM WAV");}
    if(!next)yield break;
    yield return it.Current;
   }
  }
 }
}
