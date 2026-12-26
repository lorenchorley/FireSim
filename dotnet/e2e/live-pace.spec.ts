/** The speed signal of a run that cannot keep up: the first test of e2e/pace.spec.ts, on the 2-D map (nothing in it looks at a picture). */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { animationsDone, armPopupWatch, popups, scenarioDuration, session, setSpeed, watchPopups } from '../../e2e/helpers';
import { APP } from './doors';
import { buildKatoomba } from './liveKit';

const LABEL = 'Simulation is running slower than your playback speed. Show details.';
/** The speed presets of the speed sheet (speedModel.ts), below 3600x. */
const PRESETS = [0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300, 600, 1800];
const BAD = /\b(undefined|NaN|Infinity|null|\[object)\b/;

interface PaceState {
  level: string;
  wanted: number;
  achieved: number | null;
  capacity: number | null;
  waitingShare: number;
}

const pace = (page: Page): Promise<PaceState | null> =>
  page.evaluate(() => {
    const fs = (window as unknown as { __firesim: { session: { state: { get(): { pace: unknown } } } } }).__firesim;
    return (fs.session.state.get().pace ?? null) as never;
  });

/**
 * The Detail profile, and a solver step limit of 2 s so that the engine stays slow whatever the machine: at 10 s steps a quick
 * machine computes the whole 12 h in minutes and the signal ends under the test (a finished run publishes no pace).
 */
async function buildSlow(page: Page): Promise<void> {
  await page.addInitScript(() => localStorage.setItem('firesim.settings', JSON.stringify({ performance: 'quality', pictureQuality: 'low', solverStep: 2 })));
  await buildKatoomba(page, APP, () => page.getByTestId('duration').getByRole('radio', { name: /^12/ }).check({ force: true }));
}

/** The button's hit area: every probe point 21 px from its centre (and the diagonals at 15 px) lands on the button, like scripts/audit-tap-targets.mjs. */
async function hitArea(page: Page, testId: string): Promise<{ w: number; h: number; missed: string[] }> {
  return page.evaluate((id) => {
    const el = document.querySelector(`[data-testid=${id}]`) as HTMLElement;
    const r = el.getBoundingClientRect();
    const cx = r.left + r.width / 2;
    const cy = r.top + r.height / 2;
    const missed: string[] = [];
    for (const [dx, dy] of [[-21, 0], [21, 0], [0, -21], [0, 21], [-15, -15], [15, 15], [-15, 15], [15, -15]] as const) {
      const hit = document.elementFromPoint(cx + dx, cy + dy);
      if (!(hit && (el === hit || el.contains(hit)))) missed.push(`${dx},${dy}`);
    }
    return { w: r.width, h: r.height, missed };
  }, testId);
}

test('real engine, slow tier, played at 3600x: the signal appears after the wait, explains itself on a tap, and "Play at N" clears it', async ({ page }) => {
  test.setTimeout(420_000);
  await watchPopups(page);
  await buildSlow(page);
  await armPopupWatch(page);
  const D = await scenarioDuration(page);
  const btn = page.getByTestId('pace-btn');
  const strip = page.locator('.scrubber');
  await expect(btn).toBeHidden();
  const stripH = (await strip.boundingBox())!.height;
  const trackBefore = (await page.locator('.tl-area').boundingBox())!.width;

  // ── play at 3600x: the engine cannot keep up ──
  await setSpeed(page, 3600);
  const t0 = Date.now();
  await page.getByTestId('play').click();
  await expect(btn).toBeVisible({ timeout: 240_000 });
  const after = (Date.now() - t0) / 1000;
  // Never before the wait the tracker keeps after Play (15 s), and not much later than the wait plus the hold of 6 s once the engine is running.
  expect(after, 'the signal must wait out the 15 s after Play').toBeGreaterThan(14);
  const p = await pace(page);
  expect(p).not.toBeNull();
  expect(p!.level === 'waiting' || p!.level === 'behind').toBe(true);
  expect(p!.wanted).toBe(3600);
  expect((await session(page)).error).toBeNull();

  // ── what it is: a real button, 44 px, the accessible name of the plan, a polite status line, never an alert ──
  await expect(btn).toHaveAttribute('aria-label', LABEL);
  await expect(btn).toHaveAttribute('aria-haspopup', 'dialog');
  await expect(btn).toHaveAttribute('aria-expanded', 'false');
  const hit = await hitArea(page, 'pace-btn');
  expect(hit.w).toBeGreaterThanOrEqual(44);
  expect(hit.h).toBeGreaterThanOrEqual(44);
  expect(hit.missed).toEqual([]);
  expect((await strip.boundingBox())!.height).toBe(stripH); // the strip keeps its height: the camera insets do not jump
  expect((await page.locator('.tl-area').boundingBox())!.width).toBeLessThan(trackBefore); // the track gave the button its column
  const live = page.getByTestId('pace-live');
  await expect(live).toHaveAttribute('role', 'status');
  await expect(live).toHaveAttribute('aria-live', 'polite');
  if ((await pace(page))?.level === 'waiting') await expect(live).toHaveText('Simulation is running slower than your playback speed.');
  // Nothing that could be an alert, a toast or a dialog scrim is on screen (the engine-failure strip is hidden unless the engine failed).
  expect(await page.locator('[role=alert], [role=alertdialog], .toast, .modal-scrim').evaluateAll((els) => els.filter((e) => !e.closest('.error-chip, .sim-error') && !(e as HTMLElement).hidden).length)).toBe(0);
  await expect(page.getByTestId('pace-sheet')).toBeHidden(); // nothing opened by itself

  // ── the sheet: only on a tap ──
  await btn.click();
  const sheet = page.getByTestId('pace-sheet');
  await expect(sheet).toBeVisible();
  await expect(btn).toHaveAttribute('aria-expanded', 'true');
  // The sheet's contents are loaded on the first tap: allow for a loaded machine.
  await expect(page.getByTestId('pace-lead')).toBeVisible({ timeout: 30_000 });
  await expect(sheet.getByRole('heading', { name: 'Running slower than playback' })).toBeVisible();
  const lead = (await page.getByTestId('pace-lead').innerText()).replace(/\s+/g, ' ');
  // The rate is the machine's, so its number is not whole when the machine is slow: `niceSpeed` keeps one decimal below 10× and steps of 0.05 below 1× (a loaded run, two workers
  // and a busy loop, read "computing about 9.5× right now, so playback waits for the simulation almost all the time" where the pattern had `\d+×`).
  expect(lead).toMatch(/^(You asked for 3600× \(1 hour of fire every second\)\. This phone is computing about \d+(\.\d+)?× right now, so playback waits for the simulation (about \d+ seconds? in every 10|almost all the time|now and then)\.|Computing about \d+(\.\d+)?×; you asked for 3600×\. )/);
  await expect(page.getByTestId('pace-result')).toContainText('Does it change the result?');
  await expect(page.getByTestId('pace-result')).toContainText('No. The same choices give the same fire at any speed. It only takes longer to appear.');
  await expect(page.getByTestId('pace-actions')).toBeVisible();
  await expect(page.getByTestId('pace-actions')).toContainText('Pausing stops the simulation too. Playing slower is what lets it keep up.');
  const play = page.getByTestId('pace-play-at');
  await expect(play).toBeVisible();
  await expect(play).toHaveText(/^Play at \d+(\.\d+)?×$/);
  await expect(page.getByTestId('pace-fast')).toHaveText('Use the fast model from here');
  await expect(page.getByTestId('pace-fast-note')).toHaveText('The fire is computed again from the last checkpoint, up to half an hour of fire ago, and comes out a little different.');
  // Sections that need the engine's statistics (EngineInfo.perf) are there when it reports them, with four rows adding up to 100 %.
  if (await page.getByTestId('pace-time').isVisible()) {
    const rows = await page.locator('[data-testid^=pace-time-] .meter-value').allInnerTexts();
    expect(rows).toHaveLength(4);
    expect(rows.reduce((a, r) => a + Number.parseInt(r, 10), 0)).toBe(100);
  }
  // "All the numbers" is there when the app offers the debug statistics screen.
  if (await page.getByTestId('pace-numbers').count()) await expect(page.getByTestId('pace-numbers')).toContainText('All the numbers');
  await expect(sheet).toContainText('Measured on this phone, over the last 10 seconds.');
  expect(await sheet.innerText()).not.toMatch(BAD);
  // The sheet is inside the screen (once its slide-in has finished), and a screen reader's focus is in it.
  await animationsDone(page);
  const box = (await sheet.boundingBox())!;
  const vp = page.viewportSize()!;
  expect(box.y).toBeGreaterThanOrEqual(0);
  expect(box.y + box.height).toBeLessThanOrEqual(vp.height + 1);
  expect(await sheet.evaluate((el) => el.contains(document.activeElement))).toBe(true);
  // The run keeps going while it is read: nothing paused it.
  expect((await session(page)).playing).toBe(true);
  // Escape closes it and the focus is back on the button.
  await page.keyboard.press('Escape');
  await expect(sheet).toBeHidden();
  await expect(btn).toBeFocused();
  expect((await session(page)).playing).toBe(true);

  // ── "Play at N": the speed changes to a preset below the one asked for, the signal is cleared, the run keeps going ──
  await btn.click();
  await expect(play).toBeVisible();
  await expect(play).toHaveText(/^Play at \d+(\.\d+)?×$/);
  await play.click();
  await expect(sheet).toBeHidden();
  // (The sheet refreshes about once a second, so the number may have moved between a read and the tap: any preset below 3600 is right.)
  await expect.poll(async () => (await session(page)).speed).toBeLessThan(3600);
  expect(PRESETS).toContain((await session(page)).speed);
  await expect(btn).toBeHidden({ timeout: 5000 }); // a change of speed drops the reading; judged afresh after the wait
  await expect.poll(async () => (await pace(page))?.level ?? null, { timeout: 5000 }).not.toBe('waiting');
  expect((await session(page)).playing).toBe(true);
  expect((await session(page)).error).toBeNull();
  expect(D).toBe(12 * 3600);

  // ── through all of it: no pop-up, no alert, no toast ──
  expect(await popups(page)).toEqual([]);
});
