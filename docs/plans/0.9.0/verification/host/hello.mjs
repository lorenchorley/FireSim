import { WebSocket } from 'ws';
const CODE='TESTCODE1';
export const sock=(port,{host='127.0.0.1',local,first,bin=false,hold=0,opts={}}={})=>new Promise(r=>{const ws=new WebSocket(`ws://${host}:${port}/__firesim/engine`,{localAddress:local,...opts});const t=Date.now();const o={msgs:[]};ws.on('open',()=>{if(first!==undefined)for(const f of [].concat(first))ws.send(f,{binary:bin})});ws.on('message',(m,b)=>{o.msgs.push(b?'<bin '+m.length+'>':String(m));if(hold)setTimeout(()=>ws.close(),hold);else if(hold===0)ws.close()});ws.on('close',(c,x)=>r({...o,code:c,reason:String(x),ms:Date.now()-t}));ws.on('error',e=>{o.err=e.message});ws.on('unexpected-response',(q,s)=>{r({http:s.statusCode});q.destroy()})});
const hello=(code,protocol=2,extra={})=>JSON.stringify({type:'hello',protocol,code,...extra});
if(process.argv[2]==='1'){
 const P=4401, L=i=>`127.0.1.${i}`;
 console.log('right',await sock(P,{local:L(1),first:hello(CODE)}));
 console.log('lower/space code',await sock(P,{local:L(1),first:hello(' testcode1 ')}));
 for(const [n,f] of Object.entries({p1:hello(CODE,1),p3:hello(CODE,3),p1wrong:hello('NOPE1234',1),phuge:hello(CODE,1e300),pstr:hello(CODE,'2'),pfloat:hello(CODE,2.5),nocode:JSON.stringify({type:'hello',protocol:2}),arr:'[]',nul:'null',junk:'x{',codeobj:hello({}),big:hello('A'.repeat(5000)),proto:'{"__proto__":{"type":"hello","protocol":2,"code":"'+CODE+'"}}'}))
  console.log(n,JSON.stringify(await sock(P,{local:L(2),first:f})));
 console.log('binary hello',JSON.stringify(await sock(P,{local:L(2),first:Buffer.from(hello(CODE)),bin:true})));
 console.log('silent',JSON.stringify(await sock(P,{local:L(2)})));
 for(let i=0;i<6;i++)console.log('wrong',i+1,JSON.stringify(await sock(P,{local:L(3),first:hello('WRONG123')})));
 console.log('right after block',JSON.stringify(await sock(P,{local:L(3),first:hello(CODE)})));
 console.log('proto1 when blocked',JSON.stringify(await sock(P,{local:L(3),first:hello(CODE,1)})));
 // 4 parallel sockets race 
 console.log('parallel x12 wrong:',(await Promise.all(Array.from({length:12},()=>sock(P,{local:L(4),first:hello('WRONG123')})))).map(x=>x.code??x.http).join());
 // hello wrong then right in the same socket
 console.log('wrong+right same socket',JSON.stringify(await sock(P,{local:L(5),first:[hello('WRONG123'),hello(CODE)]})));
 // 4 wrong + right (owner) reset
 for(let k=0;k<2;k++)for(let i=0;i<4;i++)await sock(P,{local:L(6),first:hello('WRONG123')}).then(()=>i===3&&sock(P,{local:L(6),first:hello(CODE)}).then(x=>console.log('4 wrong then right',x.msgs.length,x.code)));
 // text after welcome
 console.log('text after welcome',JSON.stringify(await sock(P,{local:L(7),first:[hello(CODE),'text'],hold:-1})));
 console.log('sessions 4 parallel',(await Promise.all([1,2,3,4].map(i=>sock(P,{local:L(10+i),first:hello(CODE),hold:800})))).map(x=>[x.msgs[0]?.slice(0,0)+x.msgs.length,x.code,x.reason].join('/')).join('  '));
 // rotating source addresses: guess rate
 let n=0,codes={};const t=Date.now();let k=0;const worker=async()=>{while(Date.now()-t<5000){const i=k++;const a=`127.${1+((i/5)>>16&127)}.${(i/5)>>8&255}.${1+((i/5|0)%254)}`;const r=await sock(P,{local:a,first:hello('WRONG'+String(i%1000).padStart(3,'0'))});codes[r.code??('h'+r.http)]=(codes[r.code??('h'+r.http)]??0)+1;n++}};
 await Promise.all(Array.from({length:12},worker));console.log('rotating addresses: attempts in 5s',n,codes);
}
