"""Optional model installer for Windows x64 (Python 3.10+, standard library).
Only invoked explicitly. Reads public, uncredentialed URLs. Never opens a meeting.
"""
import argparse
import os
import hashlib
import io
from pathlib import Path
import sys
import tarfile
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, build_opener
import zipfile

# Each extracted runtime or model is checked against the bytes accepted by Speech.cs.
HASHES = {
    "onnxruntime.dll": "b9dba35ec85d49c0186332c19a01601ae598ede701b79dcc70de50d4dba36fa6",
    "sherpa-onnx-c-api.dll": "bcd9c4f266028b1e6f62b593958eb7daae5d72cf70ab03b059d6d53a538b6e81",
    "tokens.txt": "6fed8c6c248516f38e7faa19404b57413e8ce259f1cbc1fa4aebc86eac32fdfd",
    "model.int8.onnx": "68c9c943840f7d9cf3e8a4970ba50f404feb5277f611fa82b7e72267786fa84a",
    "voice.onnx": "e6af4d4c444f3dab01d991bb9b7d5af98eb979e329f6c8880a19d5553561ed25",
    "bi/tokens.txt": "a8e0e4ec53810e433789b54a5c0134a7eaa2ffca595a6334d54c00da858841d3",
    "bi/encoder.onnx": "8fa764187a261844f859d7143ebaa563af5d10adfece4c18a8f414c88cba2a9b",
    "bi/decoder.onnx": "2e3b5ec371f8899ee6acd829fd753ba45772df57a91bdf37cde3136354e7db7d",
    "bi/joiner.onnx": "1ed689c5ed19dbaa725d9d191bb4822b5f4855a39e1ffd28cbc1f340d25b2ee0"
}
RUNTIME = ("https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/"
           "1.12.20/org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.20.nupkg")
RELEASE = "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
ZH = RELEASE + "asr-models/sherpa-onnx-streaming-zipformer-small-ctc-zh-int8-2025-04-01.tar.bz2"
VOICE = RELEASE + "speaker-recongition-models/3dspeaker_speech_campplus_sv_zh-cn_16k-common.onnx"
BI = ("https://huggingface.co/csukuangfj/sherpa-onnx-streaming-zipformer-"
      "bilingual-zh-en-2023-02-20/resolve/main/")
FILES = [
    ("runtime.nupkg", RUNTIME, 6_000_000, "baeff582991d3a0df16b39634563e39f1facd307c5ed9106087ed79b8cea4b3c"),
    ("zh.tar.bz2", ZH, 22_000_000, "b3b309f7ce4a737195fcc6963ea19b0653a7d3401580af5ae0d3e284cbb71f0b"),
    ("voice.onnx", VOICE, 29_000_000, HASHES["voice.onnx"]),
    ("bi/tokens.txt", BI + "tokens.txt", 80_000, HASHES["bi/tokens.txt"]),
    ("bi/decoder.onnx", BI + "decoder-epoch-99-avg-1.onnx", 14_000_000, HASHES["bi/decoder.onnx"]),
    ("bi/joiner.onnx", BI + "joiner-epoch-99-avg-1.int8.onnx", 3_300_000, HASHES["bi/joiner.onnx"]),
    ("bi/encoder.onnx", BI + "encoder-epoch-99-avg-1.int8.onnx", 182_000_000, HASHES["bi/encoder.onnx"]),
]


