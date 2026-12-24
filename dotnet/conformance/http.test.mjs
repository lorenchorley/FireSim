// The guards of plain requests: Host, /__firesim/host, static files and the one-use link.
import assert from 'node:assert/strict';
import { connect as tcp } from 'node:net';
import { test } from 'node:test';
import { CODE, get, HOST, sleep, start } from './support.mjs';

const PROBE = '{"app":"firesim-desktop-host","protocol":2,"requiresCode":true}';
const APPS = ['https://localhost', 'capacitor://localhost'];

test('H01 a Host header that is not a name of this computer gets 421', async (t) => {
  const h = await start(t);
  for (const host of ['attacker.example', 'attacker.example:80', 'localhost.attacker.example', 'desk-pc.attacker.example', '127.1', '2130706433', 'localhost:99999']) {
    const r = await get(h, '/__firesim/host', { host });
    assert.equal(r.status, 421, host);
    assert.equal(r.body, '', host);
    assert.equal(r.headers['cache-control'], 'no-store', host);
  }
  await h.log('refused 127.0.0.1: the Host header "attacker.example" is not a name of this computer (--allow-host NAME adds one)');
});

test('H02 an IP literal, localhost and the names of the computer are taken', async (t) => {
  const h = await start(t);
  for (const host of ['127.0.0.1', '192.168.1.20:4300', '[::1]:4300', 'localhost', 'LocalHost:4300', 'desk-pc', 'Desk-PC.local:4300']) assert.equal((await get(h, '/__firesim/host', { host })).status, 200, host);
});

test('H03 a request without a Host header is refused', async (t) => {
  const h = await start(t);
  // HTTP/1.1 requires the header: Node's server and Kestrel both answer 400 before the host is asked.
  const r = await get(h, '/__firesim/host', { host: null });
  assert.equal(r.status, 400);
});

test('P01 the probe says exactly what the host is and nothing more', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  const r = await get(h, '/__firesim/host');
  assert.equal(r.status, 200);
  assert.equal(r.body, PROBE);
  assert.equal(r.headers['content-type'], 'application/json; charset=utf-8');
  assert.equal(r.headers['cache-control'], 'no-store');
  assert.equal(r.headers['x-content-type-options'], 'nosniff');
  assert.equal(r.headers.vary, 'Origin');
  assert.equal(r.headers['access-control-allow-origin'], undefined);
  assert.equal(r.headers.server, undefined);
  const head = await get(h, '/__firesim/host', { method: 'HEAD' });
  assert.equal(head.status, 200);
  assert.equal(head.headers['content-length'], String(PROBE.length));
});

test('P02 the probe gives its origin back to a listed origin only, never "*"', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  for (const origin of APPS) assert.equal((await get(h, '/__firesim/host', { headers: { Origin: origin } })).headers['access-control-allow-origin'], origin);
  for (const origin of ['https://evil.example', 'http://localhost', 'null']) {
    const r = await get(h, '/__firesim/host', { headers: { Origin: origin } });
    assert.equal(r.headers['access-control-allow-origin'], undefined, origin);
  }
});

test('P03 the preflight of a listed origin is answered, with the private network header when asked', async (t) => {
  const h = await start(t, { allowedOrigins: APPS });
  const r = await get(h, '/__firesim/host', { method: 'OPTIONS', headers: { Origin: 'https://localhost', 'Access-Control-Request-Private-Network': 'true' } });
  assert.equal(r.status, 204);
  assert.equal(r.headers['access-control-allow-origin'], 'https://localhost');
  assert.equal(r.headers['access-control-allow-methods'], 'GET, HEAD, OPTIONS');
  assert.equal(r.headers['access-control-allow-headers'], 'Cache-Control, Pragma');
  assert.equal(r.headers['access-control-max-age'], '600');
  assert.equal(r.headers['access-control-allow-private-network'], 'true');
  assert.equal(r.headers['access-control-allow-credentials'], undefined);
  assert.equal((await get(h, '/__firesim/host', { method: 'OPTIONS', headers: { Origin: 'https://evil.example' } })).status, 405);
});

test('P04 the probe takes GET and HEAD only', async (t) => {
  const h = await start(t);
  const r = await get(h, '/__firesim/host', { method: 'POST' });
  assert.equal(r.status, 405);
  assert.equal(r.headers.allow, 'GET, HEAD');
});

test('F01 a path that leaves the folder or cannot be read is 400', async (t) => {
  const h = await start(t);
  for (const path of ['/..%2f..%2fsecret.txt', '/%2e%2e%2fsecret.txt', '/assets/..%2f..%2fsecret.txt', '/a%5cb', '/a%00b', '/%zz', '/%c3']) {
    const r = await get(h, path);
    assert.equal(r.status, 400, path);
    // A NUL in the path: Kestrel refuses it itself, with the same status and no body.
    assert.equal(r.body, HOST === 'cs' && path === '/a%00b' ? '' : 'Bad request\n', path);
  }
});

test('F02 dot segments are resolved inside the folder and never reach outside', async (t) => {
  const h = await start(t);
  assert.equal((await get(h, '/assets/../data.json')).body, '{"a":1}');
  assert.equal((await get(h, '/assets/%2e%2e/data.json')).body, '{"a":1}');
  assert.equal((await get(h, '/../../secret.txt')).status, 404);
});

