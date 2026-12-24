// The guards of the engine link: the handshake, the hello, the limits, the heartbeat and the ways a session ends.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { CODE, connect, raw, session, sleep, start, waitFor, wsFrame } from './support.mjs';

const APPS = ['https://localhost', 'capacitor://localhost'];
const status = async (h, options) => {
  const r = raw(h, options);
  await r.answered;
  r.destroy();
  return r.status;
};
const closedBy = async (p, code, reason) => {
  const c = await p.closed;
  assert.equal(c.code, code, c.reason);
  if (reason !== undefined) assert.equal(c.reason, reason);
};
test('U01 the handshake is refused under a wrong Host, path or Origin', async (t) => {
  const h = await start(t);
  assert.equal(await status(h, { headers: { Host: 'attacker.example' } }), 421);
  assert.equal(await status(h, { path: '/' }), 404);
  assert.equal(await status(h, { path: '/__firesim/engine/x' }), 404);
  for (const origin of ['http://evil.example', 'https://localhost', 'capacitor://localhost', 'null', `http://127.0.0.1:${h.port + 1}`]) assert.equal(await status(h, { headers: { Origin: origin } }), 403, origin);
  await h.log('refused 127.0.0.1: a page from another origin');
});

test('U02 the page the host served, a listed app and a client with no Origin may connect', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  assert.equal(await status(h, {}), 101);
  assert.equal(await status(h, { headers: { Origin: `http://127.0.0.1:${h.port}` } }), 101);
  for (const origin of APPS) assert.equal(await status(h, { headers: { Origin: origin } }), 101, origin);
  assert.equal(await status(h, { path: '/__firesim/engine?x=1' }), 101);
});

test('U03 a handshake that is not one is refused', async (t) => {
  const h = await start(t);
  assert.equal(await status(h, { headers: { 'Sec-WebSocket-Key': 'short' } }), 400);
  assert.equal(await status(h, { headers: { 'Sec-WebSocket-Key': null } }), 400);
  assert.equal(await status(h, { headers: { Upgrade: 'h2c' } }), 400);
  assert.equal(await status(h, { method: 'POST', headers: { 'Content-Length': '0' } }), 405);
  const r = raw(h, { headers: { 'Sec-WebSocket-Version': '7' } });
  await r.answered;
  assert.equal(r.status, 400);
  assert.equal(r.headers['sec-websocket-version'], '13, 8');
});

test('U04 compression is not negotiated, and the first subprotocol offered is taken', async (t) => {
  const h = await start(t);
  const r = raw(h, { headers: { 'Sec-WebSocket-Extensions': 'permessage-deflate; client_max_window_bits', 'Sec-WebSocket-Protocol': 'one, two' } });
  await r.answered;
  assert.equal(r.status, 101);
  assert.equal(r.headers['sec-websocket-extensions'], undefined);
  assert.equal(r.headers['sec-websocket-protocol'], 'one');
});

test('E01 a good hello is welcomed with the fields a released page reads', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  const p = await session(h, { origin: 'capacitor://localhost' });
  const w = p.welcome;
  assert.deepEqual(Object.keys(w), ['type', 'session', 'protocol', 'name', 'cores', 'node', 'sessions', 'maxSessions']);
  assert.equal(w.type, 'welcome');
  assert.match(w.session, /^[0-9a-f]{12}$/);
  assert.equal(w.protocol, 2);
  assert.equal(w.name, 'conformance');
  assert.ok(Number.isInteger(w.cores) && w.cores > 0);
  assert.equal(typeof w.node, 'string');
  assert.equal(w.sessions, 1);
  assert.equal(w.maxSessions, 2);
  await h.log(`connect 127.0.0.1 session ${w.session} (1 of 2)`);
});

test('E02 a wrong code is closed with 4401', async (t) => {
  const h = await start(t);
  const p = connect(h);
  await p.open;
  p.hello({ code: 'ZZZZ2345' });
  await closedBy(p, 4401, 'wrong code');
  await h.log('refused 127.0.0.1: wrong code');
});