class HTTPSRedirects(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        if urlsplit(newurl).scheme != "https":
            raise ValueError("HTTPS required for all redirects")
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def checked(name, data, digest):
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError("SHA-256 mismatch for " + name)
    return data


def extract(name, data):
    if name == "runtime.nupkg":
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            for n in ("onnxruntime.dll", "sherpa-onnx-c-api.dll"):
                yield n, z.read("runtimes/win-x64/native/" + n)
    elif name == "zh.tar.bz2":
        with tarfile.open(fileobj=io.BytesIO(data), mode="r:bz2") as z:
            for m in z:
                n = m.name.rsplit("/", 1)[-1]
                if m.isfile() and n in ("model.int8.onnx", "tokens.txt"):
                    yield n, z.extractfile(m).read()
    else:
        yield name, data


PROFILES = {
    "zhmeet": [
        "sherpa-onnx-streaming-zipformer-zh-int8-2025-06-30.tar.bz2",
        132634597,
        "5a2832047ea1f97dd0dc595b816c230c4bafad65cfc0341fa57517cadc50afd0"
    ],
    "zhpro": [
        "sherpa-onnx-zipformer-ctc-zh-int8-2025-07-03.tar.bz2",
        301377906,
        "f3ad1814fea34c407eab0cc3df6f6b625419ac9a60d8aebd8efe772a8e85ef67"
    ],
    "sense": [
        "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17.tar.bz2",
        163002883,
        "7d1efa2138a65b0b488df37f8b89e3d91a60676e416f515b952358d83dfd347e"
    ],
    "xasr": [
        "sherpa-onnx-x-asr-480ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05.tar.bz2",
        133895136,
        "fa5f63d618e5a01526e275a358bb7772e403f84808a4769fba52cffd8160bf74"
    ]
}
HASHES.update({
    "zhmeet/decoder.onnx": "06522ad63cec0fdf6809f4e1db9bb4f7d710c34582e3b35db62ac60eccafac7e",
    "zhmeet/encoder.int8.onnx": "5ac51e27981bb4dab01bb9be4958453ba50c3b61c063ddda0eab23fd3671aa4f",
    "zhmeet/joiner.int8.onnx": "b34584dc6f561089e1d747fedebb3765f2caa72c927ef54d7ca55e5ae40a814b",
    "zhmeet/tokens.txt": "6193c7ea1c96d0d9a1e9652789b40d13a8a913b434a5451e93158f5a09fd6652",
    "zhpro/model.int8.onnx": "e291b9c468b651e2697caa09bc684326c3addc6a019e78eb537cfd1a8248ca07",
    "zhpro/tokens.txt": "6fed8c6c248516f38e7faa19404b57413e8ce259f1cbc1fa4aebc86eac32fdfd",
    "sense/model.int8.onnx": "c71f0ce00bec95b07744e116345e33d8cbbe08cef896382cf907bf4b51a2cd51",
    "sense/tokens.txt": "f449eb28dc567533d7fa59be34e2abca8784f771850c78a47fb731a31429a1dc",
    "xasr/decoder.onnx": "a1cbc9eac2d5e3fb6617a218c67ad6daaa7f4e0fd225f08b2c22ab0413c8c257",
    "xasr/encoder.int8.onnx": "908596dcc137a73b95be908ca55e88caa1b3dbbe8027c171615f4b0609c5eb1e",
    "xasr/joiner.int8.onnx": "aedb7fa697b2ab43f20499826fff7c997eea7d67db77be97769aeeeb726e63b3",
    "xasr/tokens.txt": "b818a60878b9aae978cbb8ad594acbd403d76d1af2e31ef4197c84e2dbdba27c"
})


def safe(path):
    # Reject junctions and symlinks before opening caches or installing any file.
    path = Path(os.path.abspath(path))
    if os.name == "nt" and path.drive.startswith("\\\\"):
        raise ValueError("Use a fixed local drive")
    for base in [*reversed(path.parents), path]:
        try:
            st = base.lstat()
        except FileNotFoundError:
            continue
        if base.is_symlink() or getattr(st, "st_file_attributes", 0) & 1024:
            raise ValueError("Linked paths are not supported")
    return path


def matches(path, digest):
    sha = hashlib.sha256()
    with safe(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest() == digest


def main():
    import uuid
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="Local model directory reported by models list")
    parser.add_argument("--bilingual", action="store_true", help="Legacy zh and bi")
    parser.add_argument("--profile", choices=["zh", "bi", *PROFILES], action="append",
                        help="Repeat to install additional ASR profiles")
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--download", action="store_true", help="Fetch the selected public assets")
    source.add_argument("--cache", type=Path, help="Read original archives from a local cache")
    opt = parser.parse_args()
    selected = set(opt.profile or ["zh"])
    if opt.bilingual:
        selected.update(("zh", "bi"))
    dest = safe(opt.output)
    if opt.cache:
        safe(opt.cache)
    opener = build_opener(HTTPSRedirects())
    expected = {"onnxruntime.dll", "sherpa-onnx-c-api.dll", "voice.onnx"}
    if "zh" in selected:
        expected.update(("model.int8.onnx", "tokens.txt"))
    expected.update(n for n in HASHES if "/" in n and n.split("/")[0] in selected)
    missing = set()
    for name in sorted(expected):
        p = safe(dest/name)
        if not p.exists():
            missing.add(name)
        elif not matches(p, HASHES[name]):
            raise ValueError("Conflicting file, not replaced: " + name)

    def fetch(name, url, limit, digest):
        print("Verifying", name, flush=True)
        with (safe(opt.cache/name).open("rb") if opt.cache else opener.open(url, timeout=120)) as stream:
            return checked(name, stream.read(limit + 1), digest)

    def put(name, data):
        if name not in missing:
            return
        checked(name, data, HASHES[name])
        p = safe(dest/name)
        p.parent.mkdir(parents=True, exist_ok=True)
        tmp = p.with_name(p.name + "." + uuid.uuid4().hex + ".part")
        with tmp.open("xb") as w:
            w.write(data)
        if os.name == "nt":
            tmp.rename(p)  # Windows refuses to overwrite an existing file.
        else:
            os.link(tmp, p)
            tmp.unlink()
        missing.remove(name)

    for item in FILES:
        key = item[0]
        provides = {"runtime.nupkg": {"onnxruntime.dll", "sherpa-onnx-c-api.dll"},
                    "zh.tar.bz2": {"model.int8.onnx", "tokens.txt"}}.get(key, {key})
        if missing & provides:
            for name, data in extract(key, fetch(*item)):
                put(name, data)
    for profile in sorted(selected & PROFILES.keys()):
        if not any(n.startswith(profile + "/") for n in missing):
            continue
        archive, size, digest = PROFILES[profile]
        data = fetch(archive, RELEASE + "asr-models/" + archive, size, digest)
        with tarfile.open(fileobj=io.BytesIO(data), mode="r|bz2") as z:
            for entry in z:
                name = profile + "/" + entry.name.rsplit("/", 1)[-1]
                if entry.isfile() and name in missing and entry.size <= 420_000_000:
                    put(name, z.extractfile(entry).read())
        del data
    if missing:
        raise ValueError("Missing files: " + ", ".join(sorted(missing)))
    print("Verified", len(expected), "files in", dest)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, tarfile.TarError, zipfile.BadZipFile) as exc:
        sys.exit(str(exc))
