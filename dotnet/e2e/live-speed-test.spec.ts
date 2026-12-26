/**
 * The speed test from Setup and over a real run: e2e/speed-test.spec.ts. In .NET the test runs in the host and not in a web worker,
 * so nothing here counts workers. The snapshots stay in the host too: the fingerprint is that of the pictures the page receives.
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice, armPopupWatch, popups, scenarioDuration, session, setSpeed, watchPopups } from '../../e2e/helpers';
import { APP } from './doors';
import { buildKatoomba, markFire } from './liveKit';

const BAD = /\b(undefined|NaN|Infinity|null)\b|\[object/;
const screen = (page: Page) => page.getByTestId('debug-stats');
const button = (page: Page) => page.getByTestId('speed-test');
const status = (page: Page) => page.getByTestId('speed-test-status');
const row = (page: Page) => page.locator('[data-testid=debug-group-canDo-body] [data-row=speed-test] .mc-fact-value');
const norm = (s: string): string => s.replace(/[   ]/g, ' ').replace(/\s+/g, ' ').trim();

async function openFromSetup(page: Page): Promise<void> {
  await page.goto(`/?${APP}`);
  await acceptNotice(page);
  await page.getByTestId('site-katoomba').click();
  const open = page.getByTestId('setup-debug-stats');
  await open.scrollIntoViewIfNeeded();
  await open.click();
  await expect(screen(page)).toBeVisible();
  await openGroup(page);
}

/** Open "What this phone can do" and bring the button into view. */
async function openGroup(page: Page): Promise<void> {
  const toggle = page.getByTestId('debug-group-canDo');
  if ((await toggle.getAttribute('aria-expanded')) !== 'true') await toggle.click();
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await button(page).scrollIntoViewIfNeeded();
}

/** The repo's tap rule on one button (scripts/audit-tap-targets.mjs): the eight points round its centre, 21 px out and 15 px out, all land on it. */
async function missedProbes(page: Page, testId: string): Promise<number> {
  return page.evaluate((id) => {
    const el = document.querySelector(`[data-testid="${id}"]`) as HTMLElement;
    el.scrollIntoView({ block: 'center' });
    const r = el.getBoundingClientRect();
    const cx = r.left + r.width / 2;
    const cy = r.top + r.height / 2;
    const probes = [[-21, 0], [21, 0], [0, -21], [0, 21], [-15, -15], [15, 15], [-15, 15], [15, -15]];
    return probes.filter(([dx, dy]) => {
      const hit = document.elementFromPoint(cx + dx!, cy + dy!);
      return !(hit && (el === hit || el.contains(hit)));
    }).length;
  }, testId);
}

