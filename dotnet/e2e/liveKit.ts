/** What the specs of a real run share (live-*.spec.ts): the Katoomba demo offline, built by the application, and the page's test hook. */
import type { Page } from '@playwright/test';
import { expect } from '../../e2e/fixtures';
import { acceptNotice, pickTool } from '../../e2e/helpers';

/** The hook is published once the map is made, a moment after the simulation screen shows. */
export async function hookReady(page: Page): Promise<void> {
  await page.waitForFunction(() => {
    const fs = (window as unknown as { __firesim?: { session?: unknown; scenario?: unknown; view?: unknown } }).__firesim;
    return !!fs?.session && !!fs.scenario && !!fs.view;
  }, undefined, { timeout: 60_000 });
}

/** Build Katoomba offline with the hot preset; `form` changes the Setup form before the build. */
export async function buildKatoomba(page: Page, query: string, form?: () => Promise<void>): Promise<void> {
  await page.goto(`/?${query}`);
  await page.getByTestId('setup').waitFor();
  await page.waitForTimeout(1200);
  if (await page.getByTestId('notice').count()) await acceptNotice(page); // (a second build in the same browser has accepted it already)
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
  await page.getByTestId('preset-hot-nw-sw-change').click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await form?.();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
  await hookReady(page);
}

/** Mark a fire at the crosshair and close the tool. */
export async function markFire(page: Page): Promise<void> {
  await pickTool(page, 'fire');
  await page.waitForTimeout(1000); // the crosshair slides clear of the panel: a tap on its way marks a point some metres off, which is another fire
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await expect(page.getByTestId('fire-panel')).toContainText('Marked');
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect(page.getByTestId('fire-panel')).toHaveCount(0);
}
