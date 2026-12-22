import * as L from './lib.mjs';
const h=await L.host(4520);const b=await L.browser();
const seen=(p)=>p.evaluate(()=>{const d=document.querySelector('[data-testid=detail-banner]'),e=document.querySelector('[data-testid=engine-banner]');if(!d)return 'none';const st=document.createElement('style');st.textContent='.mock-banner{pointer-events:auto!important}';document.head.append(st);const r=d.getBoundingClientRect();let n=0,ok=0,over={};for(let x=r.left+4;x<r.right-3;x+=8)for(let y=r.top+3;y<r.bottom-2;y+=6){n++;const t=document.elementFromPoint(x,y);if(t===d)ok++;else{const k=t?.dataset?.testid||t?.className||'?';over[k]=(over[k]||0)+1}}st.remove();const R=e?.getBoundingClientRect();return {readable:n?Math.round(100*ok/n)+'%':'hidden (display none)',over,detail:[r.x,r.y,r.width,r.height].map(Math.round),engine:R&&[R.x,R.y,R.width,R.height].map(Math.round),order:e?(d.compareDocumentPosition(e)&4?'detail BEFORE engine':'engine before detail'):'-'}});
let live=h;
for(const vp of [[360,640],[412,915],[844,390]]){
 const p=await L.page(b,{vp,mem:8});await p.goto(`http://localhost:4520/?debug=1#code=${L.CODE}`);await L.notice(p);await p.getByTestId('desktop-detail-row').waitFor();await L.offline(p);await L.fast(p);await L.km(p,3);await L.lvl(p,'finest');
 await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();await p.getByTestId('engine-banner').waitFor();await L.wait(1500);
 await p.evaluate(()=>{const s=window.__firesim.session;s.ignite({id:'v1',kind:'point',points:[[-800,300]],radius:60,origin:'observed'});s.setSpeed(300);s.play()});await L.until(async()=>(await L.info(p)).head>600,240000);await p.evaluate(()=>window.__firesim.session.pause());await L.wait(1000);
 console.log(vp,'run',JSON.stringify(await seen(p)));await p.screenshot({path:`${L.V}/shots/r4-${vp}-run.png`});
 await p.getByTestId('tab-stats').click();await L.wait(1200);console.log(vp,'stats tab',JSON.stringify(await seen(p)),'text has label',/validated/i.test(await p.getByTestId('sheet').innerText()));await p.screenshot({path:`${L.V}/shots/r4-${vp}-stats.png`});
 await p.getByTestId('sheet-close').click().catch(()=>{});await L.wait(500);
 if(vp[0]===844){await h.kill();await p.getByTestId('continue-here').waitFor();await p.getByTestId('continue-here').click();await p.waitForFunction(()=>/again/.test(document.querySelector('[data-testid=engine-banner]').textContent));await L.wait(800);console.log(vp,'after continue',JSON.stringify(await seen(p)));await p.screenshot({path:`${L.V}/shots/r4-${vp}-cont.png`});}
 await p.context().close();await L.wait(1500);
}
await b.close();await h.kill();
