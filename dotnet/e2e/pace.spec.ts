/**
 * The debug-hook tests of e2e/pace.spec.ts (the speed signal of the timeline and its sheet), run against the .NET screens with
 * the demo engine. The test that needs the real engine on the slow tier is left out until the engine is ported.
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice, animationsDone, armPopupWatch, popups, session, watchPopups } from '../../e2e/helpers';

const BAD = /\b(undefined|NaN|Infinity|null|\[object)\b/;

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

for (const [w, h, name] of [[412, 915, 'portrait'], [844, 390, 'landscape']] as const) {
  test(`debug hook, ${name} (${w}x${h}): each level, the hit area, the strip, the sheet, Escape, an outside tap and the focus`, async ({ page }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: w, height: h });
    await watchPopups(page);
    await page.goto('/?mock=1&debug=1');
    await acceptNotice(page);
    await page.getByTestId('site-katoomba').click();
    await page.getByTestId('build').click();
    await expect(page.getByTestId('sim')).toBeVisible({ timeout: 120_000 });
    await armPopupWatch(page);
    // The test hook is published once the map is made, a moment after the screen shows.
    await page.waitForFunction(() => {
      const fs = (window as unknown as { __firesim?: { session?: unknown; scenario?: unknown } }).__firesim;
      return !!fs?.session && !!fs.scenario;
    });
    // Park the clock at 40 % of the run, so the thumb is mid-track (at the very start the run under the rail has no length).
    await page.evaluate(() => {
      const fs = (window as unknown as { __firesim: { session: { seek(t: number): void }; scenario: { duration: number } } }).__firesim;
      fs.session.seek(fs.scenario.duration * 0.4);
    });
    await expect.poll(async () => (await session(page)).seekTarget, { timeout: 60_000 }).toBeNull();
    const force = (level: string | null): Promise<void> =>
      page.evaluate((l) => (window as unknown as { __firesim: { session: { debugForcePace(l: string | null): void } } }).__firesim.session.debugForcePace(l), level);
    const btn = page.getByTestId('pace-btn');
    const strip = page.locator('.scrubber');
    const sheet = page.getByTestId('pace-sheet');
    await expect(btn).toBeHidden();
    const stripH = (await strip.boundingBox())!.height;
    expect(stripH).toBe(64);

    for (const level of ['behind', 'waiting'] as const) {
      await force(level);
      await expect(btn).toBeVisible();
      await expect(strip).toHaveAttribute('data-pace', level);
      if (level === 'waiting') await expect(page.locator('.tl-pace-run')).toBeVisible();
      else await expect(page.locator('.tl-pace-run')).toBeHidden();
      expect((await strip.boundingBox())!.height).toBe(stripH);
      const hit = await hitArea(page, 'pace-btn');
      expect(hit).toMatchObject({ w: 44, h: 44, missed: [] });
      // The thumb and the run end together, and the run is 44 px long (or as long as the track before it).
      if (level === 'waiting') {
        const run = (await page.locator('.tl-pace-run').boundingBox())!;
        const thumb = (await page.locator('.tl-thumb').boundingBox())!;
        expect(run.width).toBeLessThanOrEqual(44.5);
        expect(Math.abs(run.x + run.width - (thumb.x + thumb.width / 2))).toBeLessThanOrEqual(1.5);
      }
    }

    // The sheet on a tap: it fits the screen, reads well, and closes three ways.
    await btn.click();
    await expect(sheet).toBeVisible();
    await expect(page.getByTestId('pace-lead')).toHaveText('You asked for 60× (1 minute of fire every second). This phone is computing about 38× right now, so playback waits for the simulation about 4 seconds in every 10.', { timeout: 30_000 });
    await expect(page.getByTestId('pace-play-at')).toHaveText('Play at 30×');
    await expect(page.getByTestId('pace-fast')).toBeHidden(); // the demo engine has no tiers to switch
    await animationsDone(page);
    const box = (await sheet.boundingBox())!;
    expect(box.y).toBeGreaterThanOrEqual(0);
    expect(box.y + box.height).toBeLessThanOrEqual(h + 1);
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(w + 1);
    // Every control in the sheet has a 44 px hit area.
    for (const id of ['pace-play-at']) expect((await hitArea(page, id)).missed).toEqual([]);
    expect(await sheet.innerText()).not.toMatch(BAD);
    // No horizontal overflow anywhere.
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await page.keyboard.press('Escape');
    await expect(sheet).toBeHidden();
    await expect(btn).toBeFocused();

    // An outside tap closes it too (the tap does not reach the map).
    await btn.click();
    await expect(sheet).toBeVisible();
    await animationsDone(page); // measure the sheet where it comes to rest, not on its way up
    // Beside the sheet on a wide screen, above it on a tall one: on the scrim, below the top bar.
    await page.mouse.click(10, Math.max(150, (await sheet.boundingBox())!.y - 20));
    await expect(sheet).toBeHidden();
    // The close button.
    await btn.click();
    await sheet.getByRole('button', { name: 'Close' }).click();
    await expect(sheet).toBeHidden();

    // The hardware Back (history back) closes the sheet like Escape does, and the focus is back on the button, not left on the page.
    await btn.click();
    await expect(sheet).toBeVisible();
    await page.goBack();
    await expect(sheet).toBeHidden();
    await expect(btn).toBeFocused();

    // "All the numbers" opens the statistics screen over it; Escape closes that screen and the focus is back on the button that led there.
    await btn.click();
    await page.getByTestId('pace-numbers').click();
    await expect(page.getByTestId('debug-stats')).toBeVisible();
    await expect(sheet).toBeHidden();
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('debug-stats')).toHaveCount(0);
    await expect(btn).toBeFocused();
    // The signal can end while that screen is open: its button is gone when the screen closes, and the focus goes to the timeline, not to the page.
    await btn.click();
    await page.getByTestId('pace-numbers').click();
    await expect(page.getByTestId('debug-stats')).toBeVisible();
    await force(null);
    await expect(btn).toBeHidden();
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('debug-stats')).toHaveCount(0);
    await expect(page.getByTestId('scrubber')).toBeFocused();
    await force('waiting');
    await expect(btn).toBeVisible();

    // Opening it never changed the run: paused stays paused, and the speed is what it was.
    expect((await session(page)).playing).toBe(false);
    expect((await session(page)).speed).toBe(60);
    // The speed button's "Play at 30×" changes the speed, and the forced signal stays until the hook is released.
    await btn.click();
    await page.getByTestId('pace-play-at').click();
    await expect.poll(async () => (await session(page)).speed).toBe(30);
    await force(null);
    await expect(btn).toBeHidden();

    // Reduced motion and forced colours have nothing to switch off here: the rules exist in the stylesheet (checked by name, not by looking).
    // The .NET host links main.css, which brings the other sheets in with @import: look inside those too.
    expect(await page.evaluate(() => {
      const has = (s: CSSStyleSheet): boolean => [...s.cssRules].some((r) => (r instanceof CSSImportRule ? !!r.styleSheet && has(r.styleSheet) : r.cssText.includes('.tl-pace')));
      return [...document.styleSheets].some(has);
    })).toBe(true);
    expect(await popups(page)).toEqual([]);
  });
}

test('the debug hook does nothing without ?debug (and the mock page has no signal of its own)', async ({ page }) => {
  test.setTimeout(120_000);
  await page.goto('/?mock=1&paceLevel=waiting');
  await acceptNotice(page);
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 120_000 });
  await expect(page.getByTestId('pace-btn')).toBeHidden();
  await expect(page.locator('.scrubber')).toHaveAttribute('data-pace', 'ok');
});
