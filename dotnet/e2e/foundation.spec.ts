/** The foundation of the screens: the safety notice, the empty Setup screen and the map fed by frames from C#. */
import { expect, test, type Page } from '@playwright/test';
import { jumpWithPopover, pickTool, waitForSeekEnd } from '../../e2e/helpers';

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u1-${name}.png` });
};

/** Errors of the page fail the test that saw them. */
function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

async function accept(page: Page): Promise<void> {
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
}

test('the first run shows the safety notice, and accepting it is remembered', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/?mock=1&theme=light');
  const notice = page.getByRole('alertdialog');
  await expect(notice).toBeVisible();
  await expect(notice.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByTestId('accept-notice')).toBeFocused();
  await expect(page.getByTestId('training-badge')).toHaveAccessibleName('Training aid, not for operational use');
  await shot(page, 'notice');
  await page.keyboard.press('Escape'); // the first-run notice can only be accepted
  await expect(notice).toBeVisible();
  await accept(page);
  await page.reload();
  await expect(page.getByTestId('setup')).toBeVisible();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  expect(errors).toEqual([]);
});

test('Setup shows, and Back closes a full screen over it', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/?mock=1&theme=dark');
  await accept(page);
  await expect(page.getByRole('heading', { name: 'FireSim', level: 1 })).toBeVisible();
  await shot(page, 'setup');
  await page.getByTestId('open-settings').click();
  await expect(page.getByTestId('settings')).toBeVisible();
  await expect(page.locator('.stage')).toHaveAttribute('inert');
  await page.goBack();
  await expect(page.getByTestId('settings')).toHaveCount(0);
  await expect(page.getByTestId('open-settings')).toBeFocused();
  expect(errors).toEqual([]);
});

interface Debug {
  __firesim?: {
    view?: { stats(): { triangles: number } };
    scenario?: { terrain: { elevation: unknown; grid: { nx: number; ny: number } } };
    snapshot?: { time: number; fire: { arrivalTime: unknown; burnState: Uint8Array }; stats: { burntAreaHa: number } };
  };
}

for (const map of [
  { name: '2-D map (?mock=1)', url: '/?mock=1&theme=light', file: 'map-2d' },
  { name: '3-D map (?mock=1&scene=3d)', url: '/?mock=1&scene=3d&theme=light', file: 'map-3d' },
]) {
  test(`the ${map.name} shows terrain and fire from frames written by C#`, async ({ page }) => {
    const errors = watch(page);
    await page.goto(map.url);
    await accept(page);
    await page.getByTestId('build').click();
    await expect(page.getByTestId('building')).toBeVisible();
    await expect(page.getByTestId('sim')).toBeVisible();
    await expect(page.getByTestId('scrubber')).toBeVisible();

    // The scenario arrived as typed arrays of the right size: the frame was decoded by src/sim/remote/codec.ts.
    const terrain = await page.evaluate(() => {
      const t = (window as unknown as Debug).__firesim!.scenario!.terrain;
      return { kind: Object.prototype.toString.call(t.elevation), length: (t.elevation as Float32Array).length, cells: t.grid.nx * t.grid.ny };
    });
    expect(terrain).toEqual({ kind: '[object Float32Array]', length: terrain.cells, cells: 40_000 });
    await shot(page, `${map.file}-terrain`);

    await pickTool(page, 'fire');
    await page.getByTestId('use-crosshair').click();
    await page.getByTestId('confirm-fire').click();
    await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
    await jumpWithPopover(page, 3 * 3600);
    await waitForSeekEnd(page);
    await expect
      .poll(() => page.evaluate(() => (window as unknown as Debug).__firesim?.snapshot?.time ?? 0), { timeout: 60_000 })
      .toBe(3 * 3600);
    const fire = await page.evaluate(() => {
      const s = (window as unknown as Debug).__firesim!.snapshot!;
      return { ha: s.stats.burntAreaHa, burnt: s.fire.burnState.filter((v) => v === 1 || v === 2).length };
    });
    expect(fire.burnt).toBeGreaterThan(100);
    expect(fire.ha).toBeGreaterThan(9);
    await page.getByTestId('tab-stats').click();
    await expect(page.getByTestId('sheet')).toContainText('Area burnt');
    await page.waitForTimeout(1500); // the map draws the new frame before the picture
    await shot(page, `${map.file}-fire`);
    expect(errors).toEqual([]);
  });
}
