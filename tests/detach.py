import sys,wave,json,time,subprocess,os
from pathlib import Path
exe=Path(sys.argv[1]).resolve()
home=Path(sys.argv[2]).resolve();home.mkdir()
os.environ["MEETING_HOME"]=str(home)
audio=home/'rehearse.wav'
with wave.open(str(Path(sys.argv[3]).resolve())) as a,wave.open(str(audio),'wb') as w:
 w.setparams(a.getparams());w.writeframes(a.readframes(a.getnframes())*3)
def run(*a):
 p=subprocess.run([exe,*a],encoding='utf8',capture_output=True,timeout=27,creationflags=0x08000000)
 print(p.stdout.strip(),p.returncode,flush=True);assert p.returncode==0
 return json.loads(p.stdout)
launch=run("rehearse","独立录音演练",str(audio))
i=launch["id"]
def status():return run("status",i)
a=status()
time.sleep(3.1)
b=status()
assert b["seconds"]>a["seconds"]
run("pause",i)
time.sleep(.6)
c=status()
assert c['state']=='已暂停'
time.sleep(2.4)
assert status()['seconds']==c['seconds']
run('resume',i);time.sleep(3.2)
assert status()['seconds']>c['seconds']
run("stop",i)
for k in range(12):
 time.sleep(.5)
 if status()['state']=='已完成':break
with wave.open(str(home/'meetings'/i/'录音.wav')) as f:print(f.getnframes()/f.getframerate())
assert status()['state']=='已完成'
print('PASS independent worker and pause resume stop after caller exit')