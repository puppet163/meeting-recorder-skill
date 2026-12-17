import pathlib, json,sys,os,subprocess,hashlib,time
from pathlib import Path
exe=Path(sys.argv[1]).resolve()
root=Path(sys.argv[2]).resolve()
root.mkdir()
os.environ['MEETING_HOME']=str(root)
def run(*args,code=0):
 p=subprocess.run([exe,*args],capture_output=True,encoding='utf8',timeout=65,creationflags=0x08000000)
 if p.returncode!=code:raise ValueError((args,p.returncode,p.stdout[:200]))
 return [json.loads(x) for x in p.stdout.splitlines()]
for i in range(1000):
 id='20261216-123456-000-%06x'%i
 d=root/'meetings'/id
 d.mkdir(parents=True)
 (d/'title.txt').write_text('合成会议 '+str(i),encoding='utf8')
 (d/'state.txt').write_text('已完成' if i!=111 else '未完成',encoding='utf8')
 if i!=222:(d/'逐字稿.txt').write_text('00:00:01  样本  任务需要核对，项目编号%d。\n'%i+'发言记录。'*1050 if i!=333 else '',encoding='utf8')
t=time.time();r=run('batch','all')
for state,num in [('done',997),('skipped',2),('empty',1)]:
 assert sum(x.get('state')==state for x in r)==num
print('1000:',len(r),'records, 997 done,2 skipped,1 empty, elapsed',round(time.time()-t,2),flush=True)
assert len(run('batch','20261201:20261215'))==0
f=root/'models'/'voice.onnx'
f.parent.mkdir(exist_ok=True);f.write_bytes(b'tampered')
assert '校验失败' in run('doctor',code=2)[0]['error']
run('notes',id)
(d/'逐字稿.txt').write_text('校订过的原文',encoding='utf-8')
assert '修改' in run('export',id,'pdf',code=2)[0]['error']
print('PASS date filter, bad model rejected, stale report blocked')
