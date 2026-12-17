using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Globalization;
using P=System.IntPtr;

class Speech:IDisposable {
 const string dll="sherpa-onnx-c-api.dll";
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern P LoadLibraryEx(string file,P unused,int flags);
 [DllImport(dll)] static extern P SherpaOnnxGetVersionStr();
 [DllImport(dll)] static extern P SherpaOnnxCreateOnlineRecognizer(ref Config c);
 [DllImport(dll)] static extern P SherpaOnnxCreateOnlineStream(P r);
 [DllImport(dll)] static extern void SherpaOnnxOnlineStreamAcceptWaveform(P s,int rate,float[] samples,int n);
 [DllImport(dll)] static extern void SherpaOnnxOnlineStreamInputFinished(P s);
 [DllImport(dll)] static extern int SherpaOnnxIsOnlineStreamReady(P r,P s);
 [DllImport(dll)] static extern void SherpaOnnxDecodeOnlineStream(P r,P s);
 [DllImport(dll)] static extern P SherpaOnnxGetOnlineStreamResult(P r,P s);
 [DllImport(dll)] static extern void SherpaOnnxDestroyOnlineRecognizerResult(P p);
 [DllImport(dll)] static extern void SherpaOnnxDestroyOnlineStream(P s);
 [DllImport(dll)] static extern void SherpaOnnxDestroyOnlineRecognizer(P r);
 [DllImport(dll)] static extern P SherpaOnnxCreateSpeakerEmbeddingExtractor(ref VoiceConfig c);
 [DllImport(dll)] static extern P SherpaOnnxSpeakerEmbeddingExtractorCreateStream(P v);
 [DllImport(dll)] static extern int SherpaOnnxSpeakerEmbeddingExtractorIsReady(P v,P s);
 [DllImport(dll)] static extern int SherpaOnnxSpeakerEmbeddingExtractorDim(P v);
 [DllImport(dll)] static extern P SherpaOnnxSpeakerEmbeddingExtractorComputeEmbedding(P v,P s);
 [DllImport(dll)] static extern void SherpaOnnxSpeakerEmbeddingExtractorDestroyEmbedding(P e);
 [DllImport(dll)] static extern void SherpaOnnxDestroySpeakerEmbeddingExtractor(P v);
 [StructLayout(LayoutKind.Sequential)] struct VoiceConfig { public P file;public int threads,debug;public P provider; }
 [StructLayout(LayoutKind.Sequential)] struct Model { public P encoder,decoder,joiner,para1,para2,ctc,tokens;public int threads;public P provider;public int debug;public P type,unit,bpe,buf;public int size;public P nemo,tone; }
 [StructLayout(LayoutKind.Sequential)] struct Config {public int rate,dim;public Model m;public P decoding;public int paths,endpoint;public float r1,r2,r3;public P hot;public float score;public P graph;public int max;public P fsts,fars;public float blank;public P buf;public int size;public P dict,lex,rules;}
 static readonly Dictionary<string,string> hashes=new Dictionary<string,string>{
 {"onnxruntime.dll","b9dba35ec85d49c0186332c19a01601ae598ede701b79dcc70de50d4dba36fa6"},
 {dll,"bcd9c4f266028b1e6f62b593958eb7daae5d72cf70ab03b059d6d53a538b6e81"},
 {"tokens.txt","6fed8c6c248516f38e7faa19404b57413e8ce259f1cbc1fa4aebc86eac32fdfd"},
 {"model.int8.onnx","68c9c943840f7d9cf3e8a4970ba50f404feb5277f611fa82b7e72267786fa84a"},
 {"voice.onnx","e6af4d4c444f3dab01d991bb9b7d5af98eb979e329f6c8880a19d5553561ed25"},
 {"bi/tokens.txt","a8e0e4ec53810e433789b54a5c0134a7eaa2ffca595a6334d54c00da858841d3"},
 {"bi/encoder.onnx","8fa764187a261844f859d7143ebaa563af5d10adfece4c18a8f414c88cba2a9b"},
 {"bi/decoder.onnx","2e3b5ec371f8899ee6acd829fd753ba45772df57a91bdf37cde3136354e7db7d"},
 {"bi/joiner.onnx","1ed689c5ed19dbaa725d9d191bb4822b5f4855a39e1ffd28cbc1f340d25b2ee0"}};
 public static string PathOf(string name){return Store.Local(Path.Combine(Store.Models,name));}
 public static bool Has(string name){return File.Exists(PathOf(name));}
 static string Check(string n){
  string p=PathOf(n);using(var f=File.OpenRead(p))using(var sha=SHA256.Create()){
   if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant()!=hashes[n])throw new Exception("组件校验失败 "+n);
  }return p;
 }
 public static void Verify(){foreach(var n in hashes.Keys)if(Has(n))Check(n);}
 List<P> mem=new List<P>();
 P Str(string a){var b=Store.Utf.GetBytes(a+"\0");P p=Marshal.AllocHGlobal(b.Length);mem.Add(p);Marshal.Copy(b,0,p,b.Length);return p;}
 P FileP(string n){Check(n);return Str(n);}
 P rec,voice;SpeechRecognitionEngine win;
 public string name="仅录音"; public bool CanVoice{get{return voice!=P.Zero;}}
 static readonly object Loading=new object();
 public Speech(string engine){lock(Loading){string cwd=Environment.CurrentDirectory;try{Environment.CurrentDirectory=Store.Models;Init(engine);}finally{Environment.CurrentDirectory=cwd;}}}
 void Init(string engine){
  bool bi=engine=="中英"||(engine=="自动"&&Has("bi/encoder.onnx"));
  if(engine=="仅录音")return;
  if(Has(dll)){
   foreach(var n in new[]{"onnxruntime.dll",dll})if(LoadLibraryEx(Check(n),P.Zero,0x900)==P.Zero)throw new Exception("运行库未加载 "+Marshal.GetLastWin32Error());
   if(!Marshal.PtrToStringAnsi(SherpaOnnxGetVersionStr()).Contains("1.12.20"))throw new Exception("模型运行库版本不符");
   if(engine!="系统"&&engine!="声纹"&&(bi||Has("model.int8.onnx"))){
    var c=new Config{rate=16000,dim=80,decoding=Str("greedy_search"),paths=4,r1=2.4f,r2=1.2f,r3=20,score=1.5f,max=3000};
    c.m.threads=2;c.m.provider=Str("cpu");
    if(bi){c.m.encoder=FileP("bi/encoder.onnx");c.m.decoder=FileP("bi/decoder.onnx");c.m.joiner=FileP("bi/joiner.onnx");c.m.tokens=FileP("bi/tokens.txt");name="中英";}
    else{c.m.ctc=FileP("model.int8.onnx");c.m.tokens=FileP("tokens.txt");name="中文";}
    rec=SherpaOnnxCreateOnlineRecognizer(ref c);if(rec==P.Zero)throw new Exception("语音模型加载失败");
   }
   if(Has("voice.onnx")){var vc=new VoiceConfig{file=FileP("voice.onnx"),threads=2,provider=Str("cpu")};voice=SherpaOnnxCreateSpeakerEmbeddingExtractor(ref vc);}
  }
  if(rec==P.Zero&&engine!="声纹"){
   if(engine=="中英"||engine=="中文")throw new Exception("缺少指定模型");
   var zh=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.Name=="zh-CN");
   if(zh!=null){win=new SpeechRecognitionEngine(zh);win.LoadGrammar(new DictationGrammar());name="系统";}
  }
 }
 public string Decode(float[] a){
  if(win!=null){
   var b=new byte[a.Length*2];for(int k=0;k<a.Length;k++){short x=(short)(a[k]*32767);b[2*k]=(byte)x;b[2*k+1]=(byte)(x>>8);}
   using(var m=new MemoryStream(b)){win.SetInputToAudioStream(m,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));try{var r=win.Recognize(TimeSpan.FromSeconds(2));return r==null?"":r.Text;}finally{win.SetInputToNull();}}
  }
  if(rec==P.Zero)return "";
  P s=SherpaOnnxCreateOnlineStream(rec);
  try{
   SherpaOnnxOnlineStreamAcceptWaveform(s,16000,a,a.Length);SherpaOnnxOnlineStreamAcceptWaveform(s,16000,new float[11200],11200);
   SherpaOnnxOnlineStreamInputFinished(s);while(SherpaOnnxIsOnlineStreamReady(rec,s)!=0)SherpaOnnxDecodeOnlineStream(rec,s);
   P r=SherpaOnnxGetOnlineStreamResult(rec,s);if(r==P.Zero)return "";
   try{P t=Marshal.ReadIntPtr(r);if(t==P.Zero)return "";int k=0;while(Marshal.ReadByte(t,k)!=0)k++;byte[] b=new byte[k];Marshal.Copy(t,b,0,k);return Store.Utf.GetString(b).Trim();}
   finally{SherpaOnnxDestroyOnlineRecognizerResult(r);}
  }finally{SherpaOnnxDestroyOnlineStream(s);}
 }
 public float[] Embed(float[] a){
  if(!CanVoice||a.Length<14400)return null;P s=SherpaOnnxSpeakerEmbeddingExtractorCreateStream(voice);
  try{SherpaOnnxOnlineStreamAcceptWaveform(s,16000,a,a.Length);SherpaOnnxOnlineStreamInputFinished(s);
   if(SherpaOnnxSpeakerEmbeddingExtractorIsReady(voice,s)==0)return null;
   P e=SherpaOnnxSpeakerEmbeddingExtractorComputeEmbedding(voice,s);if(e==P.Zero)return null;
   try{var v=new float[SherpaOnnxSpeakerEmbeddingExtractorDim(voice)];Marshal.Copy(e,v,0,v.Length);double n=Math.Sqrt(v.Sum(x=>(double)x*x));if(n<1e-8||double.IsNaN(n))return null;return v.Select(x=>(float)(x/n)).ToArray();}finally{SherpaOnnxSpeakerEmbeddingExtractorDestroyEmbedding(e);}
  }finally{SherpaOnnxDestroyOnlineStream(s);}
 }
 public void Dispose(){if(rec!=P.Zero)SherpaOnnxDestroyOnlineRecognizer(rec);if(voice!=P.Zero)SherpaOnnxDestroySpeakerEmbeddingExtractor(voice);if(win!=null)win.Dispose();foreach(var p in mem)Marshal.FreeHGlobal(p);}
}