test('E03 the code is taken in lower case too', async (t) => {
  const h = await start(t);
  const p = connect(h);
  await p.open;
  p.hello({ code: ` ${CODE.toLowerCase()} ` });
  assert.equal((await p.text()).type, 'welcome');
});

test('E04 another protocol is closed with 4426 and the version of the host', async (t) => {
  const h = await start(t);
  const p = connect(h);
  await p.open;
  p.hello({ protocol: 3, code: 'WRONG' });
  await closedBy(p, 4426, 'protocol 2');
  await h.log('refused 127.0.0.1: a hello of protocol 3 (this host speaks 2)');
});

test('E05 a first frame that is not a hello is closed with 4400', async (t) => {
  const h = await start(t);
  for (const first of ['nonsense', '[]', 'null', '{"type":"hello","protocol":"2","code":"ABCD2345"}', '{"type":"hello","protocol":2.5,"code":"ABCD2345"}', '{"type":"hello","protocol":2}', Buffer.from('{"type":"hello","protocol":2,"code":"ABCD2345"}')]) {
    const p = connect(h);
    await p.open;
    p.send(first);
    await closedBy(p, 4400, 'bad hello');
  }
  await h.log('refused 127.0.0.1: a first frame that is not a hello');
});

test('E06 no hello within the time is closed with 4400', async (t) => {
  const h = await start(t, { helloTimeoutMs: 300 });
  const p = connect(h);
  await p.open;
  await closedBy(p, 4400, 'no hello');
  await h.log('refused 127.0.0.1: no hello in time');
});

test('E07 the time for the hello is 5 seconds by default', async (t) => {
  const h = await start(t);
  const p = connect(h);
  await p.open;
  const t0 = Date.now();
  await closedBy(p, 4400, 'no hello');
  const took = Date.now() - t0;
  assert.ok(took > 4500 && took < 7000, `${took} ms`);
});

test('E08 a hello of more than 4096 bytes is closed with 1009', async (t) => {
  const h = await start(t);
  const padded = (n) => {
    const base = JSON.stringify({ type: 'hello', protocol: 2, code: CODE, pad: '' });
    return base.replace('"pad":""', `"pad":"${'x'.repeat(n - base.length)}"`);
  };
  const ok = connect(h);
  await ok.open;
  ok.send(padded(4096));
  assert.equal((await ok.text()).type, 'welcome');
  const over = connect(h);
  await over.open;
  over.send(padded(4097));
  await closedBy(over, 1009);
});

test('E09 five wrong codes from one address refuse it for a while with 4429, and only it', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  for (let i = 0; i < 5; i++) {
    const p = connect(h);
    await p.open;
    p.hello({ code: 'ZZZZ2345' });
    await closedBy(p, 4401);
  }
  await h.log('refused 127.0.0.1: wrong code (that address is now refused for a while)');
  const right = connect(h);
  await right.open;
  right.hello();
  await closedBy(right, 4429, 'too many wrong codes');
  const other = await session(h, { localAddress: '127.0.0.2' });
  assert.equal(other.welcome.type, 'welcome');
});

test('E10 the refusal of an address ends when its time is up', async (t) => {
  const h = await start(t, { rateLimit: { max: 2, blockMs: 700 } });
  for (let i = 0; i < 2; i++) {
    const p = connect(h);
    await p.open;
    p.hello({ code: 'ZZZZ2345' });
    await closedBy(p, 4401);
  }
  const early = connect(h);
  await early.open;
  early.hello();
  await closedBy(early, 4429);
  await sleep(900);
  assert.equal((await session(h)).welcome.type, 'welcome');
});

test('E11 no free session is closed with 4503, and a session that ends frees its place', async (t) => {
  const h = await start(t, { maxSessions: 1 });
  const first = await session(h);
  const second = connect(h);
  await second.open;
  second.hello();
  await closedBy(second, 4503, 'no free session');
  first.ws.close(1000);
  await h.log(`close 127.0.0.1 session ${first.welcome.session} (1000)`);
  await h.log('engine terminated');
  assert.equal((await session(h)).welcome.type, 'welcome');
});

