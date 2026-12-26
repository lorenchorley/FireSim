/**
 * Pictures of Setup and Settings, phone and desktop, light and night, to be looked at next to the TypeScript application
 * (the same script runs against both). Only when FS_SHOTS names a folder.
 */
import { test, type Page } from '@playwright/test';
import { acceptNotice, animationsDone } from '../../e2e/helpers';
import { APP } from './doors';

const shots = process.env.FS_SHOTS;
const app = process.env.SHOT_APP ?? 'net';
const LINK = 'https://www.google.com/maps/place/Mount+Tomah+Botanic+Garden/@-33.5400,150.4000,15z/data=!8m2!3d-33.5447!4d150.4097';

/** One picture per screenful of the scrolling part of a screen. */
async function pages(page: Page, screen: string, name: string): Promise<void> {
  const main = page.getByTestId(screen).locator('.screen-main').first();
  for (let i = 0; i < 8; i++) {
    const more = await main.evaluate((el, k) => {
      el.scrollTop = k * (el.clientHeight - 40);
      return (k + 1) * (el.clientHeight - 40) < el.scrollHeight - 40;
    }, i);
    await animationsDone(page);
    await page.screenshot({ path: `${shots}/${app}-${name}-${i}.png`, scale: 'css' });
    if (!more) break;
  }
}

for (const size of ['phone', 'desktop'] as const) {
  for (const theme of ['light', 'dark'] as const) {
    test(`pictures: ${size}, ${theme}`, async ({ page }) => {
      test.skip(!shots, 'FS_SHOTS is not set');
      if (size === 'desktop') await page.setViewportSize({ width: 1280, height: 800 });
      await page.goto(`/?${APP}&theme=${theme}`);
      await acceptNotice(page);
      await page.getByTestId('site-katoomba').click();
      await page.waitForTimeout(800);
      await pages(page, 'setup', `setup-${size}-${theme}`);
      await page.getByTestId('manual-coords').fill(LINK);
      await page.getByTestId('weather-source').getByRole('radio', { name: 'Belt kit' }).check();
      await page.waitForTimeout(800);
      await pages(page, 'setup', `setup-belt-${size}-${theme}`);
      await page.getByTestId('open-settings').click();
      await page.getByTestId('settings').waitFor();
      await pages(page, 'settings', `settings-${size}-${theme}`);
    });
  }
}
