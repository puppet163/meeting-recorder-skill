"""在新目录独立回归。参数依次为 meeting.exe、新测试目录、模型准备目录。"""

import json
import os
from pathlib import Path
import subprocess
import sys
import wave


PROBE = r"""
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
static class Probe {
 static Assembly app;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type Type(string name){return app.GetType(name,true);}
 static object Call(string type,string name,params object[] args){
  return Type(type).GetMethods(Static).Single(m=>m.Name==name&&m.GetParameters().Length==args.Length).Invoke(null,args);
 }
 static object New(string type,params object[] args){return Activator.CreateInstance(Type(type),args);}
 static object Method(object o,string name,params object[] args){return o.GetType().GetMethod(name).Invoke(o,args);}
 static void Row(string id,int ms,int end,string text){
  var r=New("Row");
  r.GetType().GetField("ms").SetValue(r,ms);
  r.GetType().GetField("end").SetValue(r,end);
  r.GetType().GetField("who").SetValue(r,"待确认");
  r.GetType().GetField("text").SetValue(r,text);
  Call("Store","Record",id,r);
 }
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 static void Main(string[] a){
  Console.OutputEncoding=new UTF8Encoding(false);
  app=Assembly.LoadFrom(a[0]);
  Call("Store","Init");
  if(a[1]=="edit"){Call("Speakers","Edit",a[2],File.ReadAllText(a[3]),File.ReadAllText(a[4]));return;}
  if(a[1]=="lines"){Call("Store","Tell",Call("Speakers","Lines",a[2]));return;}
  if(a[1]=="append"){
   for(int i=0;i<30;i++){Row(a[2],10000+1000*i,11000+i*1000,"新字幕 "+i);Thread.Sleep(5);}
   return;
  }
  string id=(string)Call("Store","Create","虚构录音");
  string wav=(string)Call("Store","P",id,"录音.wav");
  var frames=(IEnumerable<float[]>)Call("Pcm","Wav",a[2]);
  var samples=frames.SelectMany(x=>x).Take(48000).ToArray();
  int ms=samples.Length/16;
  Check(ms>=1200,"样音不够长");
  Array.Resize(ref samples,ms*16);
  object people=New("People");
  using(var w=(IDisposable)New("WaveWriter",wav)){
   Method(w,"Add",samples);
   Method(w,"Publish");
   float[] audio=(float[])Call("Pcm","Part",wav,0,ms);
   Check(audio.Length==samples.Length,"在写 WAV 的最后一帧未完成读取");
   Row(id,0,ms,"原始发言");
   Call("Store","State",id,"录音中");
   Console.WriteLine(id);
   Console.ReadLine();
   Call("Store","State",id,"已暂停");
   Console.WriteLine("paused");
   Console.ReadLine();
   using(var speech=(IDisposable)New("Speech","声纹")){
    var voice=(float[])Method(speech,"Embed",audio);
    double score;
    object[] who={voice,0d};
    string label=(string)Method(people,"Who",who);
    score=(double)who[1];
    Check(label=="候选 样本甲 · 主持"&&score>=.60,"已有识别实例未读到刚登记的声纹");
   }
  }
  Call("Store","State",id,"已完成");
 }
}
"""


def run(command, *, expected=0, env=None):
    p = subprocess.run(command, env=env, capture_output=True, encoding="utf-8", timeout=60)
    assert p.returncode == expected, (command, p.stdout, p.stderr, p.returncode)
    return [json.loads(line) for line in p.stdout.splitlines() if line.strip()]


def write(path, value, *, bom=False):
    with path.open("xb") as file:
        file.write(value.encode("utf-8-sig" if bom else "utf-8"))


