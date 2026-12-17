# coding:utf-8
"""A local WAV is replayed at normal speed, never sent to the Agent."""
from pathlib import Path
from urllib.request import Request, build_opener, ProxyHandler
import sys, subprocess, os, json, time, wave
cli,home,source=[Path(p).resolve() for p in sys.argv[1:4]]
home.mkdir()
os.environ['MEETING_HOME']=str(home)
def run(*args):
 r=subprocess.run([cli,*args],capture_output=True,timeout=30,creationflags=0x08000000)
 assert not r.returncode, args[0]
 return json.loads(r.stdout)
def connect():
 return run('web-open')['url'].split('/#')
def api(op,**data):
 req=Request(origin+'/api/'+op,data=json.dumps(data).encode(),headers={'Content-Type':'application/json','Origin':origin,'X-Meeting-Token':token})
 with build_opener(ProxyHandler({})).open(req,timeout=15) as r:return json.load(r)
origin,token=connect()
i=run('rehearse','本机回放验证',source)['id']
def detail():return api('detail',id=i,feed='text')
try:
 a=detail()
 api('exit')
 time.sleep(6.2)
 origin,token=connect()
 b=detail()
 assert b['seconds']>a['seconds'] and b['state']=='录音中'
 api('pause',id=i);time.sleep(.9)
 c=detail();assert c['state']=='已暂停'
 time.sleep(2.2);assert c['seconds']==detail()['seconds']
 api('resume',id=i);time.sleep(5)
 d=detail()
 assert d['seconds']>c['seconds'] and len(d['lines']['text'])>0
 api('stop',id=i)
 for _ in range(25):
  time.sleep(.45)
  if detail()['state']=='已完成':break
 assert detail()['state']=='已完成'
 with wave.open(str(home/'meetings'/i/'录音.wav')) as w:print('PASS independent web restart, pause, resume, transcript and stop. Saved seconds',w.getnframes()/w.getframerate())
finally:
 try:api('exit')
 except Exception:pass
 if run('status',i)['state'] in ('录音中','已暂停'):run('stop',i)
