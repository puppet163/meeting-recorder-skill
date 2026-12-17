"""Compare meeting.exe builds using a local FLEURS cmn_hans_cn test subset.
Python 3.10+, numpy, PyAV. Pass data with test.tsv and the selected WAVs, not a meeting archive.
Usage: bench_asr.py DATA NEW_OUTPUT CLI MODEL_ROOT ENGINE [ENGINE ...]
"""
import csv, json, os, re, subprocess, sys, time, wave
from pathlib import Path
import av
import numpy as np

data, out, cli, models = map(lambda x: Path(x).resolve(), sys.argv[1:5])
out.mkdir(parents=True, exist_ok=False)
rows = {r[1]: r[3] for r in csv.reader((data/'test.tsv').read_text('utf-8-sig').splitlines(), delimiter='\t', quoting=csv.QUOTE_NONE)}
def norm(s):
    return ''.join(ch for ch in s.lower() if ch.isalnum())
def distance(a,b):
    d = list(range(len(b)+1))
    for i,x in enumerate(a):
        c = [i+1]
        for j,y in enumerate(b):
            c.append(min(d[j+1]+1,c[j]+1,d[j]+(x!=y)))
        d = c
    return d[-1]
def read_audio(p):
    with av.open(str(p)) as f:
        assert f.streams.audio[0].rate == 16000
        return np.concatenate([fr.to_ndarray().flatten().astype('float64') / (32768 if fr.format.name=='s16' else 1) for fr in f.decode(audio=0)])
names = sorted(p.name for p in data.glob('*.wav') if p.name in rows)
assert names
waves = [read_audio(data/n) for n in names]
refs = [norm(rows[n]) for n in names]
count = sum(map(len,refs))
rng = np.random.default_rng(17)
slices=[]
with wave.open(str(out/'bench.wav'),'wb') as f:
    f.setparams((1,2,16000,0,'NONE',''))
    def emit(x):
        f.writeframes(np.round(np.clip(x,-1,1)*32767).astype('<i2').tobytes())
    for tag,level,noise in [('normal',-23,None),('quiet',-52,None),('noise',-46,-56)]:
        for n,x in zip(names,waves):
            pad=np.zeros(16000)
            y=np.concatenate([pad,x*(10**(level/20)/max(np.mean(x*x)**.5,1e-6)),pad])
            if noise:
                y += rng.standard_normal(len(y))*10**(noise/20)
            slices.append((f.getnframes()/16,tag,n))
            emit(y)
    slices.append((f.getnframes()/16,'blank','blank'))
    emit(np.zeros(160000))
    emit(rng.standard_normal(160000)*.003)
    seconds=f.getnframes()/16000
print(len(names),count,round(seconds),flush=True)
def read(p):return p.read_text('utf-8-sig')
for engine in sys.argv[5:]:
    home=out/engine
    home.mkdir()
    env=dict(os.environ,MEETING_HOME=str(home),MEETING_MODELS=str(models))
    (home/'settings.json').write_text(json.dumps(dict(engine=engine,source='文件')),encoding='utf8')
    start=time.perf_counter()
    r=subprocess.run([str(cli),'import',str(out/'bench.wav'),'Benchmark'],env=env,capture_output=True,timeout=1200)
    elapsed=time.perf_counter()-start
    if r.returncode:
        print(engine,'error',r.returncode,r.stdout.decode('utf8','replace')[:120],flush=True)
        continue
    session=home/'meetings'/json.loads(r.stdout.decode('utf8'))['id']
    assert read(session/'state.txt')=='已完成'
    hyps={k:{} for k in ('normal','quiet','noise','blank')}
    for ln in read(session/'segments.jsonl').splitlines():
        seg=json.loads(ln)
        _,tag,n=next(x for x in reversed(slices) if x[0] <= max(0,(seg['ms']+seg['end'])/2))
        hyps[tag][n]=hyps[tag].get(n,'')+norm(seg['text'])
    stats={'rtf':round(elapsed/seconds,4),'blank':len(hyps['blank'].get('blank',''))}
    for tag in ('normal','quiet','noise'):
        errors=sum(distance(ref,hyps[tag].get(n,'')) for n,ref in zip(names,refs))
        stats[tag]=[round(100*errors/count,2),sum(not hyps[tag].get(n) for n in names)]
    print(engine,stats,flush=True)
    (home/'score.json').write_text(json.dumps(stats),encoding='utf8')
