import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { LocalSimController, connectRemote, syntheticScenario, pointIgnition } from './out/lib.mjs';
const mk=()=>syntheticScenario({extent:3000,cellSize:20,duration:3600,ignitions:[pointIgnition('a',-500,0,0,60)],options:{snapshotInterval:30,tier:'standard',seed:11}});
const leaves=(x,p,o)=>{if(ArrayBuffer.isView(x))o[p]=x.constructor.name+x.length+createHash('sha1').update(new Uint8Array(x.buffer,x.byteOffset,x.byteLength)).digest('hex').slice(0,8);else if(x&&typeof x==='object'){for(const k in x)if(x[k]!==undefined)leaves(x[k],p+'.'+k,o)}else o[p]=Object.is(x,-0)?'-0':String(x);return o};
const run=async c=>{const m=new Map();const d=new Promise(r=>c.on('status',s=>{if(!s.running&&s.time>=899)r()}));c.on('snapshot',s=>m.set(s.time,leaves(s,'',{})));await c.init(mk());c.run(900);await d;return m};
const a=await run(new LocalSimController()),b=await run(new LocalSimController());const r=await connectRemote({base:'http://127.0.0.1:4404',code:'TESTCODE1'});const c=await run(r.controller);
const cmp=(n,x,y)=>{const f={};let t=0;for(const[k,v]of y){const u=x.get(k);if(!u)continue;t++;for(const p of new Set([...Object.keys(u),...Object.keys(v)]))if(u[p]!==v[p]){const g=p.replace(/\.\d+/g,'.N');(f[g]??={n:0,ex:[u[p],v[p]]}).n++}}console.log(n,'common',t);for(const[p,v]of Object.entries(f))console.log('  ',p,v.n,v.ex.join(' vs ').slice(0,80))};
cmp('local vs local',a,b);cmp('local vs host',a,c);process.exit();
