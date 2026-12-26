/** Without ?mock=1: the C# builder makes the ground from the bundled data and the C# solver burns it. Nothing comes from the network. */
import { expect, test, type Page } from '@playwright/test';
import { jumpWithPopover, pickTool, waitForSeekEnd } from '../../e2e/helpers';

const shots = process.env.FS_SHOTS;

interface Debug {
  __firesim?: {
    scenario?: { terrain: { source: string; elevation: Float32Array } };
    snapshot?: { time: number; engine?: { mock?: boolean }; stats: { burntAreaHa: number } };
  };
}

/** Kept outside the page: what is in the page is read by a function that runs there. */
const run = (page: Page) =>
  page.evaluate(() => {
    const s = (window as unknown as Debug).__firesim?.snapshot;
    return s ? { time: s.time, ha: s.stats.burntAreaHa, mock: s.engine?.mock ?? false } : { time: 0, ha: 0, mock: false };
  });

test('a fire lit on the bundled ground of Katoomba burns, computed by the C# solver', async ({ page }) => {
  test.setTimeout(300_000);
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));

  await page.goto('/?debug=1&theme=light');
  await page.getByTestId('accept-notice').click();
  await page.getByTestId('site-katoomba').click();
  await page.locator('[data-testid^="preset-"]').first().click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await expect(online).not.toBeChecked();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 60_000 });
  await expect.poll(() => page.evaluate(() => !!(window as unknown as Debug).__firesim?.snapshot), { timeout: 90_000 }).toBe(true);

  const ground = await page.evaluate(() => {
    const t = (window as unknown as Debug).__firesim!.scenario!.terrain;
    return { source: t.source, low: t.elevation.reduce((a, b) => Math.min(a, b)), high: t.elevation.reduce((a, b) => Math.max(a, b)) };
  });
  console.log(`ground: ${JSON.stringify(ground)}`);
  // The plateau of Katoomba is near 1000 m and the Jamison valley is hundreds of metres below: the demo ground has neither.
  expect(ground.high).toBeGreaterThan(950);
  expect(ground.low).toBeLessThan(600);

  await pickTool(page, 'fire');
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  const t0 = Date.now();
  await jumpWithPopover(page, 3600);
  await waitForSeekEnd(page);
  await expect.poll(async () => (await run(page)).time, { timeout: 180_000 }).toBe(3600);
  const fire = await run(page);
  console.log(`fire: ${JSON.stringify(fire)} after ${Date.now() - t0} ms`);
  expect(fire.mock).toBe(false);
  expect(fire.ha).toBeGreaterThan(2);
  await page.waitForTimeout(1500); // the map draws the new frame before the picture
  if (shots) await page.screenshot({ path: `${shots}/w1-real-fire.png` });
  // A card about the fire itself, not one that the forecast gave before the start.
  await page.getByTestId('tab-insights').click();
  await expect(page.locator('[data-testid=insight-card]:not(:has-text("Forecast"))').first()).toBeVisible();
  if (shots) await page.screenshot({ path: `${shots}/w1-real-cards.png` });
  expect(errors).toEqual([]);
});
