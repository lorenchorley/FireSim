// page (protocol 2) against a protocol 1 host as 0.8.0 had it: hello of protocol 2 refused how?
import { WebSocketServer } from 'ws'; import { connectRemote, detectHost } from './out/lib.mjs'; import { createServer } from 'node:http';
const s=createServer((q,a)=>{a.end(JSON.stringify({app:'firesim-desktop-host',protocol:1,name:'old',cores:8,node:'v22',sessions:0,maxSessions:3,requiresCode:true}))}).listen(4407,'127.0.0.1');
const w=new WebSocketServer({server:s,path:'/__firesim/engine'});w.on('connection',c=>c.on('message',m=>{const h=JSON.parse(m);console.log('old host got a hello, code sent:',!!h.code);c.close(4400,'bad hello')}));
const base='http://127.0.0.1:4407';const p=await detectHost({base});console.log(p);
console.log('with probe:',(await connectRemote({base,code:'TESTCODE1',probe:p}).catch(e=>e)).message);
console.log('without probe:',(await connectRemote({base,code:'TESTCODE1'}).catch(e=>e)).message);process.exit();
