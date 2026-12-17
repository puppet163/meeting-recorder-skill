// Run with node against a compiled test build. All meetings are generated here.
const {chromium}=require(process.env.PW_MODULE||'playwright');
const fs=require('fs'), path=require('path'),cp=require('child_process'),assert=require('assert').strict;
const [exe,root,mode='manual',agentPath]=process.argv.slice(2);
fs.mkdirSync(root);
const env={...process.env,MEETING_HOME:root};
const id='20261217-100001-123-aba001',id2='20261216-100002-123-aba002';
for(const i of [id,id2]){
 const d=path.join(root,'meetings',i);
 fs.mkdirSync(d,{recursive:true});
 for(const [f,v] of Object.entries({'state.txt':'已完成','segments.jsonl':'','title.txt':i===id?'产品评审 · 首页改版（示例）':'周会 · 工作进展',
 '逐字稿.txt':'00:00:03  王莉  今天确定采用第二版首页，下周先在内部试用。\r\n00:00:16  陈亮  陈亮负责在周五前提交两套配色方案。\r\n00:00:31  王莉  是否对所有客户开放，下次再议。\r\n'}))
 fs.writeFileSync(path.join(d,f),v);
}
function cli(args,data,ok=true){
 const r=cp.spawnSync(exe,args,{env,encoding:'utf8',input:data?JSON.stringify(data):'',timeout:30000,windowsHide:true});
 if(ok&&r.status!==0)throw Error('command failed '+args[0]+' '+args[1]+' '+r.status+' '+r.stdout.slice(0,130));
 if(!ok){assert(r.status!==0);return}
 return JSON.parse(r.stdout);
}
const delay=ms=>new Promise(r=>setTimeout(r,ms));
async function test(){
 if(mode==='codex')cli(['agent','codex',agentPath]);
 const b=await chromium.launch({executablePath:process.env.PW_CHROME,headless:true});
 let address;
 async function launch(){
   const {url}=cli(['web-open']);let u=new URL(url);assert(u.hostname==='127.0.0.1');
   address={origin:u.origin,token:u.hash.slice(1)};return url;
 }
 async function call(op,data={},status=200,extra={}){
   let r=await fetch(address.origin+'/api/'+op,{method:'POST',headers:{Origin:address.origin,'Content-Type':'application/json','X-Meeting-Token':address.token,...extra},body:JSON.stringify(data)});
   if(r.status!==status)throw Error(op+' '+r.status+' expected '+status+' '+(await r.text()).slice(0,90));
   return r.json()
 }
 try{
  let url=await launch();
  await call('list',{},403,{'X-Meeting-Token':'bad'});
  await call('list',{},403,{Origin:'http://example.invalid'});
  await call('enqueue',{id},403);
  await call('start',{},403);
  let p=await b.newPage({viewport:{width:1280,height:850}});p.setDefaultTimeout(7000);
  let errors=[];p.on('pageerror',e=>errors.push(e.name));await p.goto(url);await p.locator('#minutes:enabled').waitFor();
  assert(!p.url().includes('#'));await p.reload();await p.locator('#minutes:enabled').waitFor();
  await p.waitForFunction(()=>document.querySelector('#content').textContent.includes('陈亮'));
  for (const w of [1280,360,390,430]){
   await p.setViewportSize({width:w,height:850});await delay(200);
   const dw=await p.evaluate(()=>document.documentElement.scrollWidth);
   if(w===1280||w===390)await p.screenshot({path:path.join(root,'web-'+w+'.jpg'),quality:88,fullPage:true});
   assert(dw<=w,'overflow '+w+' '+dw);
  }
  console.log('PASS auth, consent, reload, responsive');
  await p.setViewportSize({width:1280,height:850});
  await p.click('#minutes');await p.selectOption('#minutes-mode','agent');await p.click('#dialog-ok');
  await p.waitForSelector('#dialog input[type=checkbox]');
  assert(await p.isDisabled('#dialog-ok'));await p.check('#dialog input[type=checkbox]');await p.click('#dialog-ok');
  await p.waitForSelector('#agent-jobs article');let [j]=await call('jobs');assert.equal(j.id,id);
  if(mode==='manual'){
    await call('exit');await delay(500);url=await launch();await p.goto(url);
    assert.equal((await call('jobs'))[0].job,j.job);
    assert.equal(cli(['agent','pending'])[0].job,j.job);
    let ticket=cli(['agent','claim',j.job]), key={lease:ticket.lease};
    cli(['agent','claim',j.job],null,false);cli(['agent','evidence',j.job,id2],key,false);
    let e=cli(['agent','evidence',j.job,id],key);assert.equal(e.lines.length,3);
    cli(['agent','renew',j.job],key);
    await call('cancel',{id:j.job});cli(['agent','complete',j.job],{...key,marks:[]},false);
    await call('retry',{id:j.job,consent:true});
    let next=cli(['agent','claim',j.job]);assert.notEqual(next.lease,key.lease);
    cli(['agent','complete',j.job],{...key,marks:[]},false);
    cli(['agent','complete',j.job],{lease:next.lease,marks:[{line:2,kind:'任务',quote:'陈亮负责在周五前提交两套配色方案。',owner:'陈亮',due:'周五前'}]});
    console.log('PASS persistence, scope, lease, stale rejection, cancellation, retry, return');
  }
  let r;
  for(let n=0;n<200;n++){
    r=(await call('jobs'))[0];
    if(['已完成','失败'].includes(r.state))break;await delay(1000);
  }
  console.log(mode,'state',r.state,r.message);assert.equal(r.state,'已完成');assert(r.result.includes('负责人  陈亮')&&r.result.includes('周五前'));
  assert(r.message.includes('待核对 · Agent 标注'));
  await p.waitForFunction(()=>document.querySelector('#agent-jobs').textContent.includes('已完成'));
  await p.click('button[data-tab=notes]');await p.waitForFunction(()=>document.querySelector('#content').textContent.includes('周五前'));
  for(let format of ['docx','pdf','html']){await p.click('button[data-format='+format+']');await delay(500);assert(fs.readdirSync(path.join(root,'meetings',id)).some(f=>f.endsWith('.'+format)))}
  if(mode==='manual'){
    let a=(await call('enqueue',{scope:'all',question:'讨论了什么？',consent:true}))[0],t=cli(['agent','claim',a.job]);
    assert.equal(t.meetings.length,2);
    cli(['agent','complete',a.job],{lease:t.lease,report:'测试报告 <img src=x onerror=alert(1)>'});
    await p.waitForFunction(()=>document.querySelector('#agent-jobs').textContent.includes('测试报告'));
    assert.equal(await p.locator('#agent-jobs img').count(),0);
    await call('local',{mode:'rules',id});
    await p.waitForFunction(()=>document.querySelector('#content').textContent.startsWith('未处理'));
    const rules=(await call('local-status'))[0];
    assert.equal(rules.state,'已完成');assert.equal(rules.message,'未处理');
    assert.equal((await call('notes',{id})).status,'未处理');
    assert(path.basename((await call('export',{id,format:'html'})).path).startsWith('未处理-'));
    const fallback=(await call('enqueue',{id:id2,consent:true}))[0], fallbackTicket=cli(['agent','claim',fallback.job]);
    const fallbackResult=cli(['agent','complete',fallback.job],{lease:fallbackTicket.lease,marks:[]});
    assert.equal(fallbackResult.message,'未处理');assert(fallbackResult.result.startsWith('未处理'));
    const j2=(await call('enqueue',{id,consent:true}))[0];
    fs.appendFileSync(path.join(root,'meetings',id,'逐字稿.txt'),'00:00:40  发言人 1  新增校订内容。');
    cli(['agent','claim',j2.job],null,false);
    assert.equal((await call('jobs'))[0].state,'失败');
    console.log('PASS history, escaping, local rules, stale input');
  }
  assert.equal(errors.length,0);
  console.log('PASS webpage refreshed, exports, no JS errors');
 }finally{
  try{if(address)await call('exit')}finally{await b.close()}
 }
}
test().catch(e=>{console.error(String(e).replace(/#[A-Za-z0-9_-]{20,}/g,'#...').slice(0,260),e.stack.split('\n').filter(x=>x.includes('webcheck')).slice(-2));process.exitCode=1});
