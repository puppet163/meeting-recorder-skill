"""Generate short local test fixtures with ffmpeg. Never open a microphone."""
import json, os, subprocess, sys, wave, hashlib
from pathlib import Path

cli, home, demo = map(lambda p:Path(p).resolve(),sys.argv[1:])
home.mkdir()
os.environ["MEETING_HOME"] = str(home)
origin = hashlib.sha256(demo.read_bytes()).digest()
with wave.open(str(demo)) as w:
    seconds = min(6,w.getnframes()/w.getframerate())

def generate(path, video, audio):
    args = ["ffmpeg","-v","error","-nostdin","-n"]
    if video:
        args += ["-f","lavfi","-i","color=s=64x64:r=2:d=6"]
    if audio:
        args += ["-i",demo,"-ac","2","-ar","44100"]
    subprocess.run([*args,"-t","6",path],check=True,timeout=30)

for kind in ["mp3","m4a","aac","mp4","silent","broken"]:
    path = home/("虚构 样音."+kind if kind not in ("silent","broken") else kind+".mp4")
    if kind == "broken":
        path.write_bytes(b"invalid media")
    else:
        generate(path,kind in ("mp4","silent"),kind!="silent")
    digest = hashlib.sha256(path.read_bytes()).digest()
    proc = subprocess.run([cli,"import",path,"导入测试","--model","bi"],capture_output=True,timeout=120)
    data = json.loads(proc.stdout)
    assert hashlib.sha256(path.read_bytes()).digest()==digest
    if kind in ("silent","broken"):
        assert proc.returncode==2 and "error" in data, data
        print(kind,data["error"],flush=True)
        continue
    assert proc.returncode==0 and data["state"]=="已完成",data
    folder = home/"meetings"/data["id"]
    with wave.open(str(folder/"录音.wav")) as w:
        duration = w.getnframes()/w.getframerate()
        assert w.getframerate()==16000 and w.getnchannels()==1
        assert abs(duration-seconds)<.15,(kind,duration,seconds)
    assert (folder/"逐字稿.txt").read_text(encoding="utf8").strip()
    print(kind,duration,"ok",flush=True)
assert hashlib.sha256(demo.read_bytes()).digest()==origin
