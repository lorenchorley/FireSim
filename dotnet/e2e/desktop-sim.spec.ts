/** A run on the desktop on the simulation screen itself (e2e/desktop-engine.spec.ts), with the stand-in host of /dev/desktop. */
import { expect, test } from '@playwright/test';
import { calls, chip, levelChip, openSetup, shot, watch, withCode } from './desktopKit';

test('the map says the run is on the desktop, the link that ends offers "Continue on this device", and the tap starts it here again', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, `${withCode}&failafter=6000`);
  await page.getByTestId('build').click();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop'); // as the TypeScript app: ?mock=1 labels the map 'Demo engine', so no '2-D map'
  await expect(page.getByText('Demo engine')).toHaveCount(0);
  const go = page.getByTestId('continue-here');
  await expect(go).toBeVisible();
  await expect(page.getByTestId('error-chip')).toContainText('The desktop connection closed.');
  await shot(page, 'sim-link-cut');
  await go.click();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on this device again, from the start.');
  await expect(page.getByTestId('error-chip')).toBeHidden();
  await shot(page, 'sim-continued');
  expect(errors).toEqual([]);
});

test('a finer run says the label on the map', async ({ page }) => {
  await openSetup(page, withCode);
  await levelChip(page, 'finest').click();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('detail-banner')).toContainText('Finer grid, results differ, not validated');
  await shot(page, 'sim-finer');
});

test('This device leaves the screen as it was', async ({ page }) => {
  await openSetup(page);
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible();
  await expect(page.locator('.mock-banner')).toHaveText('Demo engine');
  await expect(page.getByTestId('engine-banner')).toHaveCount(0);
  await expect(page.getByTestId('error-chip')).toBeHidden();
  expect(await calls(page, 'connect')).toEqual([]);
  await expect(chip(page, 'device')).toHaveCount(0);
});
