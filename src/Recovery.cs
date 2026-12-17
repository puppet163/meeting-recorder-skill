using System;
using System.IO;

// The exclusive marker spans startup, capture and transcription drain.
// Only this version's interrupted sessions are eligible for repair.
static class Recovery {
 const string Marker="capture-v5.lock";
 public const string Recovered="已恢复待核对";
 public static FileStream Begin(string id){
  var handle=new FileStream(Store.P(id,Marker),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
  try{handle.WriteByte(5);handle.Flush(true);return handle;}
  catch{handle.Dispose();throw;}
 }
 public static string Check(string id,string state){
  if(state!="录音中"&&state!="已暂停"&&state!="正在启动"&&state!="转写中"&&state!="整理中"&&state!="准备中")return state;
  string path=Store.P(id,Marker);
  if(!File.Exists(path))return state;
  try{
   using(var handle=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    if(handle.Length!=1||handle.ReadByte()!=5)return state;
    string current=Store.Read(Store.P(id,"state.txt"));
    if(current!=state)return current;
    string wav=Store.P(id,"录音.wav");
    string result=File.Exists(wav)&&Repair(wav)?Recovered:"未完成";
    Store.State(id,result);
    return result;
   }
  }catch(IOException){return state;}catch(UnauthorizedAccessException){return state;}
 }
 static bool Repair(string path){
  using(var f=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
   if(f.Length<46||f.Length>2000100044)return false;
   var r=new BinaryReader(f);
   // Only repair the two length fields of our 16 kHz mono PCM header.
   int[] expected={0x46464952,0,0x45564157,0x20746d66,16,65537,16000,32000,0x00100002,0x61746164,0};
   for(int i=0;i<expected.Length;i++){
    int value=r.ReadInt32();
    if(i!=1&&i!=10&&value!=expected[i])return false;
   }
   int bytes=(int)(f.Length-44)&~1;
   var w=new BinaryWriter(f);
   f.Position=4;w.Write(36+bytes);f.Position=40;w.Write(bytes);f.Flush(true);
   return true;
  }
 }
}
