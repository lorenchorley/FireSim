import { WebSocket as WS } from 'ws';
import { writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { throttledLink, encodeMessage, decodeMessage, syntheticScenario, pointIgnition, withoutContext } from './out/lib.mjs';
import { chromium } from 'playwright';
const PORT=4405, mbit=+process.argv[2]; const who=process.argv[3];
const link=await throttledLink({host:'127.0.0.1',port:PORT},{bitsPerSecond:mbit*1e6,oneWayDelayMs:20});
const sc=withoutContext(syntheticScenario({extent:6000,cellSize:10,duration:3600,ignitions:[pointIgnition('a',-1000,0,0,60)],options:{snapshotInterval:60,tier:'fast',seed:11}}));
const frame=encodeMessage({type:'init',scenario:sc});
console.log(who,'frame MiB',(frame.length/1048576).toFixed(1),'at',mbit,'Mbit/s: needs about',(frame.length*8/mbit/1e6).toFixed(0),'s');
const url=`ws://127.0.0.1:${link.port}/__firesim/engine`;const t=Date.now();const el=()=>((Date.now()-t)/1000).toFixed(1)+'s';
if(who==='node'){
 await new Promise(r=>{const ws=new WS(url,{maxPayload:1<<30});ws.on('open',()=>ws.send(JSON.stringify({type:'hello',protocol:2,code:'TESTCODE1'})));ws.on('error',e=>console.log('node err',e.message));ws.on('close',(c,x)=>{console.log('node CLOSED',c,String(x),el());r()});ws.on('message',(m,b)=>{if(!b){ws.send(frame);return}const d=decodeMessage(new Uint8Array(m));console.log('node got',d.type,d.message??'',el());if(d.type==='ready'||d.type==='error'){ws.close()}})});
}else{
 const s=createServer((q,a)=>{a.setHeader('Access-Control-Allow-Origin','*');a.end(q.url==='/f'?Buffer.from(frame):'<title>x</title>')}).listen(4406,'127.0.0.1');
 const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium'});const p=await b.newPage();p.on('console',m=>console.log('chromium',m.text(),el()));await p.goto('http://127.0.0.1:4406/');
 await p.evaluate(async(url)=>{const f=await(await fetch('/f')).arrayBuffer();await new Promise(r=>{const ws=new WebSocket(url);ws.binaryType='arraybuffer';ws.onopen=()=>ws.send('{"type":"hello","protocol":2,"code":"TESTCODE1"}');ws.onclose=e=>{console.log('CLOSED '+e.code+' '+e.reason);r()};ws.onmessage=e=>{if(typeof e.data==='string'){console.log('welcome, sending');ws.send(f);return}console.log('got binary '+e.data.byteLength);if(e.data.byteLength>50){ws.close()}}})},url);
 await b.close();s.close();
}
await link.close();process.exit();