def fixture(root, number, chunks, specs):
    ident = f"20261217-120000-000-{number:06x}"
    folder = root / "meetings" / ident
    folder.mkdir()
    write(folder / "title.txt", "旧稿重匹配测试")
    write(folder / "state.txt", "已完成")
    with (folder / "录音.wav").open("xb") as f, wave.open(f, "wb") as wav:
        wav.setparams((1, 2, 16000, 0, "NONE", "not compressed"))
        wav.writeframes(chunks)
    raw, transcript = [], []
    for ms, end, phrase, rendered in specs:
        if phrase is None:
            raw.append("{损坏")
            continue
        raw.append(json.dumps(dict(ms=ms, end=end, who="待确认", text=phrase), ensure_ascii=False))
        if rendered is not None:
            transcript.append(f"00:00:{ms//1000:02}  {rendered}\r\n")
    write(folder / "segments.jsonl", "\r\n".join(raw) + "\r\n")
    write(folder / "逐字稿.txt", "".join(transcript), bom=True)
    return ident, folder


def main():
    cli, qa, prep = (Path(arg).resolve() for arg in sys.argv[1:4])
    qa.mkdir(parents=True, exist_ok=False)
    src = qa / "SpeakerProbe.cs"
    write(src, PROBE)
    probe = qa / "SpeakerProbe.exe"
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    result = subprocess.run([csc, "/nologo", "/langversion:5", "/codepage:65001",
                             "/platform:x64", f"/out:{probe}", src], capture_output=True, timeout=30)
    assert result.returncode == 0, result.stdout
    home = qa / "data"
    models = dict(os.environ, MEETING_HOME=str(home), MEETING_MODELS=str(prep / "offline"))
    no_model = dict(models, MEETING_MODELS=str(qa / "no-model"))

    def meeting(*args, expected=0, env=no_model):
        return run([cli, *map(str, args)], expected=expected, env=env)

    def invoke(*args, expected=0):
        return run([probe, cli, *map(str, args)], expected=expected, env=models)

    assert meeting("version") == [{"version": "0.4.0"}]
    roster = qa / "名单.txt"
    write(roster, "姓名,角色\r\n样本甲,主持\r\n样本甲\t主持\r\n样本乙\r\nAlex,记录\r\nalex，研发\r\n", bom=True)
    assert meeting("roster-import", roster) == [{"added": 4}]
    assert meeting("roster-import", roster) == [{"added": 0}]

    assert {p["role"] for p in meeting("roster") if p["name"].lower()=="alex"} == {"记录","研发"}
    with subprocess.Popen([probe, cli, "active", prep / "0.wav"], env=models,
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding="utf-8") as live:
        try:
            ident = live.stdout.readline().strip()
            assert ident
            active = home / "meetings" / ident
            raw = (active / "segments.jsonl").read_bytes()
            assert invoke("lines", ident)[0][0]["line"] == 1
            assert meeting("rematch", ident, expected=2)
            assert meeting("assign", ident, 1, "样本乙", "记录")
            assert invoke("lines", ident)[0][0]["who"] == "样本乙 · 记录"
            assert meeting("people") == []
            assert meeting("assign", ident, 1, "样本甲", "主持", "--remember", expected=2)
            live.stdin.write("\n")
            live.stdin.flush()
            assert live.stdout.readline().strip() == "paused"
            assert meeting("assign", ident, 1, "样本甲", "主持", "--remember", env=models)
            assert (active / "segments.jsonl").read_bytes() == raw
            live.stdin.write("\n")
            live.stdin.flush()
            assert live.wait(timeout=45) == 0
        finally:
            if live.poll() is None:
                live.terminate()
    print("录音中无模型指派、暂停中登记、同场候选更新通过", flush=True)

    assert meeting("enroll", ident, 1, "样本甲", "主持", expected=2)
    old_profile = meeting("people")[0]
    assert meeting("enroll", ident, 1, "样本甲", "主持", env=models) == [{"profile": old_profile["id"]}]
    old_voice = json.loads((home / "people" / (old_profile["id"] + ".json")).read_text(encoding="utf8"))
    old_voice["id"] = "20200101-000000-000-abcdef"
    write(home / "people" / (old_voice["id"] + ".json"), json.dumps(old_voice))
    assert len(meeting("roster")) == 5 and meeting("people") == [old_profile]
    assert all("voice" not in p for p in meeting("roster"))

    script = active / "逐字稿.txt"
    original = qa / "原始.txt"
    updated = qa / "校订.txt"
    write(original, script.read_bytes().decode("utf8"))
    write(updated, original.read_bytes().decode("utf8").replace("原始发言", "校订后的发言").rstrip("\r\n"))
    with subprocess.Popen([probe, cli, "append", ident], env=models) as append:
        invoke("edit", ident, original, updated)
        assert append.wait(timeout=15) == 0
    result = script.read_text(encoding="utf8").splitlines()
    assert "校订后的发言" in result[0] and len(result) == 31
    assert [line.rsplit(" ", 1)[1] for line in result[1:]] == list(map(str, range(30)))
    assert subprocess.run([probe, cli, "edit", ident, original, updated], env=models,
                          capture_output=True, timeout=15).returncode != 0
    print("跨进程校订与追加通过，过期校订被拒绝", flush=True)

    with wave.open(str(active / "录音.wav"), "rb") as wav:
        audio = wav.readframes(wav.getnframes())
    duration = len(audio) // 32
    take = [(i*duration, (i+1)*duration) for i in range(6)]
    ident, old = fixture(home, 1, audio*6, [
        (*take[0], "建议甲", "待确认  建议甲"),
        (0, 0, None, None),
        (*take[1], "手改正文", "待确认  新正文"),
        (*take[2], "手改标签", "人工确认  手改标签"),
        (*take[3], "无可对应", None),
        (*take[4], "建议乙", "待确认  建议乙"),
        (take[5][0], take[5][1]+500, "原声不全", "待确认  原声不全"),
        (25000, 26000, "重复", "待确认  重复"),
        (25000, 26000, "重复", "待确认  重复"),
    ])
    transcript = old / "逐字稿.txt"
    saved = transcript.read_bytes()
    originals = [(old / p).read_bytes() for p in ("segments.jsonl", "录音.wav")]
    review = meeting("rematch", ident, env=models)[0]
    assert [c["line"] for c in review["changes"]] == [1, 6] and review["skipped"] == 7, review
    revision = review["revision"]
    assert meeting("rematch-apply", ident, revision, "1,3", expected=2, env=models)
    write(old / "纪要-20261217-120000-000-aaaaaa.md", "虚构纪要")
    assert meeting("rematch-apply", ident, revision, "6,6", env=models) == [{"applied": 1}]
    text = transcript.read_text(encoding="utf-8-sig")
    assert "样本甲 · 主持  建议乙" in text and "待确认  建议甲" in text
    assert "待确认  新正文" in text and "人工确认  手改标签" in text
    assert next(old.glob("重匹配前-*.txt")).read_bytes() == saved
    assert meeting("export", ident, "docx", expected=2)[0]["error"].startswith("原文已修改")
    assert meeting("rematch-apply", ident, revision, "1", expected=2, env=models)
    assert meeting("rematch-undo", ident) == [{"undone": 1}]
    assert transcript.read_bytes() == saved
    assert meeting("rematch-undo", ident, expected=2)
    assert [(old / p).read_bytes() for p in ("segments.jsonl", "录音.wav")] == originals

    revision = meeting("rematch", ident, env=models)[0]["revision"]
    edit_before, edit_after = qa / "重匹配校订前.txt", qa / "重匹配校订后.txt"
    write(edit_before, saved.decode("utf-8-sig"))
    write(edit_after, saved.decode("utf-8-sig").replace("建议甲", "手工校订甲"))
    invoke("edit", ident, edit_before, edit_after)
    assert meeting("rematch-apply", ident, revision, "1", expected=2, env=models)
    review = meeting("rematch", ident, env=models)[0]
    assert [c["line"] for c in review["changes"]] == [6]
    assert meeting("rematch-apply", ident, review["revision"], "6", env=models) == [{"applied": 1}]
    assert meeting("assign", ident, 3, "人工确认", "记录")
    assert meeting("rematch-undo", ident, expected=2)
    assert "人工确认 · 记录  新正文" in transcript.read_text(encoding="utf-8")
    print("旧稿保护、选择性应用、版本失效、备份、撤销和纪要过期通过", flush=True)


if __name__ == "__main__":
    main()
