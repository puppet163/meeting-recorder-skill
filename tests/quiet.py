"""离线回归。参数为程序、新测试目录、synth.wav、本地模型目录。"""

import argparse
import difflib
import json
import math
import os
from pathlib import Path
import random
import re
import struct
import subprocess
import wave


RATE = 16000
PROBE = r"""
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
class QuietProbe {
 static Type meeting;
 const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object Get(object target,string field){return target.GetType().GetField(field,Fields).GetValue(target);}
 static object NewMeeting(){return Activator.CreateInstance(meeting,new object[]{"probe",null});}
 static void Tick(object m,float[] frame){meeting.GetMethod("Tick",Fields).Invoke(m,new object[]{frame});}
 static void Flush(object m){meeting.GetMethod("Flush",Fields).Invoke(m,null);}
 static void Check(bool result,string label){if(!result)throw new Exception(label);}
 static IEnumerable Cuts(object m){return (IEnumerable)Get(m,"queue");}
 static int Count(object m){return (int)Cuts(m).GetType().GetProperty("Count").GetValue(Cuts(m),null);}
 static void Feed(object m,int frames,bool voice){
  for(int i=0;i<frames;i++){
   var b=new float[480];
   if(voice)for(int k=0;k<b.Length;k++)b[k]=((i%2==0?.002f:.004f)*(k%2==0?1:-1));
   Tick(m,b);
  }
 }
 static void Main(string[] args){
  meeting=Assembly.LoadFrom(args[0]).GetType("Meeting",true);
  foreach(string file in new[]{args[1],args[2]}){
   var quiet=NewMeeting();
   using(var input=new System.IO.BinaryReader(System.IO.File.OpenRead(file))){
    input.BaseStream.Position=44;
    while(input.BaseStream.Position<input.BaseStream.Length){
     var frame=new float[480];
     for(int k=0;k<frame.Length;k++)frame[k]=input.ReadInt16()/32768f;
     Tick(quiet,frame);
    }
   }
   Flush(quiet);Check(Count(quiet)==0,"silence or steady noise queued for ASR");
  }
  var m=NewMeeting();
  Feed(m,6,false);Feed(m,10,true);Feed(m,12,false);Feed(m,10,true);Feed(m,19,false);
  Check(Count(m)==1,"short pause split speech or long pause failed to end it");
  Feed(m,10,true);Flush(m);
  Check(Count(m)==2,"speech after a pause was lost");
  var entries=Cuts(m).GetEnumerator();entries.MoveNext();
  var first=entries.Current;
  var raw=(float[])Get(first,"data");
  Check((int)Get(first,"ms")==0&&raw.Length==1500*16&&raw[6*480]==.002f,"pre-roll, tail or raw input");
  entries.MoveNext();Check((int)Get(entries.Current,"ms")==1500,"timestamp after pause");
  var boost=meeting.GetMethod("ForRecognition",BindingFlags.Static|BindingFlags.NonPublic);
  var changed=(float[])boost.Invoke(null,new object[]{raw});
  Check(raw[6*480]==.002f&&changed[6*480]>.002f&&changed[6*480]<=.024001f,"private gain copy");
  var withPeak=new float[16000];withPeak[0]=.2f;
  changed=(float[])boost.Invoke(null,new object[]{withPeak});
  Check(changed[0]>.2f&&changed[0]<=.950001f&&withPeak[0]==.2f,"gain peak limit");
  var busy=NewMeeting();
  for(int i=0;i<31;i++){Feed(busy,10,true);Flush(busy);}
  Check(Count(busy)==30&&((IList)Get(busy,"droppedCuts")).Count==1,"full live queue blocked or lost its marker");
 }
}
"""


def read_wav(path):
    with wave.open(str(path), "rb") as wav:
        assert (wav.getnchannels(), wav.getsampwidth()) == (1, 2)
        samples = [sample for (sample,) in struct.iter_unpack("<h", wav.readframes(wav.getnframes()))]
        return wav.getframerate(), samples


