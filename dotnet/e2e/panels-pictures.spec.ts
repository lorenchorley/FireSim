/**
 * The layers, wind and air panels, the legend and the Wind detail sheet on the real screen with the real engine, on a
 * phone and on a desktop, in the dark and in the light theme. Nothing in the console. With FS_SHOTS, one picture of each:
 * the same spec runs against the TypeScript application, so the pictures can be laid side by side.
 */
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice, jumpWithPopover, pickTool, waitForSeekEnd } from '../../e2e/helpers';
import { simReady } from './netKit';

const shots = process.env.FS_SHOTS;
// Pictures not to take again (a screenshot is the slow part on the software GL), e.g. FS_SKIP=layers,map-legend
const skip = (process.env.FS_SKIP ?? '').split(',');

const looks = [
  { name: 'phone-dark', theme: 'dark', size: null },
  { name: 'phone-light', theme: 'light', size: null },
  { name: 'desktop-dark', theme: 'dark', size: { width: 1280, height: 800 } },
  { name: 'desktop-light', theme: 'light', size: { width: 1280, height: 800 } },
] as const;

for (const look of looks) test.describe(look.name, () => {
  // A desktop is not a phone at another size: one screen pixel a point, a mouse (and the software GL draws it in time).
  if (look.size) test.use({ viewport: look.size, deviceScaleFactor: 1, isMobile: false, hasTouch: false });
  test(`the panels on the real screen: ${look.name}`, async ({ page }) => {
    test.setTimeout(600_000);
    const shot = async (name: string): Promise<void> => {
      if (shots && !skip.includes(name)) await page.screenshot({ path: `${shots}/${look.name}-${name}.png` });
    };
    await page.goto(`/?debug=1&theme=${look.theme}`);
    await acceptNotice(page);
    await page.getByTestId('site-katoomba').click();
    await page.getByTestId('detail').getByRole('radio', { name: /^Fast/ }).check({ force: true });
    await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
    await page.getByTestId('preset-hot-nw-sw-change').click();
    const online = page.getByTestId('online').getByRole('switch');
    if (await online.isChecked()) await page.getByTestId('online').click();
    await page.getByTestId('build').click();
    await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
    await simReady(page);
    await pickTool(page, 'fire');
    await page.getByTestId('use-crosshair').click();
    await page.getByTestId('confirm-fire').click();
    await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
    await jumpWithPopover(page, 900); // (a quarter of an hour of fire is enough to look at, and a look then fits one job)
    await waitForSeekEnd(page, 240_000);

    await pickTool(page, 'layers');
    const layers = page.getByTestId('layers-panel');
    await expect(layers.getByTestId('maptype-terrain')).toBeVisible();
    await shot('layers');
    await layers.getByTestId('overlay-slope').click();
    await expect(layers.getByTestId('legend')).toBeVisible();
    await shot('layers-slope');
    await layers.getByRole('button', { name: 'Close' }).click();
    await expect(page.getByTestId('map-legend')).toBeVisible();
    await shot('map-legend');

    await page.getByTestId('wind-detail').click();
    await expect(page.getByTestId('wind-detail-sheet')).toBeVisible();
    // Where the sheet and the legend share the screen, the sheet is the one on top (its slide in waited for).
    await page.getByTestId('wind-detail-sheet').evaluate((e) => Promise.all(e.getAnimations().map((a) => a.finished)));
    const onTop = await page.evaluate(() => {
      const s = document.querySelector('[data-testid="wind-detail-sheet"]')!.getBoundingClientRect();
      const l = document.querySelector('[data-testid="map-legend"]')!.getBoundingClientRect();
      const [left, right, top, bottom] = [Math.max(s.left, l.left), Math.min(s.right, l.right), Math.max(s.top, l.top), Math.min(s.bottom, l.bottom)];
      if (left >= right || top >= bottom) return 'apart';
      return document.elementFromPoint((left + right) / 2, (top + bottom) / 2)?.closest('[data-testid="wind-detail-sheet"]') ? 'sheet' : 'legend';
    });
    console.log(`wind detail sheet and legend: ${onTop}`);
    expect(onTop).not.toBe('legend');
    await shot('wind-detail');
    await page.getByTestId('wind-detail-sheet').getByRole('button', { name: 'Close' }).click();

    await pickTool(page, 'wind');
    await expect(page.getByTestId('wind-panel').getByTestId('apply-wind')).toBeVisible();
    await shot('wind');
    await page.getByTestId('wind-panel').getByRole('button', { name: 'Close tool' }).click();

    await page.getByTestId('tools-menu').click();
    await page.getByTestId('tool-air').click();
    const air = page.getByTestId('air-panel');
    await expect(air.getByTestId('slice-controls')).toBeVisible();
    await air.getByTestId('slice-presets-toggle').click();
    await air.getByTestId('slice-preset-along').click();
    await expect(air.getByTestId('slice-keep')).toBeVisible();
    await shot('air');
  });
});