test('L01 four connections that wait from one address is the most: the fifth gets 503', async (t) => {
  const h = await start(t);
  const waiting = [];
  for (let i = 0; i < 4; i++) {
    const r = raw(h);
    await r.answered;
    assert.equal(r.status, 101);
    waiting.push(r);
  }
  assert.equal(await status(h, {}), 503);
  waiting[0].destroy();
  await sleep(200);
  assert.equal(await status(h, {}), 101);
});

test('L02 sixteen connections that wait in all is the most', async (t) => {
  const h = await start(t);
  for (let a = 1; a <= 4; a++) {
    for (let i = 0; i < 4; i++) {
      const r = raw(h, { localAddress: `127.0.0.${a}` });
      await r.answered;
      assert.equal(r.status, 101, `127.0.0.${a} ${i}`);
    }
  }
  assert.equal(await status(h, { localAddress: '127.0.0.9' }), 503);
});

test('L03 a frame larger than the limit is closed with 1009 from its header alone', async (t) => {
  const h = await start(t);
  const r = raw(h);
  await r.hello();
  r.write(wsFrame(2, Buffer.alloc(0), { declared: 128 * 1024 * 1024 + 1 }));
  assert.equal(await r.closeCode(), 1009);
  await h.log('(1011)');
});

test('L04 a frame of the limit is taken and one byte more is not', async (t) => {
  const h = await start(t, { maxFrameBytes: 100_000 });
  const p = await session(h);
  p.send(Buffer.alloc(100_000));
  assert.equal((await p.message()).bytes, 100_000);
  p.send(Buffer.alloc(100_001));
  await closedBy(p, 1009);
});

test('L05 the limit counts a message sent in fragments', async (t) => {
  const h = await start(t, { maxFrameBytes: 100_000 });
  const r = raw(h);
  await r.hello();
  r.write(wsFrame(2, Buffer.alloc(60_000), { fin: false }));
  r.write(wsFrame(0, Buffer.alloc(40_000)));
  await r.frame(2);
  r.write(wsFrame(2, Buffer.alloc(60_000), { fin: false }));
  r.write(wsFrame(0, Buffer.alloc(0), { declared: 40_001 }));
  assert.equal(await r.closeCode(), 1009);
});

test('L06 a frame that breaks the protocol is closed: not masked, a reserved bit, text that is not UTF-8', async (t) => {
  const h = await start(t);
  for (const [bytes, code] of [
    [wsFrame(2, Buffer.alloc(4), { masked: false }), 1002],
    [wsFrame(2, Buffer.alloc(4), { rsv: 4 }), 1002],
    [wsFrame(1, Buffer.from([0xc3, 0x28])), 1007],
  ]) {
    const r = raw(h);
    await r.answered;
    r.write(bytes);
    assert.equal(await r.closeCode(), code);
  }
});

test('S01 a text frame after the welcome is closed with 4400', async (t) => {
  const h = await start(t);
  const p = await session(h);
  p.send('{}');
  await closedBy(p, 4400, 'binary frames only');
});

test('S02 a ping is answered by the host with the same t', async (t) => {
  const h = await start(t);
  const p = await session(h);
  for (const value of [0, 1234.5, -7]) {
    p.command({ type: 'ping', t: value });
    assert.deepEqual(await p.message(), { type: 'pong', t: value });
  }
  p.command({ type: 'ping', t: NaN });
  assert.ok(Number.isNaN((await p.message()).t));
});

test('S03 more than 20 pings in a second are closed with 1008', async (t) => {
  const h = await start(t);
  const p = await session(h);
  for (let i = 0; i < 21; i++) p.command({ type: 'ping', t: i });
  await closedBy(p, 1008, 'too many pings');
  await h.log(`session ${p.welcome.session}: more than 20 pings in a second`);
});

