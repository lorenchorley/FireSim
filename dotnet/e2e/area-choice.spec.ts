/**
 * The area that a person chooses is the area that is built, with a preset and with a historic day (0.8.0 and 0.9.0 opened Katoomba
 * for every area as soon as the weather was a historic day). Offline, on the bundled data. From e2e/area-choice.spec.ts, on the
 * .NET screens with the real engine and the 2-D map; areas.spec.ts compares the ground itself. Added: a setup stored by 0.9.0.
 */
import { expect, test, type Page } from '@playwright/test';
import { DEMO_SITES } from '../../src/data/demoSites';
import { REPLAYS } from '../../src/ui/content';
import { acceptNotice } from '../../e2e/helpers';
import { APP } from './doors';

const NO_DAY = 'There is no historic fire day for this place';

async function setup(page: Page, weather: 'Preset' | 'Historic fire', site: string): Promise<void> {
  await page.goto(`/?${APP}`);
  await acceptNotice(page);
  await page.getByTestId('weather-source').getByRole('radio', { name: weather }).check();
  await page.getByTestId(`site-${site}`).click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
}

/** The bundled area that the ground of the run comes from. */
async function builtArea(page: Page): Promise<string | undefined> {
  await page.getByTestId('build').click();
  await page.getByTestId('sim').waitFor({ timeout: 90_000 });
  await page.waitForFunction(() => !!(window as unknown as { __firesim?: { scenario?: unknown } }).__firesim?.scenario); // the map starts after the screen is shown
  return page.evaluate(() => {
    const s = (window as unknown as { __firesim: { scenario: { terrain: { source: string } } } }).__firesim.scenario;
    return /bundled demo '(\w+)'/.exec(s.terrain.source)?.[1];
  });
}

for (const site of DEMO_SITES) {
  const hasDay = REPLAYS.some((r) => r.siteId === site.id);

  /** What:  the ground built is that of the area chosen, with preset weather.
   *  Why:   a person would look at another place under the name of the one chosen.
   *  ELI18: You choose a place. The program shows that place. */
  test(`the app builds ${site.id} when it is chosen with preset weather`, async ({ page }) => {
    // Arrange
    await setup(page, 'Preset', site.id);
    // Act
    const area = await builtArea(page);
    // Assert
    expect(area).toBe(site.id);
  });

  if (hasDay)
    /** What:  the ground built is that of the area chosen, with historic weather and no day picked by hand.
     *  Why:   every area opened Katoomba in 0.8.0 and 0.9.0.
     *  ELI18: You choose a place and an old fire day. The program shows your place, not a different one. */
    test(`the app builds ${site.id} when it is chosen with a historic day`, async ({ page }) => {
      // Arrange
      await setup(page, 'Historic fire', site.id);
      // Act
      const area = await builtArea(page);
      // Assert
      expect(area).toBe(site.id);
    });
  else
    /** What:  an area without a historic day is refused, and the reason is on the screen.
     *  Why:   the app would open another area without a word.
     *  ELI18: Some places have no old fire day. The program tells you that. */
    test(`the app refuses ${site.id} and says why when it is chosen with a historic day`, async ({ page }) => {
      // Arrange
      await setup(page, 'Historic fire', site.id);
      // Act
      // The button is marked as disabled, but a tap still reaches it (it lists what is wrong).
      await page.getByTestId('build').click({ force: true });
      // Assert
      await expect(page.getByTestId('no-day-here')).toContainText(NO_DAY);
      await expect(page.getByTestId('sim')).toHaveCount(0);
    });
}

/** What:  typed coordinates with historic weather are refused, and the reason is on the screen.
 *  Why:   the app would open the area of the historic day, and the person would believe that it is their own place.
 *  ELI18: Your own place has no old fire day. The program tells you that. */
test('the app refuses typed coordinates and says why when the weather is a historic day', async ({ page }) => {
  // Arrange
  await setup(page, 'Historic fire', 'grose');
  await page.getByTestId('manual-coords').fill('-31.95, 141.45');
  // Act
  await expect(page.getByTestId('no-day-here')).toContainText(NO_DAY);
  await page.getByTestId('build').click({ force: true });
  // Assert
  await expect(page.getByTestId('sim')).toHaveCount(0);
});

/** What:  a stored setup that holds an area with the day of another area opens with a day of its own area, and builds that area.
 *  Why:   a person who comes from 0.9.0 would still open Katoomba.
 *  ELI18: An old saved choice can be wrong. The program repairs it when it starts. */
test('the app builds grose when a stored setup holds grose with the day of Katoomba', async ({ page }) => {
  // Arrange
  const stored = { where: 'demo', demoSiteId: 'grose', weather: 'replay', replayId: REPLAYS.find((r) => r.siteId === 'katoomba')!.id, online: false };
  await page.addInitScript((v) => localStorage.setItem('firesim.lastSetup', v), JSON.stringify(stored));
  await page.goto(`/?${APP}`);
  await acceptNotice(page);
  await expect(page.getByTestId('weather-source').getByRole('radio', { name: 'Historic fire' })).toBeChecked();
  await expect(page.getByTestId('online').getByRole('switch')).not.toBeChecked();
  // Act
  const area = await builtArea(page);
  // Assert
  expect(area).toBe('grose');
});
