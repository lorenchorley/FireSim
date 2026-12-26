/**
 * The REAL C# desktop host in a REAL browser (e2e/host-browser.spec.ts), on 127.0.0.1: what the owner's flags let a page do, and
 * the one-use link of --open.
 *
 * Not carried over: the pages on an attacker's name that is pointed at this computer (DNS rebinding, four of that group's five cases): attack cases.
 * The fifth, the positive one (a name given with --allow-host), is here.
 *
 * The browser flags are those of the TypeScript spec: the test serves the page's document itself, which Chromium then classes as
 * public and keeps from a loopback address; and no proxy, so the names below reach this computer.
 */
import { chmodSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { chromium, expect, test, type Browser } from '@playwright/test';
import { CODE, startHost, stopHosts } from './realHost';

const APP_HOST = 'app.example';
const OTHER_APP_HOST = 'other.example';
const OWN_NAME = 'studio.example';
const PAGE_PORT = 5555;

let browser: Browser;
let work: string;

test.beforeAll(async () => {
  work = mkdtempSync(join(tmpdir(), 'firesim-open-'));
  browser = await chromium.launch({
    executablePath: process.env.PW_CHROMIUM,
    args: ['--no-proxy-server', '--disable-features=LocalNetworkAccessChecks', `--host-resolver-rules=MAP ${APP_HOST} 127.0.0.1, MAP ${OTHER_APP_HOST} 127.0.0.1, MAP ${OWN_NAME} 127.0.0.1`],
  });
});

test.afterAll(async () => {
  await browser?.close();
  await stopHosts();
  rmSync(work, { recursive: true, force: true });
});

type Reading = { fetchStatus: number; fetchBody: string; ws: 'open' | 'welcome' | 'not open'; wsCloseCode: number | null };

/** What a script of a page does at the host at `target`: read /__firesim/host, then open the engine link with the code. */
const script = async ({ target, code }: { target: string; code: string }): Promise<Reading> => {
  const reading: Reading = { fetchStatus: 0, fetchBody: '', ws: 'not open', wsCloseCode: null };
  try {
    const r = await fetch(`http://${target}/__firesim/host`, { cache: 'no-store' });
    reading.fetchStatus = r.status;
    reading.fetchBody = await r.text();
  } catch {
    reading.fetchStatus = -1; // the browser did not let the page read the answer (CORS)
  }
  await new Promise<void>((resolve) => {
    const ws = new WebSocket(`ws://${target}/__firesim/engine`);
    const timer = setTimeout(() => {
      ws.close();
      resolve();
    }, 8000);
    ws.onopen = () => {
      reading.ws = 'open';
      ws.send(JSON.stringify({ type: 'hello', protocol: 2, code }));
    };
    ws.onmessage = (ev) => {
      if (typeof ev.data === 'string' && (JSON.parse(ev.data) as { type: string }).type === 'welcome') reading.ws = 'welcome';
      clearTimeout(timer);
      ws.close();
      resolve();
    };
    ws.onclose = (ev) => {
      reading.wsCloseCode = ev.code;
      clearTimeout(timer);
      resolve();
    };
  });
  return reading;
};

/** A page served (by the test) at `origin` that does this at `target`. */
async function fromPage(origin: string, target: string, code = CODE): Promise<Reading> {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    const document = `${origin}/page.html`;
    await page.route(document, (route) => route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>the app</title>' }));
    await page.goto(document);
    return await page.evaluate(script, { target, code });
  } finally {
    await context.close();
  }
}

const FIELDS = { app: 'firesim-desktop-host', protocol: 2, requiresCode: true };

test('a name given with --allow-host works: a page under it reads the three fields and opens the link', async () => {
  const host = await startHost(['--allow-host', OWN_NAME]);
  const r = await fromPage(`http://${OWN_NAME}:${host.port}`, `${OWN_NAME}:${host.port}`);
  expect(r.fetchStatus).toBe(200);
  expect(JSON.parse(r.fetchBody)).toEqual(FIELDS);
  expect(r.ws).toBe('welcome');
});

test('a listed origin reads the three fields across origins and opens the link with the code; another origin does neither', async () => {
  const host = await startHost(['--allow-origin', `http://${APP_HOST}:${PAGE_PORT}`]);
  const listed = await fromPage(`http://${APP_HOST}:${PAGE_PORT}`, `127.0.0.1:${host.port}`);
  expect(listed.fetchStatus).toBe(200);
  expect(JSON.parse(listed.fetchBody)).toEqual(FIELDS);
  expect(listed.ws).toBe('welcome');
  const other = await fromPage(`http://${OTHER_APP_HOST}:${PAGE_PORT}`, `127.0.0.1:${host.port}`);
  expect(other.fetchStatus).toBe(-1);
  expect(other.ws).toBe('not open');
  expect(host.log()).toContain(`Apps may connect from: http://${APP_HOST}:${PAGE_PORT}`);
});

test('without the flag no other origin gets either', async () => {
  const host = await startHost();
  const r = await fromPage(`http://${APP_HOST}:${PAGE_PORT}`, `127.0.0.1:${host.port}`);
  expect(r.fetchStatus).toBe(-1);
  expect(r.ws).toBe('not open');
});

test('a listed origin is still held to the code: a wrong one is refused with 4401 in the same browser', async () => {
  const host = await startHost(['--allow-origin', `http://${APP_HOST}:${PAGE_PORT}`]);
  const r = await fromPage(`http://${APP_HOST}:${PAGE_PORT}`, `127.0.0.1:${host.port}`, 'WRONG234');
  expect(r.ws).toBe('open'); // the handshake is taken (the origin is listed) ...
  expect(r.wsCloseCode).toBe(4401); // ... and the hello is not
});

/**
 * What:  the link of --open in a real browser, used two times.
 * Why:   the pairing code could be read again from a link that others can see.
 * ELI18: The link works one time. The second time, the host refuses it and says why.
 */
test('a browser follows the link of --open to the page with the code once; the second use is refused with a sentence', async () => {
  test.skip(process.platform !== 'linux', 'the stand-in for the system launcher is an xdg-open script');
  // The host starts the system's launcher with the link: here a script of the test's, first on its PATH, writes it down.
  const opened = join(work, 'opened.txt');
  const launcher = join(work, 'xdg-open');
  writeFileSync(launcher, `#!/bin/sh\nprintf '%s\\n' "$1" > "$FS_OPENED"\n`);
  chmodSync(launcher, 0o755);
  const host = await startHost(['--open'], { PATH: `${work}:${process.env.PATH}`, FS_OPENED: opened });
  const written = (): string => {
    try {
      return readFileSync(opened, 'utf8');
    } catch {
      return '';
    }
  };
  await expect.poll(() => written().endsWith('\n'), { message: 'the launcher to be started', timeout: 10_000 }).toBe(true);
  const link = written().trim();
  expect(link).toMatch(new RegExp(`^http://127\\.0\\.0\\.1:${host.port}/__firesim/open\\?t=[0-9a-f]{64}$`));
  expect(link).not.toContain(CODE);
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    const first = await page.goto(link);
    expect(first?.status()).toBe(200);
    expect(page.url()).toBe(`http://127.0.0.1:${host.port}/#code=${CODE}`);
    expect(await page.title()).toBe('FireSim');
    const second = await page.goto(link);
    expect(second?.status()).toBe(410);
    expect(await page.locator('body').innerText()).toContain('This link was used already or has run out.');
    expect(page.url()).not.toContain(CODE);
  } finally {
    await context.close();
  }
});
