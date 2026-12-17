# coding:utf8
import os,sys,tempfile,subprocess,json,time,wave,pathlib,hashlib,threading,html,zipfile
from xml.etree import ElementTree as ET
from http.server import BaseHTTPRequestHandler,HTTPServer
from pathlib import Path
cli=Path(sys.argv[1]).resolve()
qa=Path(sys.argv[2]).resolve()
qa.mkdir(exist_ok=False,parents=True)
os.environ['MEETING_HOME']=str(qa)
def run(*args,data="",expect=0):
 p=subprocess.run([cli,*map(str,args)],input=data,encoding="utf-8",capture_output=True,timeout=65,creationflags=0x08000000)
 if p.returncode!=expect:raise Exception((args,p.stdout[:300],p.stderr[:300],p.returncode))
 return [json.loads(s) for s in p.stdout.splitlines() if s.strip()]
def read(p):return Path(p).read_text(encoding='utf-8-sig')
def write(p,s):Path(p).write_text(s,encoding='utf-8')
def log(*x):print(*x,flush=True)
log(run('doctor'))
demo=Path(sys.argv[3]).resolve()
def build(name,fn):
 ident=run('import',fn,name)[0]['id']
 return ident,qa/'meetings'/ident
id1,d1=build('第一场 · 样音测试',demo)
log('raw',read(d1/'逐字稿.txt'))
assert len(read(d1/'逐字稿.txt'))>20
run('enroll',id1,1,'样本甲','主持','--consent')
id2,d2=build('第二场 · 更换录音片段',demo.with_name('1.wav'))
log('second',read(d2/'逐字稿.txt'))
id3,d3=build('第三场 · 合成语音',demo.with_name('synth.wav'))
log('third',read(d3/'逐字稿.txt')[:350])
assert "样本甲" not in read(d3/'逐字稿.txt')
assert run("read","../../bad",expect=2)
assert run("enroll",id1,1,"A","B",expect=2)
log("checks: invalid ID and missing consent rejected")
sample='''00:00:03  王莉 · 主持  今天确定采用第二版首页，下周先在内部试用。
00:00:16  陈亮 · 设计  陈亮负责在周五前提交两套配色方案。
00:00:31  王莉 · 主持  是否对所有客户开放，下次再议。
00:01:03  林敏 · 研发  建议增加夜间模式，今天还没决定。
00:01:26  陈亮 · 设计  请整理首页的反馈。'''
id4,d4=build('产品评审  ·  首页改版（示例）',demo)
write(d4/'逐字稿.txt',sample)
bad=[dict(line=1,kind="决定",quote="今天确定采用第二版首页"),dict(line=2,kind="任务",owner="陈亮",due="周五前",quote="陈亮负责在周五前提交两套配色方案。"),dict(line=3,kind="决定",quote="下次再议"),dict(line=4,kind="决定",quote="今天还没决定"),dict(line=5,kind="任务",quote="整理首页的反馈",owner="李四",due="2028年"),dict(line=9,kind="任务",quote="虚构")]
broken=run("save-notes",id4,data="坏的 JSON")[0]['path']
assert "异常批次 1" in read(broken)
v=read(run("save-notes",id4,data=json.dumps(bad,ensure_ascii=False))[0]["path"])
log(v)
assert '李四' not in v and "2028" not in v and "虚构" not in v and '决定  1' in v and '任务  2' in v and '问题  2' in v
for fmt in ('html','pdf','docx'):
 dest=Path(run("export",id4,fmt)[0]['path'])
 log(fmt,dest.name,dest.stat().st_size)
 if fmt=="html":
  page=read(dest)
  assert "class='stats'" in page and all(f"<b>{n}</b>{label}" in page for n,label in zip([1,2,2,5],["决定","任务","问题","原文段数"]))
  assert "周五前" in page and "李四" not in page and "〔00:00:16〕" in page
 if fmt=="docx":
  with zipfile.ZipFile(dest) as z:
   assert z.testzip()==None
   t=''.join(ET.fromstring(z.read('word/document.xml')).itertext())
   assert '陈亮' in t and '周五前' in t and "李四" not in t
 if fmt=="pdf":
  import pymupdf as fitz
  f=fitz.open(dest)
  assert '陈亮' in ''.join(x.get_text() for x in f)
  f[0].get_pixmap().save(qa/'summary.png')
log('read all',len(run('batch','all')))
class Handler(BaseHTTPRequestHandler):
 def log_message(self,*args):pass
 calls=0
 def do_POST(self):
  Handler.calls+=1;data=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
  assert self.path=='/v1/chat/completions'
  if data["model"]=="redirect":
   self.send_response(302);self.send_header('Location','http://127.0.0.1:1/blocked');self.end_headers();return
  content="测试服务的历史分析响应" if "跨会议" in data['messages'][0]['content'] else json.dumps(bad,ensure_ascii=False)
  result=json.dumps(dict(choices=[dict(message=dict(content=content))]),ensure_ascii=False).encode()
  self.send_response(200);self.send_header('Content-Length',str(len(result)));self.end_headers();self.wfile.write(result)
srv=HTTPServer(('127.0.0.1',0),Handler)
threading.Thread(target=srv.serve_forever,daemon=True).start()
def config(model):write(qa/'settings.json',json.dumps(dict(port=srv.server_port,model=model)))
config('redirect')
assert "异常批次 1" in read(run('notes',id4,'local')[0]['path'])
config('stub')
assert '负责人  陈亮' in read(run('notes',id4,'local')[0]['path'])
report=run('analyze','all','核对规律')[0]['path'];old=Handler.calls
assert "成功 4 场" in read(report)
run('analyze','all','核对规律')
assert Handler.calls==old
srv.shutdown();srv.server_close();config('offline')
assert "异常批次 1" in read(run('notes',id1,'local')[0]['path'])
write(qa/'settings.json','{}')
log("PASS malformed AI, injected facts, offline fallback, redirect rejected, agent, DOCX/PDF, cache",old)
