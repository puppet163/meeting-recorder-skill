"""Interrupt only our own sample replay in an isolated meeting directory."""
import json, os, subprocess, sys, time, wave
from pathlib import Path

cli, home, demo = [Path(p).resolve() for p in sys.argv[1:]]
home.mkdir()
os.environ["MEETING_HOME"] = str(home)
key = "20261218-000001-000-abc123"
folder = home / "meetings" / key
folder.mkdir(parents=True)
for name, value in {"title.txt":"演练", "state.txt":"准备中", "replay.txt":str(demo),
                    "逐字稿.txt":"保留校订", "segments.jsonl":""}.items():
    (folder / name).write_text(value, encoding="utf8")
wav = folder / "录音.wav"

def status():
    return json.loads(subprocess.check_output([cli, "status", key], timeout=10))

proc = subprocess.Popen([cli, "--simulate", key], creationflags=subprocess.CREATE_NO_WINDOW)
try:
    for _ in range(300):
        if wav.exists() and wav.stat().st_size > 105000:
            break
        assert proc.poll() is None
        time.sleep(.1)
    assert status()["state"] == "录音中"
    assert wav.stat().st_size > 105000
finally:
    if proc.poll() is None:
        proc.kill()
    proc.wait(timeout=10)
before = wav.read_bytes()
script = (folder / "逐字稿.txt").read_bytes()
assert script.startswith("保留校订".encode())
assert status()["state"] == "已恢复待核对"
after = wav.read_bytes()
assert len(after) == len(before) and after[44:] == before[44:]
assert (folder / "逐字稿.txt").read_bytes() == script
with wave.open(str(wav)) as f:
    assert f.getnframes() == (len(after)-44)//2
assert status()["state"] == "已恢复待核对" and wav.read_bytes() == after
print("samples", (len(after)-44)//2, "old header", int.from_bytes(before[40:44],"little")//2)
for suffix, marker, expected in [("1",False,"录音中"),("2",True,"未完成")]:
    key = key[:-1]+suffix
    d = folder.parent/key
    d.mkdir()
    (d/"state.txt").write_text("录音中",encoding="utf8")
    if marker:
        (d/"capture-v5.lock").write_bytes(b"\x05")
    (d/"录音.wav").write_bytes(b"?"*200)
    assert status()["state"] == expected and (d/"录音.wav").read_bytes() == b"?"*200
print("recovery ok")