test('F03 a dot file, a missing file and a folder without index.html are 404', async (t) => {
  const h = await start(t);
  for (const path of ['/.secret', '/%2esecret', '/nope.js', '/empty/', '/data.json/x', '/assets']) {
    const r = await get(h, path);
    assert.equal(r.status, 404, path);
    assert.equal(r.body, 'Not found\n', path);
  }
});

test('F04 a link that leads out of the folder is 404', async (t) => {
  const h = await start(t);
  assert.equal((await get(h, '/out.txt')).status, 404);
  assert.equal((await get(h, '/up/secret.txt')).status, 404);
});

test('F05 a static file takes GET and HEAD only', async (t) => {
  const h = await start(t);
  for (const method of ['POST', 'PUT', 'DELETE', 'OPTIONS']) {
    const r = await get(h, '/data.json', { method });
    assert.equal(r.status, 405, method);
    assert.equal(r.headers.allow, 'GET, HEAD', method);
  }
});

test('F06 index.html is never cached, assets are, the rest revalidates', async (t) => {
  const h = await start(t);
  for (const path of ['/', '/index.html']) {
    const r = await get(h, path);
    assert.equal(r.headers['cache-control'], 'no-store', path);
    assert.equal(r.headers.etag, undefined, path);
    assert.equal(r.headers['content-type'], 'text/html; charset=utf-8');
  }
  const asset = await get(h, '/assets/app-1a2b.js');
  assert.equal(asset.headers['cache-control'], 'public, max-age=31536000, immutable');
  assert.equal(asset.headers['content-type'], 'text/javascript; charset=utf-8');
  const data = await get(h, '/data.json');
  assert.equal(data.headers['cache-control'], 'no-cache');
  assert.match(data.headers.etag, /^W\/"7-[0-9a-f]+"$/);
  assert.equal(data.headers['x-content-type-options'], 'nosniff');
  assert.equal(data.headers['referrer-policy'], 'no-referrer');
  assert.equal((await get(h, '/sub/')).body, '<p>sub</p>');
  assert.equal((await get(h, '/a%20b.txt?x=1')).body, 'space');
});

test('F07 a matching If-None-Match gets 304, and HEAD has no body', async (t) => {
  const h = await start(t);
  const first = await get(h, '/data.json');
  const again = await get(h, '/data.json', { headers: { 'If-None-Match': first.headers.etag } });
  assert.equal(again.status, 304);
  assert.equal(again.body, '');
  const head = await get(h, '/data.json', { method: 'HEAD' });
  assert.equal(head.status, 200);
  assert.equal(head.headers['content-length'], '7');
  assert.equal(head.body, '');
});

test('O01 the one-use link redirects once, then is 410', async (t) => {
  const h = await start(t, { openToken: true });
  const first = await get(h, `/__firesim/open?t=${h.token}`);
  assert.equal(first.status, 302);
  assert.equal(first.headers.location, `/#code=${CODE}`);
  assert.equal(first.headers['cache-control'], 'no-store');
  assert.equal(first.headers['referrer-policy'], 'no-referrer');
  const second = await get(h, `/__firesim/open?t=${h.token}`);
  assert.equal(second.status, 410);
  assert.equal(second.body, 'This link was used already or has run out. Open the address the host printed.');
});

test('O02 only a GET spends the one-use link, and a wrong token is 410', async (t) => {
  const h = await start(t, { openToken: true });
  const head = await get(h, `/__firesim/open?t=${h.token}`, { method: 'HEAD' });
  assert.equal(head.status, 405);
  assert.equal(head.headers.allow, 'GET');
  assert.equal((await get(h, '/__firesim/open?t=nothing')).status, 410);
  assert.equal((await get(h, '/__firesim/open')).status, 410);
  assert.equal((await get(h, `/__firesim/open?t=${h.token}`)).status, 302);
});

test('O03 without --open the path of the link is not the host\'s', async (t) => {
  const h = await start(t);
  assert.equal((await get(h, '/__firesim/open?t=x')).status, 404);
});

/** The status of a request written by hand. */
const rawStatus = (h, text) =>
  new Promise((resolve, reject) => {
    const socket = tcp({ host: '127.0.0.1', port: h.port });
    let buffer = '';
    socket.on('data', (d) => (buffer += d.toString('latin1')));
    socket.on('error', reject);
    socket.on('close', () => resolve(Number(/^HTTP\/1\.\d (\d+)/.exec(buffer)?.[1] ?? 0)));
    socket.write(text);
    setTimeout(() => socket.destroy(), 1500);
  });

test('H04 HTTP/1.0 with no Host header gets 421, and a Host that is not a host is refused', async (t) => {
  const h = await start(t);
  assert.equal(await rawStatus(h, 'GET /__firesim/host HTTP/1.0\r\n\r\n'), 421);
  // Kestrel refuses a Host with user information itself (400); Node leaves it to the host's check (421).
  assert.equal(await rawStatus(h, 'GET /__firesim/host HTTP/1.1\r\nHost: user@127.0.0.1\r\nConnection: close\r\n\r\n'), HOST === 'cs' ? 400 : 421);
  assert.equal(await rawStatus(h, 'GET /__firesim/host HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n'), 200);
});

test('G02 the log holds at most 20 refusals in a minute', async (t) => {
  const h = await start(t);
  for (let i = 0; i < 25; i++) assert.equal((await get(h, '/__firesim/host', { host: 'attacker.example' })).status, 421);
  await sleep(200);
  assert.equal(h.logs.filter((l) => l.startsWith('refused ')).length, 20);
});
