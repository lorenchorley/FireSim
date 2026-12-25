/**
 * The "Air and runs" panel (.NET only): lane V's four views over the run on screen. The replay opens on demand and only while
 * the run is paused; a kept run can be compared with the run on screen. Demo engine.
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice, jumpWithPopover, pickTool, session, waitForSeekEnd } from '../../e2e/helpers';
import { APP } from './doors';

async function burntRun(page: Page): Promise<void> {
  await page.goto(`/?${APP}&theme=light`);
  await acceptNotice(page);
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 60_000 });
  await page.waitForFunction(() => '__firesim' in window);
  await pickTool(page, 'fire');
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await jumpWithPopover(page, 2 * 3600);
  await waitForSeekEnd(page);
}

async function openViews(page: Page): Promise<void> {
  await page.getByTestId('menu').click();
  await page.getByTestId('menu-air-runs').click();
  await expect(page.getByTestId('views-panel')).toBeVisible();
}

test('air and runs: the four views, the replay while paused, the comparison with a kept run', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await burntRun(page);
  await openViews(page);
  await expect(page.getByTestId('air-particles')).toBeVisible();
  await expect(page.getByTestId('front-section')).toBeVisible();

  // Nothing replays until asked: the map still shows the time the run stands at.
  await expect(page.getByTestId('run-playback')).toHaveCount(0);
  const before = (await session(page)).viewTime;
  await page.getByTestId('replay-open').click();
  await expect(page.getByTestId('run-playback')).toBeVisible();
  await page.getByTestId('replay-close').click();
  await expect(page.getByTestId('run-playback')).toHaveCount(0);
  expect((await session(page)).viewTime).toBe(before);

  // While the run plays, there is no replay button.
  await page.getByTestId('play').click();
  await expect(page.getByTestId('replay-wait')).toBeVisible();
  await expect(page.getByTestId('replay-open')).toHaveCount(0);
  await page.getByTestId('play').click();
  await expect(page.getByTestId('replay-open')).toBeVisible();

  await page.getByTestId('compare-keep').click();
  await expect(page.getByTestId('compare-kept')).toBeVisible();
  await page.getByTestId('compare-run').click();
  await expect(page.getByTestId('compare-runs')).toBeVisible();

  // The kept run stays while the panel is closed.
  await page.getByTestId('views-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect(page.getByTestId('views-panel')).toHaveCount(0);
  await openViews(page);
  await expect(page.getByTestId('compare-kept')).toBeVisible();
  await page.getByTestId('compare-forget').click();
  await expect(page.getByTestId('compare-keep')).toBeVisible();

  // A tap on the ground asks "Why here?", which takes the panel's place.
  await page.mouse.click(200, 300);
  await expect(page.getByTestId('why-panel')).toBeVisible();
  await expect(page.getByTestId('views-panel')).toHaveCount(0);
  expect(errors).toEqual([]);
});
