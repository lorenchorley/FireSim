import net from 'node:net';
const raw=(port,text,host='127.0.0.1',wait=400)=>new Promise(r=>{const s=net.connect(port,host);let b='';s.on('data',d=>b+=d.toString('latin1'));s.on('error',e=>b+='ERR '+e.code);s.on('close',()=>r(b));s.write(text);setTimeout(()=>s.destroy(),wait)});
const P=4400;
const show=(l,t)=>console.log('##',l,'\n   ',t.split('\r\n\r\n').map((x,i)=>i?JSON.stringify(x.slice(0,160)):x.replace(/\r\n/g,' | ')).join(' || '));
const get=(p,hdr=[],m='GET',port=P)=>raw(port,`${m} ${p} HTTP/1.1\r\n${hdr.join('\r\n')}${hdr.length?'\r\n':''}Connection: close\r\n\r\n`);
const H='Host: 127.0.0.1:4400', HP='/__firesim/host';
show('plain',await get(HP,[H]));
for(const o of ['https://localhost','HTTPS://LOCALHOST','https://localhost/','https://localhost:443','https://localhost:444','https://localhost.evil.com','http://localhost','null','*','https://localhost ','https://user@localhost','capacitor://localhost','capacitor://localhost:1','http://foo.example','http://foo.example:80','xhttps://localhost','https://localhost, https://evil.com','https://localhost\\evil','http://localhost:4173','file://'])
 { const a=await get(HP,[H,'Origin: '+o]); const ws=await raw(P,`GET /__firesim/engine HTTP/1.1\r\n${H}\r\nOrigin: ${o}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n`,undefined,60);
 const pre=await get(HP,[H,'Origin: '+o,'Access-Control-Request-Method: GET','Access-Control-Request-Private-Network: true'],'OPTIONS');
 console.log(JSON.stringify(o),'| http ACAO:',/Access-Control-Allow-Origin: (.*)/.exec(a)?.[1]?.trim()??'-','| ws',ws.split('\r\n')[0],'| pre',pre.split('\r\n')[0]);}
show('two origins http',await get(HP,[H,'Origin: https://localhost','Origin: https://evil.com']));
show('two origins ws',await raw(P,`GET /__firesim/engine HTTP/1.1\r\n${H}\r\nOrigin: https://localhost\r\nOrigin: https://evil.com\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n`));
show('empty origin ws',await raw(P,`GET /__firesim/engine HTTP/1.1\r\n${H}\r\nOrigin:\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n`));
show('preflight listed',await get(HP,[H,'Origin: https://localhost','Access-Control-Request-Private-Network: true'],'OPTIONS'));
show('preflight unlisted',await get(HP,[H,'Origin: https://evil.com'],'OPTIONS'));
for(const h of ['evil.example:4400','localhost:4400','LOCALHOST','localhost.','localhost:99999','localhost:','127.0.0.1.evil.com','127.1','2130706433','0x7f.0.0.1','[::1]:4400','[::1','[::ffff:127.0.0.1]','[fe80::1%25eth0]','0.0.0.0','a@127.0.0.1','127.0.0.1:4400/x','127.0.0.1, evil','','vm','127.0.0.1:1'])
 console.log('Host',JSON.stringify(h),(await get(HP,['Host: '+h])).split('\r\n')[0]);
show('no host 1.1',await raw(P,`GET ${HP} HTTP/1.1\r\n\r\n`));
show('no host 1.0',await raw(P,`GET ${HP} HTTP/1.0\r\n\r\n`));
show('two hosts',await raw(P,`GET ${HP} HTTP/1.1\r\n${H}\r\nHost: evil\r\nConnection: close\r\n\r\n`));
show('garbage',await raw(P,`\x16\x03\x01 hello\r\n\r\n`));
show('abs-form',await raw(P,`GET http://evil.com${HP} HTTP/1.1\r\n${H}\r\nConnection: close\r\n\r\n`));
show('CONNECT',await raw(P,`CONNECT evil.com:80 HTTP/1.1\r\n${H}\r\n\r\n`));
for(const p of ['/','/__firesim/open','/__firesim/open?t=x','/__firesim/','/__firesim/host/','/..%2f..%2fetc/passwd','/%2e%2e/package.json','/.git','//evil.com','/assets/','/%','/x','*','/__firesim/host?x','/__firesim/HOST'])
 show(p,(await get(p,[H])).slice(0,420));
show('POST host',await get(HP,[H],'POST'));
show('post /',await get('/',[H],'POST'));
show('upgrade other path',await raw(P,`GET /x HTTP/1.1\r\n${H}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n`));
show('upgrade bad key',await raw(P,`GET /__firesim/engine HTTP/1.1\r\n${H}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\n\r\n`));
show('upgrade h2c',await raw(P,`GET / HTTP/1.1\r\n${H}\r\nUpgrade: h2c\r\nConnection: Upgrade\r\n\r\n`));
show('upgrade //',await raw(P,`GET // HTTP/1.1\r\n${H}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n\r\n`));
