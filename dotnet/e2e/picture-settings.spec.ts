/**
 * Settings, Graphics on a computer and Performance on a phone: one switch turns the quality into "My own", the choice is kept
 * after a restart, and the open map gets it. FS_SHOTS names a folder: the pictures of both sections go there.
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice, animationsDone } from '../../e2e/helpers';
import { APP } from './doors';
import { buildKatoomba } from './netKit';

const shots = process.env.FS_SHOTS;
const COMPUTER = { width: 1280, height: 800 };
const PHONE = { width: 412, height: 915 };

async function openSettings(page: Page, query: string): Promise<void> {
  await page.goto(`/?${query}`);
  await acceptNotice(page);
  await page.getByTestId('open-settings').click();
  await expect(page.getByTestId('settings')).toBeVisible();
}

async function closeSettings(page: Page): Promise<void> {
  await page.getByTestId('close-settings').click();
  await expect(page.getByTestId('settings')).toHaveCount(0);
}

const radio = (page: Page, group: string, name: string) => page.getByTestId(group).getByRole('radio', { name, exact: false });

/** What the open map was told. */
const told = (page: Page): Promise<{ looks: string[]; maxFps: number | null; sharpness: number; calm: boolean; flames: boolean; smoke: boolean }> =>
  page.evaluate(() => {
    const w = window as unknown as {
      __firesimLooks?: { chosen: string[] };
      __firesimPicture: { current: { maxFps: number | null; sharpness: number; calm: boolean } };
      __firesim: { view: { getLayers(): { flames: boolean; smoke: boolean } } };
    };
    const { maxFps, sharpness, calm } = w.__firesimPicture.current;
    const { flames, smoke } = w.__firesim.view.getLayers();
    return { looks: w.__firesimLooks?.chosen ?? [], maxFps, sharpness, calm, flames, smoke };
  });

// The software drawing of the test machine holds the page for so long at full size that the connection to the host drops.
const FEW_PIXELS = { deviceScaleFactor: 1 };

test.describe('Graphics on a computer', () => {
  test.use({ viewport: COMPUTER });

  test('one changed look turns Balanced into My own, and it is kept after a restart', async ({ page }) => {
    await openSettings(page, `${APP}&device=computer`);
    await expect(page.getByTestId('phone-picture'), 'the section of a phone is not there').toHaveCount(0);
    await expect(radio(page, 'graphics-quality', 'Balanced')).toBeChecked();
    await expect(radio(page, 'style-flames', 'Volume')).toBeChecked();
    await expect(page.getByTestId('graphics-quality').getByRole('radio', { name: 'My own' })).toHaveCount(0);

    await radio(page, 'style-smoke', 'Plain').check();
    await expect(radio(page, 'graphics-quality', 'My own')).toBeChecked();

    await closeSettings(page);
    await page.reload();
    await page.getByTestId('open-settings').click();
    await expect(radio(page, 'graphics-quality', 'My own')).toBeChecked();
    await expect(radio(page, 'style-smoke', 'Plain')).toBeChecked();
    await expect(radio(page, 'style-flames', 'Volume')).toBeChecked();
  });

  test('the small extras have one switch, which names them', async ({ page }) => {
    await openSettings(page, `${APP}&device=computer`);
    const small = page.getByTestId('look-small');
    await expect(small).toContainText(/glowing embers/i);
    await expect(small.getByRole('switch')).toBeChecked();
    await small.click();
    await expect(small.getByRole('switch')).not.toBeChecked();
    await expect(radio(page, 'graphics-quality', 'My own')).toBeChecked();
  });

  test('a part stands under its look, and is off and closed while that look is off', async ({ page }) => {
    await openSettings(page, `${APP}&device=computer`);
    const part = page.getByTestId('parts-g9').getByTestId('look-h6').getByRole('switch');
    await expect(part).toBeChecked();
    await radio(page, 'style-smoke', 'Plain').check();
    await expect(part).not.toBeChecked();
    await expect(part).toBeDisabled();
    await expect(page.getByTestId('look-h4'), 'it needs the smoke too').toContainText('Only with: smoke with volume.');
    await radio(page, 'style-smoke', 'Volume').check();
    await expect(part).toBeChecked();
    await expect(radio(page, 'graphics-quality', 'Balanced')).toBeChecked();
  });

  test('the local trees have their switch under Trees that burn', async ({ page }) => {
    await openSettings(page, `${APP}&device=computer`);
    const row = page.getByTestId('parts-g15').getByTestId('look-k2');
    await expect(row.getByRole('switch')).toBeChecked();
    await row.click();
    await expect(row.getByRole('switch')).not.toBeChecked();
    await expect(radio(page, 'graphics-quality', 'My own')).toBeChecked();
    await page.getByTestId('look-g15').click();
    await expect(row.getByRole('switch')).toBeDisabled();
    await expect(row).toContainText('Only with: trees that burn.');
  });

  test('the calm picture is on and cannot be changed when the system asks for less motion', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await openSettings(page, `${APP}&device=computer`);
    const calm = page.getByTestId('calm-picture').getByRole('switch');
    await expect(calm).toBeDisabled();
    await expect(calm).toBeChecked();
  });

  test('the costs are not measured yet and the measurement waits for an open map', async ({ page }) => {
    await openSettings(page, `${APP}&device=computer`);
    await expect(page.getByTestId('style-flames')).toContainText('Cost: not measured yet');
    await expect(page.getByTestId('measure-looks')).toBeDisabled();
  });

});

