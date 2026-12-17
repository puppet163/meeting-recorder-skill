using System;
using System.Runtime.InteropServices;
using P=System.IntPtr;

partial class Speech {
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern P SherpaOnnxCreateOfflineRecognizer(ref OfflineConfig config);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern void SherpaOnnxDestroyOfflineRecognizer(P recognizer);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern P SherpaOnnxCreateOfflineStream(P recognizer);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern void SherpaOnnxDestroyOfflineStream(P stream);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern void SherpaOnnxAcceptWaveformOffline(P stream,int rate,[In] float[] samples,int count);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern void SherpaOnnxDecodeOfflineStream(P recognizer,P stream);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern P SherpaOnnxGetOfflineStreamResult(P stream);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]
 static extern void SherpaOnnxDestroyOfflineRecognizerResult(P result);

 // sherpa-onnx 1.12.20 c-api.h
 [StructLayout(LayoutKind.Sequential)]
 struct WhisperModel {
  public P encoder,decoder,language,task;
  public int tailPaddings;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct SenseVoiceModel {
  public P model,language;
  public int useItn;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct CanaryModel {
  public P encoder,decoder,sourceLanguage,targetLanguage;
  public int usePnc;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct OfflineModel {
  public P transducerEncoder,transducerDecoder,transducerJoiner;
  public P paraformer,nemoCtc;
  public WhisperModel whisper;
  public P tdnn,tokens;
  public int threads,debug;
  public P provider,modelType,modelingUnit,bpeVocab,telespeechCtc;
  public SenseVoiceModel senseVoice;
  public P moonshinePreprocessor,moonshineEncoder,moonshineUncachedDecoder,moonshineCachedDecoder;
  public P fireRedAsrEncoder,fireRedAsrDecoder,dolphin,zipformerCtc;
  public CanaryModel canary;
  public P wenetCtc,omnilingual;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct OfflineLm {
  public P model;
  public float scale;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct OfflineConfig {
  public int rate,dimension;
  public OfflineModel model;
  public OfflineLm lm;
  public P decoding;
  public int paths;
  public P hotwords;
  public float hotwordsScore;
  public P ruleFsts,ruleFars;
  public float blankPenalty;
  public P homophoneDict,homophoneLexicon,homophoneRuleFsts;
 }

 void InitOffline(string engine,string[] required){
  var config=new OfflineConfig{rate=16000,dimension=80,decoding=Str("greedy_search"),paths=4};
  P model=FileP(required[0]);
  config.model.tokens=FileP(required[1]);
  config.model.threads=2;
  config.model.provider=Str("cpu");
  if(engine=="sense"){
   config.model.senseVoice=new SenseVoiceModel{model=model,language=Str("auto"),useItn=1};
  }else{
   config.model.zipformerCtc=model;
  }
  offline=SherpaOnnxCreateOfflineRecognizer(ref config);
  if(offline==P.Zero)throw new Exception("语音模型加载失败 "+engine);
 }

 string DecodeOffline(float[] audio){
  if(audio.Length==0)return "";
  P stream=SherpaOnnxCreateOfflineStream(offline);
  if(stream==P.Zero)throw new Exception("语音流创建失败");
  try{
   SherpaOnnxAcceptWaveformOffline(stream,16000,audio,audio.Length);
   SherpaOnnxDecodeOfflineStream(offline,stream);
   P result=SherpaOnnxGetOfflineStreamResult(stream);
   if(result==P.Zero)return "";
   try{return ResultText(result);}
   finally{SherpaOnnxDestroyOfflineRecognizerResult(result);}
  }finally{
   SherpaOnnxDestroyOfflineStream(stream);
  }
 }
}
