import * as L from './lib.mjs';
const h=await L.host(4531);const b=await L.browser();
const p=await L.page(b,{vp:[360,640],mem:8});await p.goto(`http://localhost:4531/?debug=1#code=${L.CODE}`);await L.notice(p);await p.getByTestId('desktop-detail-row').waitFor();await L.offline(p);await L.fast(p);await L.km(p,6);await L.lvl(p,'finest');await p.getByTestId('build').click();await p.getByTestId('sim').waitFor({timeout:180000});
await p.evaluate(()=>{const f=window.__firesim,s=f.session;window.__t=[];const t0=performance.now();s.controller.on('snapshot',x=>window.__t.push([x.time,Math.round((performance.now()-t0)/100)/10]));window.__lt=0;new PerformanceObserver(l=>{for(const e of l.getEntries())window.__lt+=e.duration}).observe({entryTypes:['longtask']});s.ignite({id:'v1',kind:'point',points:[[-2170,900]],radius:60,origin:'observed'});s.setSpeed(Infinity);s.play()});
await L.wait(45000);console.log('drawing',JSON.stringify(await p.evaluate(()=>window.__t)),'longtask ms',await p.evaluate(()=>Math.round(window.__lt)));
await p.evaluate(()=>{window.__firesim.view.renderer.setAnimationLoop(null);window.__t.length=0;window.__lt=0});await L.wait(40000);console.log('no 3-D drawing',JSON.stringify(await p.evaluate(()=>window.__t)),'longtask ms',await p.evaluate(()=>Math.round(window.__lt)));
console.log(JSON.stringify(await L.info(p)).slice(300));
await b.close();await h.kill();
