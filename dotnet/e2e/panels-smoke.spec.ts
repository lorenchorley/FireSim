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

const frames = async (page: Page, label: string): Promise<void> => {
  const ms = await page.evaluate(() => new Promise<number>((done) => {
    const t = performance.now();
    requestAnimationFrame(() => requestAnimationFrame(() => requestAnimationFrame(() => done((performance.now() - t) / 3))));
  }));
  console.log(`frame ${label}: ${Math.round(ms)} ms`);
};

test('the layers, wind and air panels open over the map and close again', async ({ page }) => {
  test.setTimeout(240_000);
  const errors = watch(page);
  await page.goto('/dev/panels');
  await expect(page.getByTestId('dev-status')).toHaveText(/Ready|t \d+ s/, { timeout: 60_000 });
  await shot(page, 'map');
  await frames(page, 'map');

  await page.getByTestId('dev-layers').click();
  const layers = page.getByTestId('layers-panel');
  await expect(layers.getByTestId('maptype-terrain')).toBeVisible();
  await shot(page, 'layers');
  await layers.getByRole('button', { name: 'Close' }).click();
  await expect(layers).toHaveCount(0);
  await frames(page, 'after layers');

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

test('the same panels open on a desktop size in the dark theme', async ({ page }) => {
  test.setTimeout(400_000);
  const errors = watch(page);
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.goto('/dev/panels?quality=low');
  await expect(page.getByTestId('dev-status')).toHaveText(/Ready|t \d+ s/, { timeout: 120_000 });
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

  await page.getByTestId('dev-layers').click();
  const layers = page.getByTestId('layers-panel');
  await expect(layers.getByTestId('maptype-terrain')).toBeVisible();
  await layers.getByTestId('overlay-slope').click();
  await expect(layers.getByTestId('legend')).toBeVisible();
  await shot(page, 'desktop-layers');
  await layers.getByRole('button', { name: 'Close' }).click();

  await page.getByTestId('dev-wind').click();
  await expect(page.getByTestId('wind-panel').getByTestId('apply-wind')).toBeVisible();
  await shot(page, 'desktop-wind');
  await page.getByRole('button', { name: 'Close tool' }).click();

  await page.getByTestId('tools-menu').click();
  await expect(page.getByTestId('air-panel').getByTestId('slice-controls')).toBeVisible();
  await shot(page, 'desktop-air');
  expect(errors).toEqual([]);
});
