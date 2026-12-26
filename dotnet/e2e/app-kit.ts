// What app.spec.ts, app-edits.spec.ts and app-jumps.spec.ts share: the escarpment fire on the real engine.
import type { Page } from '@playwright/test';
import { expect } from '../../e2e/fixtures';
import { mkdirSync } from 'node:fs';
import { acceptNotice, armPopupWatch, expectStillPlaying, pickTool, scenarioDuration, session, settledAt, setSpeed, watchPopups, popups, type SessionView } from '../../e2e/helpers';

export const SHOTS = process.env.FS_SHOTS ?? 'test-results/app-shots';
mkdirSync(SHOTS, { recursive: true });

/** The escarpment ignition of the headless validation (src/sim/validation.test.ts): 688 m, 23° slope. */
export const ESCARPMENT: [number, number] = [-2170, 900];

/**
 * Play until the view time reaches `t` (s). Play is pressed once (when it is not already playing); after that the run must
 * keep going by itself - no card, however dangerous, may stop it - so a stop before `t` fails the test.
 */
export async function playUntil(page: Page, t: number, duration: number, timeoutMs = 150_000): Promise<SessionView> {
  if (!(await session(page)).playing) {
    await page.getByTestId('play').click();
    await expect.poll(async () => (await session(page)).playing).toBe(true); // (the hook follows the click by a round trip)
  }
  const end = Date.now() + timeoutMs;
  for (;;) {
    const s = await expectStillPlaying(page, duration);
    // Here the clock and the fire's snapshot reach the page in two messages, and the snapshot can trail the clock (up to 60 s of
    // fire time seen; 0 in the TypeScript application). Take the sample when both have reached the time, in one reading.
    if (s.viewTime >= t) {
      const shown = await page.evaluate(() => {
        const snap = (window as unknown as { __firesim: { session: { state: { get(): { snapshot: { time: number; stats: { burntAreaHa: number } } | null } } } } }).__firesim.session.state.get().snapshot;
        return snap ? { time: snap.time, area: snap.stats.burntAreaHa } : null;
      });
      if (shown && shown.time >= t) return { ...s, area: shown.area };
    }
    if (Date.now() > end) throw new Error(`timed out at view time ${s.viewTime} s (head ${s.headTime} s)`);
    await page.waitForTimeout(500);
  }
}

export async function pause(page: Page): Promise<void> {
  if ((await session(page)).playing) await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).playing).toBe(false);
}

export async function shot(page: Page, name: string): Promise<void> {
  // Let the camera flight, the sheet and the panel animations settle.
  await page.waitForTimeout(1600);
  await page.screenshot({ path: `${SHOTS}/${name}.png` });
}

export async function flyTo(page: Page, x: number, y: number, distance: number): Promise<void> {
  await page.evaluate(([px, py, d]) => (window as unknown as { __firesim: { view: { flyTo(x: number, y: number, d: number): void } } }).__firesim.view.flyTo(px, py, d), [x, y, distance] as const);
  await settledAt(page, x, y);
}

/**
 * The demo built and the fire marked on the escarpment, for the specs of the end of the run. The 3-D picture is not drawn there
 * (app.spec.ts and the gesture specs look at it): drawn by software it takes most of the time, and these steps are about the run.
 * Returns the scenario's duration and the list the end of the spec must find empty.
 */
export async function escarpmentRun(page: Page): Promise<{ D: number; done: () => Promise<void> }> {
  const errors: string[] = [];
  const fallbacks: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => {
    if (m.type() === 'error') errors.push(m.text());
    if (m.type() === 'warning' && /using the mock|2-D map instead|imagery load failed/.test(m.text())) fallbacks.push(m.text());
  });
  await watchPopups(page);
  await page.goto('/?debug=1');
  await acceptNotice(page);
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
  await page.getByTestId('preset-hot-nw-sw-change').click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
  await page.waitForFunction(() => { const f = (window as unknown as { __firesim?: { view?: unknown; scenario?: unknown; session?: unknown } }).__firesim; return !!(f?.view && f.scenario && f.session); }, undefined, { timeout: 60_000 });
  await armPopupWatch(page);
  const D = await scenarioDuration(page);
  await page.evaluate(() => {
    const v = (window as unknown as { __firesim: { view: { renderer: { render(s: unknown, c: { updateMatrixWorld(): void }): void } } } }).__firesim.view;
    v.renderer.render = (_s, c) => c.updateMatrixWorld();
  });
  await pickTool(page, 'fire');
  await flyTo(page, ESCARPMENT[0], ESCARPMENT[1], 2500);
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await expect(page.getByTestId('fire-panel')).toContainText('Marked');
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await setSpeed(page, Infinity);
  return {
    D,
    done: async () => {
      // Nothing popped up over the simulation, and no error was written.
      expect(await popups(page)).toEqual([]);
      expect(fallbacks).toEqual([]);
      expect(errors).toEqual([]);
    },
  };
}
