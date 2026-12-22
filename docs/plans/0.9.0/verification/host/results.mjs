import { WebSocket as WS } from 'ws';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { LocalSimController, connectRemote, throttledLink, demoScenario, pointIgnition, withIgnitions, syntheticScenario } from './out/lib.mjs';
const PORT=4404,PID=+readFileSync('m.pid','utf8');const rss=()=>Math.round(+/VmRSS:\s+(\d+)/.exec(readFileSync(`/proc/${PID}/status`,'utf8'))[1]/1024);
const UNTIL=1800;
const mk=async(which,seed)=>which==='kat'?withIgnitions(await demoScenario({startCivil:[2025,12,20,14],extent:6000,tier:'fast',duration:3600}),[pointIgnition('e',-2170,900,0,60)],{snapshotInterval:60,tier:'fast',seed}):syntheticScenario({extent:3000,cellSize:20,duration:3600,ignitions:[pointIgnition('a',-500,0,0,60)],options:{snapshotInterval:30,tier:'standard',seed}});
const h=(v,H)=>{const w=x=>{if(ArrayBuffer.isView(x)){H.update(x.constructor.name);H.update(new Uint8Array(x.buffer,x.byteOffset,x.byteLength))}else if(x&&typeof x==='object'){for(const k of Object.keys(x).sort()){if(['engine','msPerSimMinute','insights'].includes(k)||x[k]===undefined)continue;H.update(k);w(x[k])}}else H.update(Object.is(x,-0)?'-0':String(x))};w(v)};
const hash=s=>{const H=createHash('sha256');h(s,H);return H.digest('hex').slice(0,16)};
async function run(c,sc,stall){const m=new Map();let end;const done=new Promise((r,j)=>{c.on('status',s=>{if(!s.running&&s.time>=UNTIL-1)r()});c.on('error',e=>j(new Error(e)))});c.on('snapshot',s=>{m.set(s.time,hash(s));for(const i of s.insights??[])(m.ins??=new Set).add(JSON.stringify(i))});await c.init(sc);c.run(UNTIL);stall?.();await done;return m}
const cmp=(n,a,b)=>{let same=0,diff=0;for(const[t,x]of b)if(a.has(t))a.get(t)===x?same++:diff++;const la=[...a.keys()].pop(),lb=[...b.keys()].pop();console.log(n,'insights union equal',[...(a.ins??[])].sort().join()===[...(b.ins??[])].sort().join(),a.ins?.size,`snaps ${a.size}/${b.size} common same ${same} differ ${diff}; last t ${la}/${lb} ${a.get(la)} ${b.get(lb)}`)};
for(const which of ['kat','syn'])for(const seed of [11,12]){
 const L=await run(new LocalSimController(),await mk(which,seed));
 const r=await connectRemote({base:`http://127.0.0.1:${PORT}`,code:'TESTCODE1'});const R=await run(r.controller,await mk(which,seed));cmp(`${which} seed ${seed} loopback`,L,R);r.close();
 if(seed===11){ // stalled: ws client whose TCP socket is paused for 25 s
  let sock;class C extends WS{constructor(u){super(u);sock=this}}
  const q=await connectRemote({base:`http://127.0.0.1:${PORT}`,code:'TESTCODE1',WebSocketCtor:C});const mem=[];const iv=setInterval(()=>mem.push(rss()),500);const t=Date.now();
  const S=await run(q.controller,await mk(which,seed),()=>{setTimeout(()=>{sock._socket.pause();setTimeout(()=>sock._socket.resume(),25000)},400)});clearInterval(iv);cmp(`${which} seed ${seed} stalled 25 s (${Date.now()-t} ms), host rss max ${Math.max(...mem)}`,L,S);q.close();}
}
process.exit();
