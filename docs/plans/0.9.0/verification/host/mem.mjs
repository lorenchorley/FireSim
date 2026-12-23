import { WebSocket } from 'ws';
import { readFileSync } from 'node:fs';
import { encodeMessage as enc, decodeMessage as dec, encodeValue, syntheticScenario, pointIgnition, withoutContext, est } from './out/lib.mjs';
const PORT=+process.argv[2], PID=+readFileSync(process.argv[3]+'.pid','utf8'), only=process.argv[4];
const rss=()=>{try{process.kill(PID,0)}catch{return 'HOST GONE'};const t=readFileSync(`/proc/${PID}/status`,'utf8');const g=k=>Math.round(+new RegExp(k+':\\s+(\\d+)').exec(t)?.[1]/1024);return `rss ${g('VmRSS')} peak ${g('VmHWM')} MiB`};
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
export const session=()=>new Promise((r,j)=>{const ws=new WebSocket(`ws://127.0.0.1:${PORT}/__firesim/engine`,{maxPayload:1<<30});const s={ws,ev:[],snaps:0,bytes:0};ws.on('open',()=>ws.send(JSON.stringify({type:'hello',protocol:2,code:'TESTCODE1'})));ws.on('error',e=>s.ev.push('ERR '+e.message));ws.on('close',(c,x)=>{s.closed=c;s.ev.push(`CLOSE ${c} ${x}`)});ws.on('message',(m,b)=>{if(!b){r(s);return}s.bytes+=m.length;const d=dec(new Uint8Array(m));if(d.type==='snapshot')s.snaps++;else if(d.type==='error')s.ev.push('error: '+d.message);else if(d.type==='ready')s.ev.push('ready')})});
const wait=async(s,ms)=>{const t=Date.now();while(Date.now()-t<ms&&!s.ev.some(e=>/^(error|ready|CLOSE)/.test(e)))await sleep(50);return Date.now()-t};
const base=()=>withoutContext(syntheticScenario({extent:3000,cellSize:30,duration:3600,ignitions:[pointIgnition('a',-500,0,0,60)],options:{snapshotInterval:60,tier:'fast',seed:1}}));
const cases={
 ok:s=>s,
 terrainNull:s=>({...s,terrain:null}), scenarioNull:()=>null, scenarioStr:()=>'x', empty:()=>({}),
 nxLieSmall:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,nx:1,ny:1}},fuel:{...s.fuel,grid:{...s.fuel.grid,nx:1,ny:1}}}),
 nxHuge:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,nx:1e5,ny:1e5}},fuel:{...s.fuel,grid:{...s.fuel.grid,nx:1e5,ny:1e5}}}),
 nxStr:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,nx:'20000',ny:'20000'}},fuel:{...s.fuel,grid:{...s.fuel.grid,nx:20000,ny:20000}}}),
 nxStrBoth:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,nx:'20000',ny:'20000'}},fuel:{...s.fuel,grid:{...s.fuel.grid,nx:'20000',ny:'20000'}}}),
 nxNeg:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,nx:-20000,ny:-20000}},fuel:{...s.fuel,grid:{...s.fuel.grid,nx:-20000,ny:-20000}}}),
 extentHuge:s=>({...s,extent:1e7}), extentStr:s=>({...s,extent:'120000'}), extentNum:s=>({...s,extent:120000}), extentNeg:s=>({...s,extent:-6000}), extentTiny:s=>({...s,extent:1}),extentInf:s=>({...s,extent:Infinity}),
 cellHuge:s=>({...s,terrain:{...s.terrain,grid:{...s.terrain.grid,cellSize:3e4}},fuel:{...s.fuel,grid:{...s.fuel.grid,cellSize:3e4}}}),
 hiResHuge:s=>({...s,terrainHiRes:{grid:{...s.terrain.grid,nx:20000,ny:20000,cellSize:10},elevation:new Float32Array(4)}}),
 embersHuge:s=>({...s,options:{...s.options,maxEmbers:1e8}}), embersStr:s=>({...s,options:{...s.options,maxEmbers:'6000000'}}), embersNum:s=>({...s,options:{...s.options,maxEmbers:6e6}}),
 embersArr:s=>({...s,options:{...s.options,maxEmbers:[6e6]}}),
 durationHuge:s=>({...s,duration:1e15}),
};
for(const [n,f] of Object.entries(cases)){ if(only&&n!==only)continue;
 const s=await session(); const sc=f(base()); const fr=enc({type:'init',scenario:sc}); const e=est.checkSession(fr.length,sc,Infinity).estimate/1048576|0;
 s.ws.send(fr); const ms=await wait(s,25000);await sleep(300); console.log(n.padEnd(13),`est ${e} MiB`,rss(),ms+'ms',s.ev.join(' ; ').slice(0,200)); 
 if(s.ws.readyState===1){s.ws.close();} await sleep(600);
 try{process.kill(PID,0)}catch{console.log('HOST DIED');process.exit()}
}
