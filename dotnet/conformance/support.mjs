// The conformance run's tools: start either host with the options of one test, and speak to it as a page (the `ws`
// package) or byte by byte (a socket). HOST=node|cs says which host.
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { request as httpRequest } from 'node:http';
import { connect as tcp } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { pathToFileURL } from 'node:url';
import { WebSocket } from 'ws';
import { OUT, ROOT } from './build.mjs';

export const HOST = process.env.HOST === 'cs' ? 'cs' : 'node';
export const CODE = 'ABCD2345';
export const codec = await import(pathToFileURL(join(OUT, 'codec.mjs')).href);

const dll = (project, name) => join(ROOT, `dotnet/${project}/bin/Release/net11.0/${name}.dll`);
export const cliCommand = (dist) => (HOST === 'cs' ? ['dotnet', dll('Fs.Host.Cli', 'Fs.Host.Cli'), '--dist', dist] : [process.execPath, join(ROOT, 'dotnet/conformance/node-cli.mjs'), dist]);
const launcher = (host) => (host === 'cs' ? ['dotnet', dll('conformance/Launcher', 'Conformance.Launcher')] : [process.execPath, join(ROOT, 'dotnet/conformance/node-host.mjs')]);

/** A built app: a few files of each kind, a dot file, and a link that leads out of the folder. */
export function makeDist() {
  const base = mkdtempSync(join(tmpdir(), 'conf-'));
  const dist = join(base, 'dist');
  mkdirSync(join(dist, 'assets'), { recursive: true });
  mkdirSync(join(dist, 'sub'));
  mkdirSync(join(dist, 'empty'));
  writeFileSync(join(base, 'secret.txt'), 'outside');
  writeFileSync(join(dist, 'index.html'), '<!doctype html><title>app</title>');
  writeFileSync(join(dist, 'assets/app-1a2b.js'), 'export const a = 1;\n');
  writeFileSync(join(dist, 'data.json'), '{"a":1}');
  writeFileSync(join(dist, 'a b.txt'), 'space');
  writeFileSync(join(dist, '.secret'), 'dot');
  writeFileSync(join(dist, 'sub/index.html'), '<p>sub</p>');
  try {
    symlinkSync(join(base, 'secret.txt'), join(dist, 'out.txt'));
    symlinkSync(base, join(dist, 'up'), 'junction');
  } catch {
    /* a system without links: the two link tests say so */
  }
  return { base, dist, remove: () => rmSync(base, { recursive: true, force: true }) };
}

export function waitFor(test, what, ms = 8000) {
  return new Promise((resolve, reject) => {
    const end = Date.now() + ms;
    const look = () => {
      const v = test();
      if (v) resolve(v);
      else if (Date.now() > end) reject(new Error(`no ${what} within ${ms} ms`));
      else setTimeout(look, 10);
    };
    look();
  });
}

export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** A host of its own for one test; it is stopped and its folder removed when the test ends. */
export async function start(t, options = {}, which = HOST) {
  const app = makeDist();
  const all = { distDir: app.dist, code: CODE, name: 'conformance', maxSessions: 2, allowedHosts: ['desk-pc', 'desk-pc.local'], port: 0, bind: '127.0.0.1', ...options };
  const [command, ...args] = launcher(which);
  const child = spawn(command, [...args, JSON.stringify(all)], { stdio: ['pipe', 'pipe', 'pipe'] });
  const h = { logs: [], errors: '', app, child, port: 0, token: undefined, peers: [] };
  let ready;
  createInterface({ input: child.stdout }).on('line', (line) => {
    if (line.startsWith('READY ')) ready = JSON.parse(line.slice(6));
    else if (line.startsWith('LOG ')) h.logs.push(line.slice(4));
  });
  child.stderr.on('data', (d) => (h.errors += d));
  h.exited = new Promise((r) => child.on('exit', r));
  h.log = (pattern, ms) => waitFor(() => h.logs.find((l) => (typeof pattern === 'string' ? l.includes(pattern) : pattern.test(l))), `log line ${pattern} in ${JSON.stringify(h.logs)}`, ms);
  h.tell = (line) => child.stdin.write(`${line}\n`);
  h.stop = async () => {
    for (const p of h.peers) p.destroy();
    if (child.exitCode === null) {
      h.tell('close');
      const kill = setTimeout(() => child.kill('SIGKILL'), 8000);
      await h.exited;
      clearTimeout(kill);
    }
    app.remove();
  };
  t.after(h.stop);
  await waitFor(() => ready || child.exitCode !== null, 'a host', 20000);
  if (!ready) throw new Error(`the ${which} host did not start: ${h.errors}`);
  h.port = ready.port;
  h.token = ready.token;
  return h;
}

/** One plain HTTP request; `host` is the Host header. */
export function get(h, path, { method = 'GET', headers = {}, host = `127.0.0.1:${h.port}` } = {}) {
  return new Promise((resolve, reject) => {
    const req = httpRequest({ host: '127.0.0.1', port: h.port, path, method, setHost: false, headers: { ...(host === null ? {} : { Host: host }), Connection: 'close', ...headers } }, (res) => {
      const parts = [];
      res.on('data', (d) => parts.push(d));
      res.on('end', () => resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(parts).toString() }));
    });
    req.on('error', reject);
    req.end();
  });
}