test('from Setup: about two seconds off the screen\'s thread, both numbers with their ratio to the build machine, the same in the copied text, nothing pops up', async ({ page }) => {
  test.setTimeout(180_000);
  const external: string[] = [];
  page.on('request', (r) => {
    if (!r.url().startsWith('http://127.0.0.1') && !r.url().startsWith('data:') && !r.url().startsWith('blob:')) external.push(r.url());
  });
  await watchPopups(page);
  await openFromSetup(page);
  await armPopupWatch(page);

  // Before the first press: the words, an enabled button, nothing in the status line.
  await expect(row(page)).toHaveText('Not run yet. Takes about 2 seconds.');
  await expect(button(page)).toBeEnabled();
  await expect(button(page)).toHaveText('Run the speed test');
  await expect(status(page)).toHaveAttribute('aria-live', 'polite');
  await expect(status(page)).toHaveText('');
  expect(await page.locator('[role=alert]').count(), 'no role=alert anywhere').toBe(0);
  // A standard button: 40 px drawn, a 44 x 44 hit area (the eight probes of the repo's tap audit land on it).
  expect((await button(page).boundingBox())!.height).toBeGreaterThanOrEqual(40);
  expect(await missedProbes(page, 'speed-test'), 'a 44 x 44 px hit area').toBe(0);

  // The press: busy and off for about two seconds, then a result.
  const t0 = Date.now();
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await expect(button(page)).toBeDisabled();
  await expect(button(page)).toHaveAttribute('aria-busy', 'true');
  await expect(row(page)).toHaveText('Testing, about 2 seconds.');
  await expect(status(page)).toContainText('Done', { timeout: 60_000 });
  const took = Date.now() - t0;
  expect(took, `the test took ${took} ms: about two seconds`).toBeGreaterThan(1800);
  expect(took, `the test took ${took} ms`).toBeLessThan(30_000);
  await expect(button(page)).toBeEnabled();
  await expect(button(page)).toHaveAttribute('aria-busy', 'false');

  // The row: both kernels, each against the build machine, the version and a clock time, and what the number is not.
  const result = norm(await row(page).innerText());
  expect(result).toMatch(/^Air kernel [\d.]+ million cell updates a second \((about [\d.]+ times (slower|faster) than the build machine|about as fast as the build machine)\)\./);
  expect(result).toMatch(/Memory copy [\d.]+ GB a second \(about /);
  expect(result).toMatch(/Test version 1, \d\d:\d\d\./);
  expect(result).toContain('does not predict a run');
  expect(result).not.toMatch(BAD);
  expect(result).not.toMatch(/[\u2013\u2014]/);
  expect(norm(await status(page).innerText())).toMatch(/^Done: (about [\d.]+ times (slower|faster) than the build machine|about as fast as the build machine) on the air kernel\.$/);

  // A second press works (two runs are what the words ask for), and the copied text carries the row.
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await expect(status(page)).toContainText('Done', { timeout: 60_000 });
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.getByTestId('debug-stats-copy').click();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Copied');
  const clip = await page.evaluate(() => navigator.clipboard.readText());
  expect(clip).toMatch(/\n {2}Speed test: Air kernel [\d.]+ million cell updates a second \(about /);
  expect(clip).toContain('== What this phone can do ==');
  expect(clip).not.toMatch(BAD);

  expect(await popups(page), 'nothing pops up by itself').toEqual([]);
  expect(await page.locator('[role=alert]').count()).toBe(0);
  expect(external, 'no network call (a request to another origin; the page\'s one question to its own origin, whether a desktop host serves it, stays on it)').toEqual([]);
});

/** Katoomba on the fast tier with the shortest run (1 h), and a fire at the crosshair. */
async function buildFast1h(page: Page): Promise<void> {
  await buildKatoomba(page, APP, async () => {
    await page.getByTestId('detail').getByRole('radio', { name: /Fast/ }).check({ force: true });
    await page.getByTestId('duration').getByRole('radio', { name: /^1 h/ }).check({ force: true });
  });
  await page.waitForTimeout(2500); // the camera finishes its fly-in: the crosshair marks the same spot every time
  await markFire(page);
}

async function openStatsFromMenu(page: Page): Promise<void> {
  await page.getByTestId('menu').click();
  await page.getByTestId('menu-debug-stats').click();
  await expect(screen(page)).toBeVisible({ timeout: 30_000 });
  await openGroup(page);
}

test('while a run plays or the engine computes the button is off with its reason, and it is on again once the run is paused and the engine has caught up', async ({ page }) => {
  test.setTimeout(420_000);
  await watchPopups(page);
  await buildFast1h(page);
  await armPopupWatch(page);

  await setSpeed(page, 60);
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).playing).toBe(true);
  await expect.poll(async () => (await session(page)).viewTime, { timeout: 120_000 }).toBeGreaterThan(120);

  // Playing: off, and the status line says why.
  await openStatsFromMenu(page);
  await expect(button(page)).toBeDisabled();
  await expect(status(page)).toHaveText('Pause first so the test is fair.');
  await expect(row(page)).toHaveText('Not run yet. Takes about 2 seconds.');
  await button(page).click({ force: true }); // (a press on a disabled button does nothing)
  await expect(status(page)).toHaveText('Pause first so the test is fair.');
  await page.keyboard.press('Escape');
  await expect(screen(page)).toHaveCount(0);
  expect((await session(page)).playing, 'looking at it never paused the run').toBe(true);

  // Paused: the first reason is gone. While the worker is still computing ahead the status gives its own reason; once it has caught up the button is on.
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).playing).toBe(false);
  await openStatsFromMenu(page);
  await expect(status(page)).not.toHaveText('Pause first so the test is fair.');
  await expect(button(page)).toBeEnabled({ timeout: 240_000 });
  await expect(status(page)).toHaveText('');

  // Paused and caught up: it runs.
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await expect(status(page)).toContainText('Done', { timeout: 60_000 });
  await expect(row(page)).toContainText('Air kernel');
  expect((await session(page)).playing, 'the test never started the run').toBe(false);
  expect(await popups(page), 'nothing pops up by itself').toEqual([]);
});

/** FNV-1a over the bytes of every typed array and the JSON of the rest (the engine's snapshotHash, in the page; as e2e/robustness.spec.ts). */
const HASH_SOURCE = `(() => {
  function fnv(h, bytes) { for (let i = 0; i < bytes.length; i++) { h ^= bytes[i]; h = Math.imul(h, 16777619) >>> 0; } return h; }
  function hv(h, v, skip, path) {
    if (ArrayBuffer.isView(v)) return fnv(h, new Uint8Array(v.buffer, v.byteOffset, v.byteLength));
    if (v === null || typeof v !== 'object') return fnv(h, new TextEncoder().encode(path + '=' + (typeof v === 'number' ? (Object.is(v, -0) ? '-0' : String(v)) : JSON.stringify(v)) + ';'));
    if (Array.isArray(v)) { v.forEach((x, i) => (h = hv(h, x, skip, path + '[' + i + ']'))); return h; }
    for (const k of Object.keys(v).sort()) { const p = path ? path + '.' + k : k; if (skip.has(p)) continue; h = hv(h, v[k], skip, p); }
    return h;
  }
  return (s) => {
    // 'insights': the engine drops a picture that comes too soon after the last one and hands its cards to the next (simulation.ts), so which
    // picture carries a card is a matter of the wall clock. The cards of the whole run are compared instead.
    const skip = new Set(['stats.msPerSimMinute', 'engine', 'layers.landing', 'insights']);
    return { all: hv(0x811c9dc5, s, skip, ''), arrival: hv(0x811c9dc5, s.fire.arrivalTime, new Set(), ''), burntHa: s.stats.burntAreaHa, spots: s.stats.spotFires };
  };
})()`;