test('S04 more messages in a second than the limit are closed with 1008', async (t) => {
  const h = await start(t, { messagesPerSecond: 5 });
  const p = await session(h);
  for (let i = 0; i < 6; i++) p.command({ type: 'pause' });
  await closedBy(p, 1008, 'too many messages');
  await h.log(`session ${p.welcome.session}: more than 5 messages in a second`);
});

test('S05 while the engine is behind no frame is read, and none is lost', async (t) => {
  const h = await start(t);
  const p = await session(h);
  p.command({ type: 'conf:busy', ms: 600 });
  await sleep(100);
  const t0 = Date.now();
  p.command({ type: 'after' });
  assert.equal((await p.message()).type, 'conf:size');
  assert.ok(Date.now() - t0 > 350, `${Date.now() - t0} ms`);
});

test('S06 a note of the engine is logged as printable text, three times for a session at most', async (t) => {
  const h = await start(t);
  const p = await session(h);
  for (let i = 0; i < 5; i++) p.command({ type: 'conf:note' });
  p.command({ type: 'other' });
  await p.message();
  assert.equal(h.logs.filter((l) => l === `session ${p.welcome.session}: a note?with a line break`).length, 3);
});

test('B01 a slow link holds the engine back and lets it go again', async (t) => {
  const h = await start(t, { highWaterBytes: 64 * 1024, lowWaterBytes: 32 * 1024 });
  const p = await session(h);
  p.ws.pause();
  p.command({ type: 'conf:data-please', count: 16, n: 1024 * 1024 });
  await h.log(`slow link 127.0.0.1 session ${p.welcome.session}: the run is held back while the link catches up`);
  await h.log('engine hold true');
  p.ws.resume();
  for (let i = 0; i < 16; i++) assert.equal((await p.message()).data.length, 1024 * 1024);
  await h.log('engine hold false');
});

test('B02 a session with too much waiting for too long is closed with 1008', async (t) => {
  const h = await start(t, { maxBufferedBytes: 1024 * 1024, maxBufferedMs: 300 });
  const p = await session(h);
  p.ws.pause();
  p.command({ type: 'conf:data-please', count: 24, n: 1024 * 1024 });
  await h.log(`session ${p.welcome.session}: more than 1048576 bytes waited to be sent for over 300 ms`);
  p.ws.resume();
  await closedBy(p, 1008, 'link too slow');
});

test('K01 the host sends WebSocket pings, and a page that answers them stays', async (t) => {
  const h = await start(t, { pingIntervalMs: 100, deadAfterMs: 400 });
  const p = await session(h);
  await sleep(1200);
  assert.ok(p.pings >= 5, `${p.pings} pings`);
  assert.equal(p.ws.readyState, p.ws.OPEN);
});

test('K02 a client that says nothing is dropped after the time', async (t) => {
  const h = await start(t, { pingIntervalMs: 100, deadAfterMs: 400 });
  const r = raw(h);
  await r.hello();
  const t0 = Date.now();
  await waitFor(() => r.ended, 'the drop', 4000);
  assert.ok(Date.now() - t0 > 300);
  await h.log('(1006)');
});

test('K03 a frame that comes slowly is a sign of life', async (t) => {
  const h = await start(t, { pingIntervalMs: 200, deadAfterMs: 600, minUploadBytesPerSecond: 2048 });
  const r = raw(h);
  await r.hello();
  const whole = wsFrame(2, Buffer.alloc(20_000));
  for (let at = 0; at < whole.length; at += 1000) {
    r.write(whole.subarray(at, at + 1000));
    await sleep(80);
  }
  await r.frame(2);
  assert.equal(r.ended, false);
});

test('X01 an engine that fails is told to the page, then 1011', async (t) => {
  const h = await start(t);
  const p = await session(h);
  p.command({ type: 'conf:fail' });
  assert.deepEqual(await p.message(), { type: 'error', message: 'The simulation engine stopped: boom' });
  await closedBy(p, 1011, 'engine stopped');
});

