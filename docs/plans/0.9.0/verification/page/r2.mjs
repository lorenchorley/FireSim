import * as L from './lib.mjs';
const pv=await L.preview(4511);const b=await L.browser();
const open=async(o)=>{const p=await L.page(b,o);await p.goto(`http://localhost:4511/?mock=1&debug=1#code=${L.CODE}`);await L.notice(p);await p.getByTestId('desktop-detail-row').waitFor();return p};
const body=async(p,re)=>(await p.locator('body').innerText()).split('\n').filter(x=>re.test(x));
try{
 {console.log('== A setup continue when desktop unreachable, finest chosen');
 const p=await open({mem:8,stub:{unreachable:true}});await L.km(p,3);await L.lvl(p,'finest');
 console.log('hint before',await L.txt(p,'detail-hint'));
 await p.getByTestId('build').click();await p.getByTestId('continue-here-setup').waitFor();
 console.log('problem:',await L.txt(p,'engine-problem'));await p.screenshot({path:L.V+'/shots/A1.png'});
 await p.getByTestId('continue-here-setup').click();
 await p.getByTestId('sim').waitFor();const i=await L.info(p);console.log('built',JSON.stringify(i.opt),'cell',i.cell,'banner',await p.getByTestId('detail-banner').count(),'text',await body(p,/standard|finer|detail|10 m|30 m/i));await p.screenshot({path:L.V+'/shots/A2.png'});await p.context().close();}
 {console.log('== C history budget row, desktop-class');
 const p=await open({dev:null,mem:8,stub:{}});await L.km(p,3);await L.lvl(p,'finest');await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();
 await p.getByTestId('menu').click();await p.getByTestId('menu-debug-stats').click();await p.getByTestId('debug-stats').waitFor();
 await p.getByTestId('debug-group-memory').click();console.log((await L.txt(p,'debug-group-memory-body')).join('').split('\n').filter(x=>/budget|6 %|class/i.test(x)));await p.context().close();}
 {console.log('== D level/area changed while connecting');
 const p=await open({mem:0.25,stub:{delayMs:4000}});await L.km(p,3);await L.lvl(p,'finest');await p.getByTestId('build').click();await L.wait(300);await L.km(p,9);await L.wait(300);console.log('errors while busy',await p.locator('.footer-errors').innerText());
 await p.getByTestId('sim').waitFor({timeout:30000}).catch(()=>console.log('no sim'));if(await p.getByTestId('sim').count()){const i=await L.info(p);console.log('built 9km?',i.nx,i.cell,i.max)}await p.context().close();}
 {console.log('== E engine changed to device while connecting');
 const p=await open({mem:8,stub:{delayMs:4000}});await L.km(p,3);await L.lvl(p,'finest');await p.getByTestId('build').click();await L.wait(300);await p.getByTestId('engine').locator('label.chip[data-value=device]').click();
 await p.getByTestId('sim').waitFor({timeout:30000}).catch(()=>console.log('no sim'));if(await p.getByTestId('sim').count()){const i=await L.info(p);console.log('built',i.nx,i.cell,i.opt.desktopDetail,await p.getByTestId('engine-banner').count(),await p.evaluate(()=>window.__remote.calls.map(c=>c[0]).join()))}await p.context().close();}
 {console.log('== F mid-run close then menu/new: setup state');
 const p=await open({mem:8,stub:{}});await L.km(p,3);await L.lvl(p,'finest');await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();
 await p.evaluate(()=>window.__remote.close('The desktop connection closed.',{quiet:false}));await p.getByTestId('continue-here').waitFor();
 await p.getByTestId('menu').click();await p.getByTestId('menu-new').click();await p.getByTestId('setup').waitFor();await L.wait(800);
 console.log('engine',await p.getByTestId('engine').locator('input:checked').getAttribute('value'),'row visible',await p.getByTestId('desktop-detail-row').isVisible(),'hint',await L.txt(p,'detail-hint'));
 await p.getByTestId('engine').locator('label.chip[data-value=desktop]').click();console.log('level again',await p.getByTestId('desktop-detail').locator('input:checked').getAttribute('value'));await p.context().close();}
 {console.log('== G continue on 0.25GB: refusal chip at sizes; and finer 20 m on normal phone, label after continue');
 for(const vp of [[360,640],[412,915],[844,390]]){
 const p=await open({mem:0.25,vp,stub:{}});await L.km(p,3);await L.lvl(p,'finest');await p.getByTestId('build').click();await p.getByTestId('sim').waitFor();
 await p.evaluate(()=>window.__remote.close('The desktop connection closed.',{quiet:false}));const g=p.getByTestId('continue-here');await g.waitFor();await L.wait(700);
 const m=await p.evaluate(()=>{const r=s=>{const e=document.querySelector(s);if(!e)return null;const b=e.getBoundingClientRect();return [b.x,b.y,b.width,b.height].map(Math.round).concat(e.scrollWidth>e.clientWidth||e.scrollHeight>e.clientHeight+1?['CLIPPED']:[])};return {banner:r('[data-testid=engine-banner]'),detail:r('[data-testid=detail-banner]'),chip:r('[data-testid=error-chip]'),text:r('.error-chip-text'),go:r('[data-testid=continue-here]')}});
 const probe=await g.evaluate(el=>{const r=el.getBoundingClientRect(),cx=r.left+r.width/2,cy=r.top+r.height/2;return [[-21,0],[21,0],[0,-21],[0,21]].map(([x,y])=>{const h=document.elementFromPoint(cx+x,cy+y);return !!h&&(h===el||el.contains(h))})});
 console.log(vp,JSON.stringify(m),JSON.stringify(probe),await L.txt(p,'error-chip'));await p.screenshot({path:`${L.V}/shots/G-${vp}.png`});await p.context().close();}}
}finally{await b.close();pv.kill()}