test.describe('Graphics and the open map', () => {
  test.use({ ...FEW_PIXELS, viewport: { width: 900, height: 600 } });

  test('the open map gets the list, and the measurement shows a cost for each look', async ({ page }) => {
    test.setTimeout(900_000);
    await openSettings(page, 'debug=1&device=computer');
    await radio(page, 'graphics-quality', 'Plain').check(); // the software drawing of the test machine is slow
    await radio(page, 'picture-quality', 'Low').check(); // for the same reason: the land is drawn at least ten times for each look
    await closeSettings(page);
    await buildKatoomba(page);
    await expect.poll(() => told(page).then((t) => t.looks)).toEqual([]);

    await page.getByTestId('menu').click();
    await page.getByTestId('menu-settings').click();
    await radio(page, 'style-flames', 'Volume').check();
    await page.getByTestId('calm-picture').click();
    await expect.poll(() => told(page).then((t) => [t.looks.includes('g4'), t.looks.includes('g9'), t.calm]), { message: 'the flames with their parts, not the smoke' }).toEqual([true, false, true]);
    const chosen = (await told(page)).looks;

    await page.getByTestId('measure-looks').click();
    await page.setViewportSize({ width: 200, height: 140 }); // a very small map: each look is drawn at least ten times
    await expect(page.getByTestId('measure-state')).toHaveText(/^Done\. The costs are shown above\. They say little of a large fire: .* It takes 5 km\.$/, { timeout: 600_000 });
    await expect(page.getByTestId('style-flames').locator('.segmented-sub').first()).toHaveText(/^Cost: (light|medium|heavy)$/);
    await expect(page.getByTestId('look-small')).toContainText(/Cost of all together: (light|medium|heavy)\./);
    await expect(page.getByTestId('look-h1')).toContainText(/Cost: (light|medium|heavy)\./);
    expect((await told(page)).looks, 'the choice is back after measuring').toEqual(chosen);
    await page.setViewportSize({ width: 900, height: 1400 });
    if (shots) await page.getByTestId('graphics').screenshot({ path: `${shots}/graphics-measured.png` });
  });
});

test.describe('Performance on a phone', () => {
  test.use({ viewport: PHONE });

  test('one changed row turns Automatic into My own, and it is kept after a restart', async ({ page }) => {
    await openSettings(page, APP);
    await expect(page.getByTestId('graphics'), 'the section of a computer is not there').toHaveCount(0);
    await expect(page.getByTestId('picture-quality'), 'one control for the land, not two').toHaveCount(0);
    await expect(radio(page, 'phone-quality', 'Automatic')).toBeChecked();

    await radio(page, 'phone-fps', '15').check();
    await expect(radio(page, 'phone-quality', 'My own')).toBeChecked();

    await closeSettings(page);
    await page.reload();
    await page.getByTestId('open-settings').click();
    await expect(radio(page, 'phone-quality', 'My own')).toBeChecked();
    await expect(radio(page, 'phone-fps', '15')).toBeChecked();
  });

});

test.describe('Performance and the open map', () => {
  test.use({ ...FEW_PIXELS, viewport: PHONE });

  test('the open map gets Save battery at once, and the test of the phone proposes a quality', async ({ page }) => {
    test.setTimeout(600_000);
    await page.goto('/?debug=1');
    await acceptNotice(page);
    await buildKatoomba(page);
    await expect.poll(() => told(page)).toMatchObject({ looks: [], maxFps: 30, sharpness: 1, smoke: true });

    await page.getByTestId('menu').click();
    await page.getByTestId('menu-settings').click();
    await radio(page, 'phone-quality', 'Save battery').check();
    await expect.poll(() => told(page)).toMatchObject({ maxFps: 15, sharpness: 0.5, flames: true, smoke: false });

    await page.getByTestId('phone-test').click();
    await expect(page.getByTestId('phone-proposal')).toContainText('Proposal:', { timeout: 180_000 });
    await page.getByTestId('phone-use').click();
    await expect(radio(page, 'phone-quality', 'Automatic')).toBeChecked();
    if (shots) await page.getByTestId('phone-picture').screenshot({ path: `${shots}/phone-tested.png` });
  });
});

for (const [name, size, query] of [['graphics', COMPUTER, '&device=computer'], ['graphics-narrow', PHONE, '&device=computer'], ['phone', PHONE, ''], ['phone-wide', COMPUTER, '']] as const) {
  for (const look of ['light', 'dark', 'contrast'] as const) {
    test(`pictures: ${name}, ${look}`, async ({ page }) => {
      test.skip(!shots, 'FS_SHOTS is not set');
      await page.setViewportSize(size);
      await openSettings(page, `${APP}${query}&theme=${look === 'dark' ? 'dark' : 'light'}`);
      if (look === 'contrast') await page.getByTestId('high-contrast').click();
      const section = page.getByTestId(query ? 'graphics' : 'phone-picture');
      await section.scrollIntoViewIfNeeded();
      await animationsDone(page);
      await page.screenshot({ path: `${shots}/${name}-${look}.png`, scale: 'css' });
      await page.setViewportSize({ width: size.width, height: 4000 }); // the whole section in one picture
      await section.screenshot({ path: `${shots}/${name}-${look}-all.png`, scale: 'css' });
      // Every control can be hit with a finger: 44 px.
      const small = await section.evaluate((el) =>
        [...el.querySelectorAll<HTMLElement>('.segmented-option, .toggle, .btn:enabled')].map((e) => [e.innerText, Math.max(e.getBoundingClientRect().height, parseFloat(getComputedStyle(e, '::after').height) || 0)] as const).filter(([, h]) => h < 43.5),
      );
      expect(small).toEqual([]);
    });
  }
}