test('X02 an engine that ends closes its session with 1011', async (t) => {
  const h = await start(t);
  const p = await session(h);
  p.command({ type: 'conf:exit' });
  await closedBy(p, 1011, 'engine stopped');
  await h.log(`close 127.0.0.1 session ${p.welcome.session} (1011)`);
});

test('X03 the close of the page is answered with its code, and the engine is ended', async (t) => {
  const h = await start(t);
  const p = await session(h);
  p.ws.close(4001, 'bye');
  assert.equal((await p.closed).code, 4001);
  await h.log('engine terminated');
  await h.log(`close 127.0.0.1 session ${p.welcome.session} (4001)`);
});

test('X04 a host that stops closes its sessions with 1001', async (t) => {
  const h = await start(t);
  const p = await session(h);
  h.tell('close');
  await closedBy(p, 1001, 'host stopping');
  await h.exited;
});

test('G01 the log never holds the code', async (t) => {
  const h = await start(t);
  const p = connect(h);
  await p.open;
  p.hello({ code: 'WRONG234' });
  await closedBy(p, 4401);
  (await session(h)).ws.close();
  await h.log('engine terminated');
  const all = h.logs.join('\n') + h.errors;
  assert.ok(!all.includes(CODE) && !all.includes('WRONG234'), all);
});

test('L07 a client that does not answer the close is dropped within 3 s', async (t) => {
  const h = await start(t);
  const r = raw(h);
  await r.answered;
  r.write(wsFrame(1, Buffer.from(JSON.stringify({ type: 'hello', protocol: 2, code: 'ABCD2346' }))));
  assert.equal(await r.closeCode(), 4401);
  const t0 = Date.now();
  await waitFor(() => r.ended, 'the drop', 4000);
  assert.ok(Date.now() - t0 < 3500);
});

test('L08 a closed session keeps its place until its engine has ended', async (t) => {
  const h = await start(t, { maxSessions: 1 });
  const first = await session(h);
  first.command({ type: 'conf:linger', ms: 1500 });
  first.ws.close(1000);
  await h.log(`session ${first.welcome.session} (1000)`);
  const second = connect(h);
  await second.open;
  second.hello();
  await closedBy(second, 4503, 'no free session');
  await h.log('engine terminated');
  assert.equal((await session(h)).welcome.type, 'welcome');
});

test('K04 a client whose bytes come slower than the least rate is closed', async (t) => {
  const h = await start(t, { pingIntervalMs: 100, deadAfterMs: 400, minUploadBytesPerSecond: 100_000 });
  const r = raw(h);
  await r.hello();
  const whole = wsFrame(2, Buffer.alloc(20_000));
  for (let at = 0; at < whole.length && !r.ended; at += 100) {
    r.write(whole.subarray(at, at + 100));
    await sleep(50);
  }
  await waitFor(() => r.ended, 'the drop', 2000);
  await h.log('(1006)');
});

test('U05 a handshake refused for its Host does not count as a wrong code', async (t) => {
  const h = await start(t);
  for (let i = 0; i < 6; i++) assert.equal(await status(h, { headers: { Host: 'attacker.example' } }), 421);
  assert.equal((await session(h)).welcome.type, 'welcome');
});

test('G02 the log holds at most 20 refused connections in a minute', async (t) => {
  const h = await start(t);
  for (let i = 0; i < 25; i++) assert.equal(await status(h, { headers: { Origin: 'http://evil.example' } }), 403);
  await sleep(200);
  assert.equal(h.logs.filter((l) => l.startsWith('refused ')).length, 20);
});

test('G03 a refused Host name is logged once', async (t) => {
  const h = await start(t);
  for (let i = 0; i < 3; i++) assert.equal(await status(h, { headers: { Host: 'attacker.example' } }), 421);
  await sleep(200);
  assert.equal(h.logs.filter((l) => l.startsWith('refused ')).length, 1);
});
