/** Lane U5's test page: every panel opens over the real map with no error in the page. */
import { expect, test, type Page } from '@playwright/test';

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u5-${name}.png` });
};

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => {
    if (m.type() === 'error' || m.type() === 'warning') errors.push(`${m.type()}: ${m.text()}`);
  });
  return errors;
}

test('the layers, wind and air panels open over the map and close again', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/dev/panels');
  await expect(page.getByTestId('dev-status')).toHaveText(/Ready|t \d+ s/, { timeout: 60_000 });
  await shot(page, 'map');

  await page.getByTestId('dev-layers').click();
  const layers = page.getByTestId('layers-panel');
  await expect(layers.getByTestId('maptype-terrain')).toBeVisible();
  await shot(page, 'layers');
  await layers.getByRole('button', { name: 'Close' }).click();
  await expect(layers).toHaveCount(0);

  await page.getByTestId('dev-wind').click();
  await expect(page.getByTestId('wind-panel').getByTestId('apply-wind')).toBeVisible();
  await shot(page, 'wind');
  await page.getByRole('button', { name: 'Close tool' }).click();

  await page.getByTestId('tools-menu').click();
  const air = page.getByTestId('air-panel');
  await expect(air.getByTestId('slice-panel')).toBeVisible();
  await expect(air.getByTestId('slice-controls')).toBeVisible();
  await shot(page, 'air');
  await air.getByTestId('air-close').click();
  await expect(air).toHaveCount(0);
  expect(errors).toEqual([]);
});