def fixture(path):
    rate, source = read_wav(path)
    assert rate >= RATE
    # 与当前导入的采样步进一致，再裁掉合成样音开头的空白。
    speech = [source[(i * rate + RATE - 1) // RATE - 1] for i in range(1, len(source) * RATE // rate + 1)]
    onset = next(i for i, sample in enumerate(speech) if abs(sample) >= 96)
    return speech[onset:]


def make_wav(path, samples):
    with path.open("xb") as out, wave.open(out, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack(f"<{len(samples)}h", *samples))
    return path


def command(argv, env, timeout=60):
    result = subprocess.run(argv, env=env, text=True, encoding="utf-8", errors="replace",
                            capture_output=True, timeout=timeout)
    if result.returncode:
        raise RuntimeError((argv, result.stdout, result.stderr))
    return result.stdout


def transcribe(exe, work, models, engine, audio):
    work.mkdir(exist_ok=False)
    (work / "settings.json").write_text(json.dumps({"engine": engine}), encoding="utf-8")
    env = dict(os.environ, MEETING_HOME=str(work), MEETING_MODELS=str(models))
    result = json.loads(command([exe, "import", audio, audio.stem], env))
    assert result["state"] == "已完成", result
    meeting = work / "meetings" / result["id"]
    rate, source = read_wav(audio)
    stored_rate, stored = read_wav(meeting / "录音.wav")
    assert rate == stored_rate == RATE
    assert stored == [int(sample * 32767 / 32768) for sample in source], "WAV 内容被改变"
    rows = [json.loads(row) for row in (meeting / "segments.jsonl").read_text(encoding="utf-8").splitlines()]
    assert all(0 <= row["ms"] < row["end"] <= len(source) // 16 for row in rows), rows
    content = re.sub(r"[\W_]", "", "".join(row["text"] for row in rows)).lower()
    return rows, content


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("exe", "output", "synth", "models"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--engine", choices=["中文", "中英"], default="中英")
    parser.add_argument("--baseline", type=Path)
    args = parser.parse_args()
    work = args.output.resolve()
    work.mkdir(exist_ok=False)
    exe, models = args.exe.resolve(), args.models.resolve()
    speech = fixture(args.synth)
    rng = random.Random(413)
    normal = make_wav(work / "normal.wav", speech)
    weak = make_wav(work / "weak.wav", [round(x * .04) for x in speech])
    very_weak = make_wav(work / "very-weak.wav", [round(x * .02) for x in speech])
    mixed = make_wav(work / "weak-in-noise.wav", [
        round(.06 * x + 35 * math.sin(i * 2 * math.pi * 173 / RATE) + rng.randint(-38, 38))
        for i, x in enumerate([0] * RATE + speech)
    ])
    silence = make_wav(work / "silence.wav", [0] * (480 * 240))
    noise = make_wav(work / "steady-noise.wav", [
        round(amplitude * (.6 * math.sin(i * 2 * math.pi * 163 / RATE) + rng.uniform(-1, 1)))
        for amplitude in (620, 140, 1200, 340) for i in range(480 * 100)
    ])

    probe_source = work / "QuietProbe.cs"
    with probe_source.open("x", encoding="utf-8") as source:
        source.write(PROBE)
    probe = work / "QuietProbe.exe"
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    command([compiler, "/nologo", "/langversion:5", "/platform:x64", f"/out:{probe}", probe_source], os.environ)
    command([probe, exe, silence, noise], os.environ, timeout=20)
    print("切段检查通过。前滚、停顿、持续噪声、增益上限和满队列。", flush=True)

    _, reference = transcribe(exe, work / "normal", models, args.engine, normal)
    assert len(reference) >= 24, reference
    print(f"{args.engine}常规音量识别 {len(reference)} 字。", flush=True)
    transcripts = {}
    for audio, minimum in ((weak, .70), (very_weak, .55), (mixed, .60)):
        rows, content = transcribe(exe, work / (audio.stem + "-result"), models, args.engine, audio)
        transcripts[audio] = content
        similarity = difflib.SequenceMatcher(None, reference, content, autojunk=False).ratio()
        print(f"{audio.stem} 识别 {len(content)} 字，相似度 {similarity:.0%}。", flush=True)
        assert similarity >= minimum, (reference, content, similarity)
        if audio != mixed:
            assert rows[0]["ms"] <= 30, rows[0]
    for audio in (silence, noise):
        rows, _ = transcribe(exe, work / (audio.stem + "-result"), models, args.engine, audio)
        assert not rows, rows

    if args.baseline:
        old = args.baseline.resolve()
        _, old_normal = transcribe(old, work / "old-normal", models, args.engine, normal)
        _, old_weak = transcribe(old, work / "old-very-weak", models, args.engine, very_weak)
        new_weak = transcripts[very_weak]
        old_ratio = difflib.SequenceMatcher(None, old_normal, old_weak, autojunk=False).ratio()
        new_ratio = difflib.SequenceMatcher(None, old_normal, new_weak, autojunk=False).ratio()
        print(f"极弱样音对旧版常规音量逐字稿的相似度由 {old_ratio:.0%} 提高到 {new_ratio:.0%}。", flush=True)
        assert len(old_normal) >= 24 and new_ratio >= old_ratio + .3, (old_normal, old_weak, new_weak)


if __name__ == "__main__":
    main()
