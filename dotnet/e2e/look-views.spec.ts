/**
 * The other ways to look at the map (heat camera, heat lens, training lines): opened in the View menu of the map, one at a time,
 * with a key that has the button to close them. FS_SHOTS names a folder for the pictures.
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice } from '../../e2e/helpers';
import { buildKatoomba } from './netKit';

const shots = process.env.FS_SHOTS;

/** The looks that the open map was told to draw. */
const looks = (page: Page): Promise<string[]> => page.evaluate(() => (window as unknown as { __firesimLooks?: { chosen: string[] } }).__firesimLooks?.chosen ?? []);

/** The look is in the picture, not only chosen: its shaders are ready. The software drawing of the test machine needs a while for that. */
const drawn = async (page: Page, id: string): Promise<void> => {
  await page.waitForFunction((look) => (window as unknown as { __firesimLooks?: { drawn: { ids: string[] }[] } }).__firesimLooks?.drawn.some((l) => l.ids.includes(look)), id, { timeout: 120_000 });
};

const pick = async (page: Page, id: string): Promise<void> => {
  await page.getByTestId('view-menu').click();
  await page.getByTestId(`view-${id}`).click();
};

test.describe('Views of the map', () => {
  test.use({ deviceScaleFactor: 1, viewport: { width: 900, height: 600 } });

  /** What:  the View menu opens the heat camera until it is drawn, changes to the training lines, and the key closes them.
   *  Why:   the views could be drawn, but nobody could open or leave them.
   *  ELI18: The person opens a special view in a menu. Another view takes its place. The close button brings the normal map back. */
  test('the View menu opens one view at a time and the key closes it when its button is pressed', async ({ page }) => {
    test.setTimeout(400_000);
    // Arrange
    await page.addInitScript(() => localStorage.setItem('firesim.settings', JSON.stringify({ graphics: { quality: 'plain' } }))); // the software drawing of the test machine is slow
    await page.goto('/?debug=1&device=computer');
    await acceptNotice(page);
    await buildKatoomba(page);
    const before = await looks(page);
    const key = page.getByTestId('view-key');
    // Act
    await pick(page, 'h20');
    await expect(key).toContainText('Heat camera');
    await expect.poll(() => looks(page)).toEqual([...before, 'h20']);
    await drawn(page, 'h20');
    if (shots) await page.screenshot({ path: `${shots}/view-heat.png`, timeout: 120_000 });
    await pick(page, 'j20');
    await expect(key).toContainText('The edge of the fire now');
    await expect.poll(() => looks(page)).toEqual([...before, 'j20']);
    await drawn(page, 'j20');
    if (shots) await page.screenshot({ path: `${shots}/view-lines.png`, timeout: 120_000 });
    await page.getByTestId('view-key-close').click();
    // Assert
    await expect(key).toHaveCount(0);
    await expect.poll(() => looks(page)).toEqual(before);
  });
});
