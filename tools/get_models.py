"""Optional model installer for Windows x64 (Python 3.10+, standard library).
Only invoked explicitly. Reads public, uncredentialed URLs. Never opens a meeting.
"""
import argparse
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="New local directory")
    parser.add_argument("--bilingual", action="store_true", help="Also install Chinese/English ASR")
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--download", action="store_true", help="Fetch the selected public assets")
    source.add_argument("--cache", type=Path, help="Read the original downloads from a local cache")
    opt = parser.parse_args()
    if opt.output.exists():
        parser.error("Choose a new directory. Existing data will not be replaced.")
    opener = build_opener(HTTPSRedirects())
    files = {}
    for name, url, limit, digest in FILES:
        if name.startswith("bi/") and not opt.bilingual:
            continue
        print("Verifying", name, flush=True)
        with ((opt.cache / name).open("rb") if opt.cache else opener.open(url, timeout=120)) as stream:
            data = checked(name, stream.read(limit + 1), digest)
        for target, content in extract(name, data):
            if target in files:
                raise ValueError("Duplicate asset " + target)
            files[target] = checked(target, content, HASHES[target])
    expected = {n for n in HASHES if opt.bilingual or not n.startswith("bi/")}
    if set(files) != expected:
        raise ValueError("Missing files")
    opt.output.mkdir(parents=True)
    for name, content in files.items():
        p = opt.output / name
        p.parent.mkdir(exist_ok=True)
        with p.open("xb") as dest:
            dest.write(content)
    print("Installed", len(files), "verified files in", opt.output)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError) as exc:
        sys.exit(str(exc))
