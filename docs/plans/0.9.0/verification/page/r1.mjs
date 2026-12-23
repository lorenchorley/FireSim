import * as L from './lib.mjs';import {writeFileSync} from 'node:fs';
const h=await L.host(4510);const b=await L.browser();
try{
 const p=await L.page(b,{dev:null,mem:8});
 await p.goto(`http://localhost:4510/?debug=1#code=${L.CODE}`);await L.notice(p);
 await L.offline(p);await L.km(p,3);await L.lvl(p,'finest');
 console.log('SETUP hint:',await L.txt(p,'detail-hint'),await L.txt(p,'desktop-detail-row'));
 await p.getByTestId('build').click();await p.getByTestId('sim').waitFor({timeout:120000});
 await p.evaluate(()=>{const s=window.__firesim.session;s.ignite({id:'v1',kind:'point',points:[[-800,300]],radius:60,origin:'observed'});s.setSpeed(300);s.play()});
 await L.until(async()=>(await L.info(p)).head>900,240000);
 console.log(JSON.stringify(await L.info(p)));
 console.log('banner',await L.txt(p,'engine-banner'),await L.txt(p,'detail-banner'));
 await p.screenshot({path:L.V+'/shots/r1-run.png'});
 // stats text
 await p.getByTestId('menu').click();await p.getByTestId('menu-debug-stats').click();await p.getByTestId('debug-stats').waitFor();
 const heads=await p.locator('[data-testid^=debug-group-]').evaluateAll(e=>e.map(x=>x.dataset.testid).filter(x=>!x.endsWith('-body')));
 for(const t of heads){const g=p.getByTestId(t);if((await g.getAttribute('aria-expanded'))==='false')await g.click().catch(()=>{})}
 writeFileSync(L.V+'/stats.txt',await p.getByTestId('debug-stats').innerText());
 await p.getByTestId('debug-stats-close').click();
 await p.getByTestId('menu').click();await p.getByTestId('menu-model').click();await p.getByTestId('model-card').waitFor();
 for(const t of await p.locator('[data-testid^=model-section-]').evaluateAll(e=>e.map(x=>x.dataset.testid).filter(x=>!x.endsWith('-body')))){const g=p.getByTestId(t);if((await g.getAttribute('aria-expanded'))==='false')await g.click().catch(()=>{})}
 writeFileSync(L.V+'/card.txt',await p.getByTestId('model-card').innerText());
 await p.getByTestId('model-card-close').click();
 await p.getByTestId('menu').click();const m=await p.locator('[data-testid^=menu-]').evaluateAll(e=>e.map(x=>x.dataset.testid));console.log(m);
 if(m.includes('menu-datasets')){await p.getByTestId('menu-datasets').click();await L.wait(1500);writeFileSync(L.V+'/datasets.txt',await p.locator('body').innerText());}
}finally{await b.close();await h.kill()}
