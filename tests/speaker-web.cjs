// Run with an isolated data folder and a clear single-speaker PCM sample.
const {chromium}=require(process.env.PW_MODULE||'playwright');
const fs=require('fs'), path=require('path'),cp=require('child_process'),assert=require('assert').strict;
const [exe,root,wav]=process.argv.slice(2);
fs.mkdirSync(root);
const env={...process.env,MEETING_HOME:root};
function cli(...args){
 const r=cp.spawnSync(exe,args,{env,encoding:'utf8',timeout:90000,windowsHide:true});
 if(r.status!==0)throw Error(args[0]+' failed '+r.status);
 return JSON.parse(r.stdout);
}
async function check(){
 const old=cli('import',wav,'项目复盘').id;
 const file=path.join(root,'meetings',old,'逐字稿.txt'),before=fs.readFileSync(file);
 cli('import',wav,'本周会议');
 const b=await chromium.launch({executablePath:process.env.PW_CHROME,headless:true});
 let u;
 try {
  u=new URL(cli('web-open').url);
  const p=await b.newPage({viewport:{width:1260,height:840}});
  p.setDefaultTimeout(12000);
  const errors=[];
  p.on('pageerror',e=>errors.push(e.message));
  await p.goto(u.href);
  await p.click('#speaker-open:enabled');
  await p.waitForSelector('#spoken option',{state:'attached'});
  await p.setInputFiles('#names-file',{name:'roster.csv',mimeType:'text/csv',
   buffer:Buffer.from('姓名,角色\n赵晨,主持人\n赵晨,技术\n孙杰,记录')});
  await p.getByRole('button',{name:'赵晨 · 主持人',exact:true}).click();
  assert.equal(await p.inputValue('#who-role'),'主持人');
  await p.selectOption('#spoken','1');
  for(const width of [390,1260]){
   await p.setViewportSize({width,height:840});
   assert(await p.evaluate(()=>document.body.scrollWidth<=innerWidth));
   await p.locator('#speakers').screenshot({path:path.join(root,width+'.jpg')});
  }
  await p.click('#save-voice');
  const status=t=>p.waitForFunction(v=>document.getElementById('who-status').textContent.includes(v),t);
  await status('赵晨');
  await p.getByRole('button',{name:/项目复盘/}).first().click();
  await p.click('#speaker-open:enabled');
  await p.click('#rematch');
  await p.locator('#review-list button').first().click();
  assert.deepEqual(fs.readFileSync(file),before);
  await p.click('#apply-names');
  await status('已更新');
  assert(fs.readFileSync(file,'utf8').includes('赵晨 · 主持人'));
  await p.click('#undo-names');
  await status('已撤销');
  assert.deepEqual(fs.readFileSync(file),before);
  await p.fill('#who-name','孙');
  await p.getByRole('button',{name:'孙杰 · 记录'}).click();
  await p.click('#save-label');
  await status('孙杰');
  assert(fs.readFileSync(file,'utf8').includes('孙杰 · 记录'));
  assert.equal(fs.readdirSync(path.join(root,'people')).filter(f=>f.endsWith('.json')).length,3);
  assert.equal(await p.locator('input[type=checkbox]').count(),0);
  assert.deepEqual(errors,[]);
  console.log('网页名单、同名选择、登记、历史预览、应用、撤销、仅标注、双宽度布局通过');
 } finally{
  if(u)await fetch(u.origin+'/api/exit',{method:'POST',headers:{'Content-Type':'application/json',Origin:u.origin,'X-Meeting-Token':u.hash.slice(1)},body:'{}'}).catch(()=>{});
  await b.close();
 }
}
check().catch(e=>{console.error(e.message.replace(/#[\w-]{16,}/g,'#hidden'));process.exitCode=1;});
