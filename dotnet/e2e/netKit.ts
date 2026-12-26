/**
 * What the carried-over specs need and the TypeScript application does not: the .NET screen shows at once and its map
 * and run come a moment later, and a click is answered by the server, so a state is waited for and not read at once.
 */
import { expect, type Page } from '@playwright/test';

/** The specs' handle is complete: the map is there and the run has published its state. */
export async function simReady(page: Page, timeout = 180_000): Promise<void> {
  await page.waitForFunction(() => {
    const f = (window as unknown as { __firesim?: { session?: unknown; view?: unknown; scenario?: unknown } }).__firesim;
    return !!f?.session && !!f.view && !!f.scenario;
  }, undefined, { timeout });
}

/** Build the Katoomba demo offline and wait for the run screen. */
export async function buildKatoomba(page: Page): Promise<void> {
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
  await page.getByTestId('preset-hot-nw-sw-change').click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
  // The hook is published once the map is made, a moment after the screen shows.
  await page.waitForFunction(() => !!(window as unknown as { __firesim?: { view?: unknown } }).__firesim?.view, undefined, { timeout: 60_000 });
}
