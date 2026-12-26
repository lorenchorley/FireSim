/**
 * The C# desktop host (Fs.Host.Cli) as a child process, on 127.0.0.1 only and a free port: what the real-host specs talk to.
 * Build it first: `dotnet build ../Fs.Host.Cli -c Release`. The folder it serves holds one line: the screens are not static files.
 */
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { request } from 'node:http';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect } from '@playwright/test';
import WebSocket from 'ws';

export const CODE = 'ABCD2345';
export const NAME = 'FireSim e2e';
const PROGRAM = fileURLToPath(new URL('../Fs.Host.Cli/bin/Release/net11.0/Fs.Host.Cli.dll', import.meta.url));

export interface Host {
  /** `http://127.0.0.1:PORT` (no slash). */
  origin: string;
  port: number;
  /** Everything the host has printed. */
  log(): string;
  /** Stops it the way Ctrl+C does and waits for the process to be gone. */
  stop(): Promise<void>;
  /** Ends it at once (SIGKILL), as a crash or a pulled plug would. */
  kill(): Promise<void>;
}

const hosts = new Set<Host>();

export async function startHost(extra: string[] = [], env: Record<string, string> = {}): Promise<Host> {
  const dist = mkdtempSync(join(tmpdir(), 'firesim-dist-'));
  writeFileSync(join(dist, 'index.html'), '<!doctype html><title>FireSim</title><p>the app</p>');
  const child = spawn('dotnet', [PROGRAM, '--port', '0', '--code', CODE, '--name', NAME, '--dist', dist, ...extra], { stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env, ...env } });
  let text = '';
  let gone = false;
  child.stdout.on('data', (d: Buffer) => (text += d));
  child.stderr.on('data', (d: Buffer) => (text += d));
  const exited = new Promise<void>((resolve) =>
    child.once('exit', () => {
      gone = true;
      rmSync(dist, { recursive: true, force: true });
      resolve();
    }),
  );
  const host: Host = {
    origin: '',
    port: 0,
    log: () => text,
    async stop() {
      if (gone) return;
      child.kill('SIGTERM');
      const ended = await Promise.race([exited.then(() => true), new Promise<boolean>((r) => setTimeout(() => r(false), 10_000))]);
      if (!ended) child.kill('SIGKILL');
      await exited;
    },
    async kill() {
      if (gone) return;
      child.kill('SIGKILL');
      await exited;
    },
  };
  hosts.add(host);
  await expect.poll(() => text.includes('Ctrl+C stops it.') || gone, { timeout: 60_000, message: 'the host banner' }).toBe(true);
  host.port = Number(/http:\/\/127\.0\.0\.1:(\d+)\/#code=/.exec(text)?.[1]);
  if (!host.port) {
    await host.kill();
    throw new Error(`The host printed no address:\n${text}`);
  }
  host.origin = `http://127.0.0.1:${host.port}`;
  return host;
}

export async function stopHosts(): Promise<void> {
  await Promise.all([...hosts].map((h) => h.stop()));
  hosts.clear();
}

/** A port that is free now: nothing listens on it. */
export function freePort(): Promise<number> {
  return new Promise((resolve, reject) => {
    const s = createServer();
    s.once('error', reject);
    s.listen(0, '127.0.0.1', () => {
      const port = (s.address() as { port: number }).port;
      s.close(() => resolve(port));
    });
  });
}

/** What the host answers to `GET /__firesim/host` when asked with this Origin (or none). */
export function ask(host: Host, origin?: string): Promise<{ status: number; acao: string | undefined; body: string }> {
  return new Promise((resolve, reject) => {
    const req = request(`${host.origin}/__firesim/host`, { headers: origin ? { Origin: origin } : {} }, (res) => {
      let body = '';
      res.on('data', (d: Buffer) => (body += d));
      res.on('end', () => resolve({ status: res.statusCode ?? 0, acao: res.headers['access-control-allow-origin'] as string | undefined, body }));
    });
    req.on('error', reject);
    req.end();
  });
}

/** One opening of the engine link with the right code and this Origin: `message welcome`, `http 403` or `closed N`. */
export function handshake(host: Host, origin: string): Promise<string> {
  return new Promise((resolve) => {
    const ws = new WebSocket(`ws://127.0.0.1:${host.port}/__firesim/engine`, { headers: { Origin: origin } });
    ws.on('unexpected-response', (req, res) => {
      resolve(`http ${res.statusCode}`);
      req.destroy();
    });
    ws.on('open', () => ws.send(JSON.stringify({ type: 'hello', protocol: 2, code: CODE })));
    ws.on('message', (d: Buffer) => {
      resolve(`message ${(JSON.parse(d.toString()) as { type?: string }).type}`);
      ws.close();
    });
    ws.on('close', (c) => resolve(`closed ${c}`));
    ws.on('error', () => undefined);
  });
}