/** A page's WebSocket. `next()` is the next message, `closed` the close code and reason. */
export function connect(h, { origin, localAddress, path = '/__firesim/engine', protocols, headers } = {}) {
  const ws = new WebSocket(`ws://127.0.0.1:${h.port}${path}`, protocols, { ...(origin === undefined ? {} : { origin }), localAddress, headers });
  const queue = [];
  const waiting = [];
  const p = { ws, pings: 0, code: undefined };
  ws.on('message', (data, binary) => {
    const m = { data, binary };
    const w = waiting.shift();
    if (w) w(m);
    else queue.push(m);
  });
  ws.on('ping', () => p.pings++);
  ws.on('error', () => undefined);
  p.open = new Promise((resolve, reject) => {
    ws.once('open', resolve);
    ws.once('unexpected-response', (req, res) => {
      req.destroy();
      reject(Object.assign(new Error(`HTTP ${res.statusCode}`), { status: res.statusCode }));
    });
    ws.once('error', reject);
  });
  p.open.catch(() => undefined);
  p.closed = new Promise((resolve) => ws.on('close', (code, reason) => resolve({ code, reason: reason.toString() })));
  p.next = (ms = 8000) =>
    queue.length
      ? Promise.resolve(queue.shift())
      : new Promise((resolve, reject) => {
          const timer = setTimeout(() => reject(new Error('no message')), ms);
          waiting.push((m) => {
            clearTimeout(timer);
            resolve(m);
          });
        });
  p.text = async () => JSON.parse((await p.next()).data.toString());
  p.message = async () => codec.decodeMessage(new Uint8Array((await p.next()).data));
  p.send = (value) => ws.send(value);
  p.command = (message) => ws.send(codec.encodeMessage(message));
  p.hello = (over = {}) => ws.send(JSON.stringify({ type: 'hello', protocol: 2, code: CODE, ...over }));
  p.destroy = () => ws.terminate();
  h.peers.push(p);
  return p;
}

/** Connected, said hello, welcomed. */
export async function session(h, options) {
  const p = connect(h, options);
  await p.open;
  p.hello();
  p.welcome = await p.text();
  return p;
}

/** A client frame as bytes. `declared`: the length the header says, when it is not the payload's. */
export function wsFrame(opcode, payload = Buffer.alloc(0), { fin = true, masked = true, rsv = 0, declared = payload.length } = {}) {
  const extended = declared < 126 ? 0 : declared < 65536 ? 2 : 8;
  const head = Buffer.alloc(2 + extended + (masked ? 4 : 0));
  head[0] = (fin ? 0x80 : 0) | (rsv << 4) | opcode;
  head[1] = (masked ? 0x80 : 0) | (extended === 0 ? declared : extended === 2 ? 126 : 127);
  if (extended === 2) head.writeUInt16BE(declared, 2);
  if (extended === 8) head.writeBigUInt64BE(BigInt(declared), 2);
  if (!masked) return Buffer.concat([head, payload]);
  const key = randomBytes(4);
  key.copy(head, head.length - 4);
  const body = Buffer.from(payload);
  for (let i = 0; i < body.length; i++) body[i] ^= key[i & 3];
  return Buffer.concat([head, body]);
}

/** A handshake written by hand: the status and headers of the answer, then the frames that come. A header of null is left out. */
export function raw(h, { path = '/__firesim/engine', method = 'GET', headers = {}, localAddress } = {}) {
  const socket = tcp({ host: '127.0.0.1', port: h.port, ...(localAddress ? { localAddress } : {}) });
  const all = { Host: `127.0.0.1:${h.port}`, Upgrade: 'websocket', Connection: 'Upgrade', 'Sec-WebSocket-Version': '13', 'Sec-WebSocket-Key': randomBytes(16).toString('base64'), ...headers };
  const r = { socket, status: 0, headers: {}, frames: [], ended: false };
  let buffer = Buffer.alloc(0);
  const parse = () => {
    while (buffer.length >= 2) {
      let length = buffer[1] & 127;
      let at = 2;
      if (length === 126) {
        if (buffer.length < 4) return;
        length = buffer.readUInt16BE(2);
        at = 4;
      } else if (length === 127) {
        if (buffer.length < 10) return;
        length = Number(buffer.readBigUInt64BE(2));
        at = 10;
      }
      if (buffer.length < at + length) return;
      r.frames.push({ opcode: buffer[0] & 15, payload: buffer.subarray(at, at + length) });
      buffer = buffer.subarray(at + length);
    }
  };
  socket.on('data', (d) => {
    buffer = Buffer.concat([buffer, d]);
    if (!r.status) {
      const end = buffer.indexOf('\r\n\r\n');
      if (end < 0) return;
      const [first, ...lines] = buffer.subarray(0, end).toString().split('\r\n');
      r.status = Number(first.split(' ')[1]);
      for (const l of lines) r.headers[l.slice(0, l.indexOf(':')).toLowerCase()] = l.slice(l.indexOf(':') + 1).trim();
      buffer = buffer.subarray(end + 4);
    }
    if (r.status === 101) parse();
  });
  socket.on('error', () => undefined);
  r.closed = new Promise((resolve) => socket.on('close', () => ((r.ended = true), resolve())));
  r.answered = waitFor(() => r.status || r.ended, 'an answer');
  socket.write(`${method} ${path} HTTP/1.1\r\n${Object.entries(all).filter(([, v]) => v !== null).map(([k, v]) => `${k}: ${v}\r\n`).join('')}\r\n`);
  r.write = (bytes) => socket.write(bytes);
  r.frame = (opcode, ms) => waitFor(() => r.frames.find((f) => f.opcode === opcode), `frame ${opcode}`, ms);
  r.closeCode = async (ms) => (await r.frame(8, ms)).payload.readUInt16BE(0);
  r.hello = async () => {
    await r.answered;
    r.write(wsFrame(1, Buffer.from(JSON.stringify({ type: 'hello', protocol: 2, code: CODE }))));
    await r.frame(1);
  };
  r.destroy = () => socket.destroy();
  h.peers.push(r);
  return r;
}