interface Fingerprint {
  tier: string;
  /**
   * The cards of the run: time, severity and title, without a card that repeats an earlier title within 30 minutes. A card that comes back
   * more severe is kept by the session only when a picture came between the two (session.ts, `fresh`), which the wall clock decides.
   */
  cards: string[];
  at: Record<string, { all: number; arrival: number; burntHa: number; spots: number }>;
}

async function fingerprint(page: Page, times: number[]): Promise<Fingerprint> {
  const at: Fingerprint['at'] = {};
  let tier = '?';
  for (const t of times) {
    await page.evaluate((to) => (window as unknown as { __firesim: { session: { seek(t: number): void } } }).__firesim.session.seek(to), t);
    await expect.poll(() => page.evaluate(() => (window as unknown as { __firesim: { snapshot: { time: number } } }).__firesim.snapshot.time)).toBe(t);
    const one = await page.evaluate((src) => {
      // eslint-disable-next-line no-eval
      const hash = (0, eval)(src) as (s: unknown) => { all: number; arrival: number; burntHa: number; spots: number };
      const s = (window as unknown as { __firesim: { snapshot: { engine: { tier: string } } } }).__firesim.snapshot;
      return { tier: s.engine.tier, hash: hash(s) };
    }, HASH_SOURCE);
    at[String(t)] = one.hash;
    tier = one.tier;
  }
  const cards = await page.evaluate(() => {
    type Card = { time: number; severity: string; title: string };
    const s = (window as unknown as { __firesim: { session: { state: { get(): { insights: Card[] } } } } }).__firesim.session.state.get();
    const last = new Map<string, number>();
    const first = [...s.insights].sort((a, b) => a.time - b.time).filter((i) => {
      const before = last.get(i.title);
      if (before !== undefined && i.time - before < 1800) return false;
      last.set(i.title, i.time);
      return true;
    });
    return first.map((i) => `${i.time} ${i.severity} ${i.title}`).sort();
  });
  return { tier, cards, at };
}

/** One run: build, play at 600 x to 10 minutes, pause, (optionally run the speed test), play on at Max to the end, and fingerprint the history. */
async function runAndFingerprint(page: Page, withTest: boolean): Promise<Fingerprint> {
  await buildFast1h(page);
  const D = await scenarioDuration(page);
  expect(D).toBe(3600);
  await setSpeed(page, 600);
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).viewTime, { timeout: 180_000 }).toBeGreaterThan(600);
  await page.getByTestId('play').click(); // pause
  await expect.poll(async () => (await session(page)).playing).toBe(false);
  if (withTest) {
    await openStatsFromMenu(page);
    await expect(button(page)).toBeEnabled({ timeout: 240_000 }); // the engine has caught up
    await button(page).click();
    await expect(status(page)).toContainText('Done', { timeout: 60_000 });
    await page.keyboard.press('Escape');
    await expect(screen(page)).toHaveCount(0);
  }
  await setSpeed(page, Infinity);
  await page.getByTestId('play').click();
  await expect
    .poll(async () => {
      const s = await session(page);
      return !s.playing && s.seekTarget === null && s.viewTime >= D - 1;
    }, { timeout: 300_000, intervals: [1000] })
    .toBe(true);
  return fingerprint(page, [900, 1800, 2700, 3600]);
}

test('a run paused part way, tested, and played on has exactly the snapshots of a run that was never tested', async ({ page }) => {
  test.setTimeout(900_000);
  const untested = await runAndFingerprint(page, false);
  const tested = await runAndFingerprint(page, true);
  expect(tested.tier).toBe(untested.tier);
  expect(untested.cards.length, 'the run has cards').toBeGreaterThan(0);
  expect(tested.cards).toEqual(untested.cards);
  expect(untested.at['3600']!.burntHa, 'the fire burnt something, so the hashes say something').toBeGreaterThan(0);
  for (const t of Object.keys(untested.at)) {
    const a = untested.at[t]!;
    const b = tested.at[t]!;
    expect(b.arrival, `arrival raster at ${t} s`).toBe(a.arrival);
    expect(b.burntHa, `burnt area at ${t} s`).toBe(a.burntHa);
    expect(b.spots, `spot fires at ${t} s`).toBe(a.spots);
    expect(b.all, `every other part of the snapshot at ${t} s`).toBe(a.all);
  }
});
