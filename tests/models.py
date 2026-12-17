"""Integration: meeting.exe, fresh test directory, model root with all 4 new profiles, local WAV."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

exe, root, models, wav = [Path(x).resolve() for x in sys.argv[1:]]
root.mkdir(parents=True)
env = dict(os.environ, MEETING_HOME=str(root), MEETING_MODELS=str(models))


def call(*args, error=False):
    r = subprocess.run([exe, *map(str, args)], env=env, capture_output=True, timeout=90)
    assert r.returncode == (2 if error else 0), (args, r.returncode, r.stdout[:230])
    return json.loads(r.stdout.decode("utf-8-sig"))


inventory = call("models", "list")
assert inventory["selected"] == "auto"
config = root/"settings.json"
assert not config.exists()
assert call("models","recommend","meeting")["candidate"] == "sense"
assert call("models","recommend","bilingual")["candidate"] == "xasr"
call("models","recommend","invalid",error=True)
call("models", "rollback", error=True)
for model in ("sense", "xasr", "zhpro", "zhmeet"):
    assert call("models", "check", model)["loaded"] == model
assert not config.exists()
config.write_text(json.dumps({"source": "电脑声音", "port": 0, "model": "preserve-me"}), encoding="utf8")
assert call("models", "use", "zhmeet")["changed"]
assert not call("models", "use", "zhmeet")["changed"]
assert call("models", "use", "sense")["loaded"] == "sense"
assert call("doctor")["engine"] == "sense"
assert call("models", "rollback")["loaded"] == "zhmeet"
before = config.read_bytes()
assert json.loads(before)["model"] == "preserve-me"
call("models", "use", "../invalid", error=True)
call("import", wav, "--model", "invalid", error=True)
assert not list((root/"meetings").iterdir())
result = call("import", wav, "single", "--model", "sense")
assert result["model"] == "sense"
assert (root/"meetings"/result["id"]/"逐字稿.txt").stat().st_size > 0
assert config.read_bytes() == before

# Use an isolated partially-installed root, then corrupt the candidate only.
bad = root/"partial"
bad.mkdir()
env["MEETING_MODELS"] = str(bad)
assert call("models","recommend","meeting")["candidate"] is None
call("models", "use", "sense", error=True)
for name in ["sherpa-onnx-c-api.dll", "onnxruntime.dll", "sense/tokens.txt"]:
    (bad/name).parent.mkdir(exist_ok=True)
    shutil.copyfile(models/name, bad/name)
(bad/"sense/model.int8.onnx").write_bytes(b"invalid")
assert "校验" in call("models", "use", "sense", error=True)["error"]
assert config.read_bytes() == before
print("PASS load four profiles, switch, rollback, one-shot, invalid/missing/corrupt, config preservation")
