/**
 * The Desktop detail setting on Setup, with the stand-in host of /dev/desktop (e2e/desktop-detail.spec.ts). Not here: what
 * needs the built scenario or the simulation screen (the record of the build, the history budget, the Stats and Air labels).
 */
import { expect, test } from '@playwright/test';
import { calls, chip, levelChip, missedProbes, openSetup, problem, rowLayout, shot, SIZES, LOOKS, watch, withCode } from './desktopKit';

const LABEL = 'Finer grid, results differ, not validated';

test('the choice is there only with the desktop', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, 'nohost=1');
  await page.waitForTimeout(1500);
  await expect(page.getByTestId('desktop-detail-row')).toHaveCount(0);

  await openSetup(page);
  await expect(page.getByTestId('engine-row')).toBeVisible();
  await expect(page.getByTestId('desktop-detail-row')).toBeHidden();
  await chip(page, 'desktop').click();
  await expect(page.getByTestId('desktop-detail-row')).toBeVisible();
  await expect(page.getByTestId('desktop-detail').locator('legend')).toHaveText('Desktop detail');
  await expect(page.getByTestId('desktop-detail').locator('label.chip .chip-text')).toHaveText(['Standard', 'Finer · 20 m', 'Finest · 10 m']);
  await expect(levelChip(page, 'standard').locator('input')).toBeChecked();
  await expect(page.getByTestId('desktop-detail-hint')).toHaveText('The usual detail of the app: 30 m fire cells (20 m with Detailed, up to 6 km).');
  await expect(page.getByTestId('desktop-detail-label')).toHaveCount(0);
  await expect(page.getByTestId('desktop-detail-note')).toContainText('Only the desktop computer runs the finer grids; this device does not.');
  expect(errors).toEqual([]);
});

test('a finer level says the label, and the Detail chips say the cell the build will make; back on This device they say 30 m again', async ({ page }) => {
  await openSetup(page);
  const cells = page.getByTestId('detail').locator('label.chip .chip-text');
  await chip(page, 'desktop').click();
  await levelChip(page, 'finest').click();
  await expect(page.getByTestId('desktop-detail-label')).toHaveText(LABEL);
  await expect(page.getByTestId('desktop-detail-hint')).toContainText('Fire cells of 10 m at any area, up to 8,000 embers.');
  await expect(cells).toHaveText(['Fast · 10 m 2-D', 'Normal · 10 m', 'Detailed · 10 m']);
  await shot(page, 'detail-finest');
  await levelChip(page, 'finer').click();
  await expect(page.getByTestId('desktop-detail-hint')).toContainText('Fire cells of 20 m at any area, up to 8,000 embers.');
  await chip(page, 'device').click();
  await expect(page.getByTestId('desktop-detail-row')).toBeHidden();
  await expect(cells).toHaveText(['Fast · 30 m 2-D', 'Normal · 30 m', 'Detailed · 20 m']);
});

test('the screen stays where it is when the level changes while Setup says the desktop cannot be reached', async ({ page }) => {
  await openSetup(page, `${withCode}&unreachable=1`);
  await page.getByTestId('build').click();
  await expect(problem(page)).toBeVisible();
  await page.evaluate(() => {
    const w = window as unknown as { __scrolls: number };
    w.__scrolls = 0;
    const real = Element.prototype.scrollIntoView;
    Element.prototype.scrollIntoView = function (this: Element, arg?: boolean | ScrollIntoViewOptions) {
      if ((this as HTMLElement).dataset.testid === 'engine-row') w.__scrolls++;
      real.call(this, arg);
    };
  });
  await levelChip(page, 'finest').click();
  await expect(page.getByTestId('continue-here-setup')).toHaveText('Continue at the standard detail');
  await page.waitForTimeout(500);
  expect(await page.evaluate(() => (window as unknown as { __scrolls: number }).__scrolls)).toBe(0);
  expect(await calls(page, 'init')).toEqual([]);
});

for (const [w, h] of SIZES) {
  test(`the row at ${w} x ${h}: inside the screen, 44 px hit areas, text of 14 px or more, in light, dark and high contrast`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: h });
    for (const look of LOOKS) {
      await openSetup(page, look);
      await chip(page, 'desktop').click();
      await levelChip(page, 'finest').click();
      await page.getByTestId('desktop-detail-row').scrollIntoViewIfNeeded();
      const m = await rowLayout(page, 'desktop-detail-row');
      expect(m.bad, look).toEqual([]);
      expect(m.small, look).toEqual([]);
      expect(m.scrollW, look).toBeLessThanOrEqual(m.clientW);
      for (const level of ['standard', 'finer', 'finest'] as const) expect(await missedProbes(levelChip(page, level)), `${look}: ${level}`).toBe(0);
      await shot(page, `detail-row-${w}x${h}-${look.replace(/[^a-z]+/g, '-')}`);
    }
  });
}
