import { chromium, devices } from '@playwright/test';
import { spawn } from 'node:child_process';
import { readFileSync } from 'node:fs';
export const V='/tmp/claude-0/s/106314196903/scratchpad/verify-page';
export const CODE='ABCD2345';
export const wait=(ms)=>new Promise(r=>setTimeout(r,ms));
export async function browser(){return chromium.launch({executablePath:'/opt/pw-browsers/chromium',args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader','--enable-precise-memory-info'],proxy:{server:'http://127.0.0.1:9',bypass:'127.0.0.1,localhost'}})}
export async function host(port,extra=[]){
  const c=spawn(process.execPath,['desktop/run.mjs','--port',String(port),'--code',CODE,'--name','Verify PC',...extra],{cwd:V+'/new',stdio:['ignore','pipe','pipe']});
  let t='';c.stdout.on('data',d=>t+=d);c.stderr.on('data',d=>t+=d);
  let gone=false;const ex=new Promise(r=>c.once('exit',()=>{gone=true;r()}));
  for(let i=0;i<300&&!/Pairing code: /.test(t)&&!gone;i++)await wait(200);
  if(gone)throw new Error(t);
  return {pid:c.pid,log:()=>t,kill:async()=>{if(!gone){c.kill('SIGKILL');await ex}}};
}
export async function preview(port){const c=spawn(process.execPath,['node_modules/vite/bin/vite.js','preview','--port',String(port),'--strictPort'],{cwd:V+'/new',stdio:'ignore'});await wait(2500);return {kill:()=>c.kill('SIGKILL')}}
export async function page(b,{mem,dev='Pixel 7',vp,stub,ctx={}}={}){
  const c=await b.newContext({...(dev?devices[dev]:{viewport:{width:1280,height:800},userAgent:'Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36'}),deviceScaleFactor:1,...(vp?{viewport:{width:vp[0],height:vp[1]}}:{}),...ctx});
  const p=await c.newPage();p.setDefaultTimeout(60000);
  p.on('console',m=>{if(m.type()==='error')console.log('  [console]',m.text().slice(0,200))});p.on('pageerror',e=>console.log('  [pageerror]',String(e).slice(0,300)));
  if(mem!==undefined)await p.addInitScript(g=>Object.defineProperty(Navigator.prototype,'deviceMemory',{get:()=>g===null?undefined:g,configurable:true}),mem);
  if(stub)await p.addInitScript({content:`window.__desktopStubOptions=${JSON.stringify(stub)};\n`+readFileSync(V+'/new/e2e/desktop-stub.init.js','utf8')});
  return p;
}
export async function notice(p){await p.getByTestId('accept-notice').click();await p.getByTestId('setup').waitFor()}
export const lvl=(p,v)=>p.getByTestId('desktop-detail').locator(`label.chip[data-value=${v}]`).click();
export const km=async(p,k)=>{await p.getByTestId('extent').locator('label.chip').filter({has:p.locator('input[value="'+k+'"]')}).click();await p.waitForFunction(k=>document.querySelector('[data-testid=extent] input:checked').value==k,k)};
export async function offline(p,site='katoomba'){await p.getByTestId('site-'+site).click();await p.getByTestId('weather-source').getByRole('radio',{name:'Preset'}).check();await p.getByTestId('preset-hot-nw-sw-change').click();const s=p.getByTestId('online').getByRole('switch');if(await s.isChecked())await p.getByTestId('online').click()}
export const fast=(p)=>p.getByTestId('detail').getByRole('radio',{name:/^Fast/}).check({force:true});
export const info=(p)=>p.evaluate(()=>{const f=window.__firesim;const s=f.session.state.get();return {opt:f.scenario.options,cell:f.scenario.terrain.grid.cellSize,nx:f.scenario.terrain.grid.nx,head:s.headTime,view:s.viewTime,playing:s.playing,err:s.error,ign:s.ignitions.length,edits:s.edits.length,max:f.session.snapshots.maxBytes,tot:f.session.snapshots.totalBytes,keys:f.session.snapshots.keyframeCount,tier:s.snapshot?.engine?.tier,ecell:s.snapshot?.engine?.fire?.cellM,emb:s.snapshot?.engine?.embers?.max}});
export const until=async(f,ms=120000,every=300)=>{const t=Date.now();for(;;){const v=await f();if(v)return v;if(Date.now()-t>ms)throw new Error('timeout '+f);await wait(every)}};
export const txt=(p,id)=>p.getByTestId(id).allInnerTexts();
