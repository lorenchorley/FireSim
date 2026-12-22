import * as L from './lib.mjs';
const b=await L.browser();let port=4512;
const start=async(o,k,level,h)=>{const p=await L.page(b,{vp:[360,640],...o});await p.goto(`http://localhost:${h.port}/?debug=1#code=${L.CODE}`);await L.notice(p);await p.getByTestId('desktop-detail-row').waitFor();await L.offline(p);await L.fast(p);await L.km(p,k);if(level)await L.lvl(p,level);await L.wait(6000);return p};
const mk=async(x)=>{const pt=port++;const h=await L.host(pt,x);h.port=pt;return h};
const vis=async(p)=>({e:await p.getByTestId('engine-banner').allInnerTexts(),d:await p.getByTestId('detail-banner').allInnerTexts(),dv:await p.getByTestId('detail-banner').isVisible().catch(()=>0)});
const step=async(n,f)=>{console.log('== '+n);try{await f()}catch(e){console.log('  FAILED',String(e).slice(0,400))}};
await step('1 killed during build',async()=>{const h=await mk();const p=await start({mem:8},3,'finest',h);
 await p.getByTestId('build').click();await p.waitForFunction(()=>!document.querySelector('[data-testid=setup]'),null,{timeout:30000,polling:20});await h.kill();console.log('killed on building screen');
 await L.until(async()=>(await p.getByTestId('build-back').count())||(await p.getByTestId('sim').count()),60000);
 if(await p.getByTestId('build-back').count()){console.log('fail text',(await p.locator('.banner-danger').allInnerTexts()));await p.screenshot({path:L.V+'/shots/r3-1a.png'});await p.getByTestId('build-back').click();await p.getByTestId('setup').waitFor();await L.wait(1200);
 console.log('level',await p.getByTestId('desktop-detail').locator('input:checked').getAttribute('value'));await p.getByTestId('build').click();await p.getByTestId('continue-here-setup').waitFor();console.log(await L.txt(p,'engine-problem'));await p.getByTestId('continue-here-setup').click();await p.getByTestId('sim').waitFor();}
 else {await L.wait(2500);console.log('sim up; chip',await L.txt(p,'error-chip'),'go',await p.getByTestId('continue-here').allInnerTexts())}
 const i=await L.info(p);console.log('run',i.cell,i.opt.desktopDetail,JSON.stringify(await vis(p)));await p.context().close();});
await step('2 killed mid-run (finest 3 km, 8 GB): edits, rewind, continue',async()=>{const h=await mk();const p=await start({mem:8},3,'finest',h);await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();
 await p.evaluate(()=>{const s=window.__firesim.session;s.ignite({id:'v1',kind:'point',points:[[-800,300]],radius:60,origin:'observed'});s.setSpeed(300);s.play()});
 await L.until(async()=>(await L.info(p)).head>900,180000);
 await p.evaluate(()=>{const s=window.__firesim.session;s.pause();s.seek(400,{resume:false});s.setWindDirection('w1',200)});await L.wait(500);console.log('after rewind+edit',JSON.stringify(await vis(p)));
 await p.evaluate(()=>window.__firesim.session.play());await L.until(async()=>(await L.info(p)).head>900,120000);await h.kill();await p.getByTestId('continue-here').waitFor();let i=await L.info(p);console.log('dead',i.err,i.playing,i.head,await p.getByTestId('continue-here').innerText());
 await p.screenshot({path:L.V+'/shots/r3-2a.png'});
 await p.getByTestId('continue-here').click();await L.until(async()=>/again/.test((await vis(p)).e.join()),90000);i=await L.info(p);console.log('here',i.cell,i.opt.desktopDetail,i.ign,i.edits,i.err,JSON.stringify(await vis(p)));
 await p.evaluate(()=>window.__firesim.session.play());await L.until(async()=>(await L.info(p)).head>300,240000);i=await L.info(p);console.log('computed here head',i.head,'engine cell',i.ecell,'emb',i.emb,JSON.stringify(await vis(p)));
 await p.screenshot({path:L.V+'/shots/r3-2b.png'});await p.context().close();});
await step('3 killed while paused, 0.25 GB: refusal, exit',async()=>{const h=await mk();const p=await start({mem:0.25},3,'finest',h);await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();
 await p.evaluate(()=>{const s=window.__firesim.session;s.ignite({id:'v1',kind:'point',points:[[-800,300]],radius:60,origin:'observed'});s.setSpeed(300);s.play()});await L.until(async()=>(await L.info(p)).head>300,180000);await p.evaluate(()=>window.__firesim.session.pause());await L.wait(1500);await h.kill();await p.getByTestId('continue-here').waitFor();console.log(await L.txt(p,'error-chip'));
 await p.locator('.error-chip-btn',{hasText:'Details'}).click().catch(e=>console.log('no details'));await L.wait(800);console.log('details panel:',(await p.locator('body').innerText()).split('\n').filter(x=>/continue on this|desktop|standard detail|cannot/i.test(x)));await p.screenshot({path:L.V+'/shots/r3-3.png'});
 await p.getByTestId('continue-here').click();await p.getByTestId('setup').waitFor();await L.wait(600);console.log('setup',await L.txt(p,'detail-hint'));await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();const i=await L.info(p);console.log('built',i.cell,i.opt.desktopDetail,'ign',i.ign);await p.context().close();});
await step('4 host session memory refusal',async()=>{const h=await mk(['--max-session-mib','256']);const p=await start({mem:8},6,'finest',h);await p.getByTestId('build').click();await L.wait(12000);console.log('sim',await p.getByTestId('sim').count(),'setup',await p.getByTestId('setup').count(),(await p.locator('.banner-danger').allInnerTexts()),await L.txt(p,'error-chip'),'go visible',await p.getByTestId('continue-here').isVisible().catch(()=>false));await p.screenshot({path:L.V+'/shots/r3-4.png'});await p.context().close();await h.kill();});
await b.close();
