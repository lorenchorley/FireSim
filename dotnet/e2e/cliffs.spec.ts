/**
 * Cliffs from photos on its test page (/dev/cliffs): the steps of the screen, the question before a photo leaves, the surface
 * on the 3-D map, save, remove and a change of area. The photo is drawn from the terrain; the reader is a recorded answer.
 * FS_SHOTS: folder for pictures.
 */
import { expect, test, type Page } from '@playwright/test';
import { resolve } from 'node:path';

// The container draws the ground without a graphics card.
test.setTimeout(600_000);

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/cliff-${name}.png`, timeout: 180_000 });
};

interface Cliff {
  __firesimCliff?: { state(): { shown: boolean; byConfidence: boolean; triangles: number; skirtTriangles: number } | null };
}

const state = (page: Page) => page.evaluate(() => (window as unknown as Cliff).__firesimCliff?.state() ?? null);
/** A switch of the app is drawn over its box: a person taps the label. */
const flip = (page: Page, testId: string) => page.getByTestId(testId).click();

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

async function open(page: Page, query: string): Promise<void> {
  await page.goto(`/dev/cliffs?quality=medium&${query}`);
  await expect(page.getByTestId('cliff-truth')).toBeVisible({ timeout: 180_000 });
}

async function findWalls(page: Page): Promise<void> {
  await page.getByTestId('dev-photo').click();
  await expect(page.getByTestId('cliff-photo')).toBeVisible({ timeout: 120_000 });
  await page.getByTestId('dev-places').click();
  await page.getByTestId('cliff-run').click();
  await expect(page.getByTestId('cliff-surface')).toBeVisible({ timeout: 300_000 });
}

test.describe('desktop light', () => {
  // One picture point per page point: the container draws without a graphics card.
  test.use({ viewport: { width: 1100, height: 700 }, deviceScaleFactor: 1 });

  test('the walls are drawn without Claude, then read after a yes', async ({ page }) => {
    const errors = watch(page);
    const store = `flow${Date.now()}`;
    await open(page, `site=grose&store=${store}&theme=light`);
    await expect(page.getByTestId('cliff-truth')).toContainText('not a measurement');
    await findWalls(page);
    await expect(page.getByTestId('cliff-mark')).toContainText('2026-01-15');
    await expect(page.getByTestId('cliff-found-photo')).toBeVisible();
    const drawn = await state(page);
    expect(drawn?.triangles).toBeGreaterThan(100);
    expect(drawn?.skirtTriangles).toBeGreaterThan(10);
    await shot(page, 'found-desktop-light');

    await page.getByTestId('cliff-ask').click();
    await expect(page.getByTestId('cliff-send-question')).toContainText('will leave this computer');
    await shot(page, 'question-desktop-light');
    await page.getByTestId('cliff-send-yes').click();
    await expect(page.getByTestId('cliff-surface')).toContainText('recorded answer', { timeout: 300_000 });
    expect(errors).toEqual([]);
  });

  test('the walls can be seen near and far, and switched off', async ({ page }) => {
    const errors = watch(page);
    await open(page, `site=grose&store=views${Date.now()}&theme=light`);
    await findWalls(page);
    await page.getByTestId('dev-open').click();
    await page.getByTestId('dev-near').click();
    await page.waitForTimeout(20_000);
    await shot(page, 'near-desktop-light');
    await page.getByTestId('dev-far').click();
    await page.waitForTimeout(4000);
    await shot(page, 'far-desktop-light');
    await page.getByTestId('dev-near').click();

    await page.getByTestId('dev-open').click();
    await flip(page, 'cliff-shown');
    await expect.poll(async () => (await state(page))?.shown).toBe(false);
    await expect(page.getByTestId('cliff-mark')).toBeHidden();
    await expect(page.getByTestId('cliff-shown').locator('input')).not.toBeChecked();
    await page.waitForTimeout(3000);
    await shot(page, 'off-desktop-light');
    expect(errors).toEqual([]);
  });

  test('the walls are coloured by how sure', async ({ page }) => {
    const errors = watch(page);
    await open(page, `site=grose&store=sure${Date.now()}&theme=light`);
    await findWalls(page);
    // With a reading the walls have ledges, and there is something to colour.
    await page.getByTestId('cliff-ask').click();
    await page.getByTestId('cliff-send-yes').click();
    await expect(page.getByTestId('cliff-surface')).toContainText('recorded answer', { timeout: 300_000 });
    await page.getByTestId('dev-top').click();
    await flip(page, 'cliff-by-confidence');
    await expect(page.getByTestId('cliff-legend')).toBeVisible();
    await expect.poll(async () => (await state(page))?.byConfidence).toBe(true);
    // A frame without a graphics card takes seconds.
    await page.waitForTimeout(20_000);
    await shot(page, 'confidence-desktop-light');
    expect(errors).toEqual([]);
  });

  test('saved walls come back, are gone when the area changes, and can be removed', async ({ page }) => {
    const errors = watch(page);
    const store = `keep${Date.now()}`;
    await open(page, `site=grose&store=${store}&theme=light`);
    await findWalls(page);
    await page.getByTestId('cliff-save').click();
    await expect(page.getByTestId('cliff-saved')).toBeVisible();
    await open(page, `site=grose&store=${store}&theme=light`);
    await expect(page.getByTestId('cliff-surface')).toBeVisible({ timeout: 180_000 });
    await expect(page.getByTestId('cliff-mark')).toBeVisible();

    await page.getByTestId('dev-other').click();
    await expect(page.getByTestId('cliff-surface')).toBeHidden({ timeout: 180_000 });
    await expect(page.getByTestId('cliff-mark')).toBeHidden();
    expect(await state(page)).toBeNull();
    await shot(page, 'other-area-desktop-light');

    await open(page, `site=grose&store=${store}&theme=light`);
    await page.getByTestId('cliff-remove').click();
    await page.getByTestId('cliff-remove-yes').click();
    await expect(page.getByTestId('cliff-surface')).toBeHidden();
    expect(await state(page)).toBeNull();
    expect(errors).toEqual([]);
  });

  test('a chosen file and a tap on the map fill the steps', async ({ page }) => {
    const errors = watch(page);
    await open(page, 'site=grose&store=tap&reader=none');
    // The photo of the study stays on this computer: the page has no reader.
    await page.getByTestId('cliff-file').setInputFiles(resolve(import.meta.dirname, '../../studies/cliff-from-photo/01-single-photo-depth/inputs/photo.jpg'));
    await expect(page.getByTestId('cliff-photo')).toBeVisible({ timeout: 120_000 });
    await page.getByTestId('cliff-pick-eye').click();
    await expect(page.getByTestId('dev-cliffs')).toHaveAttribute('data-picking', 'yes');
    await page.getByTestId('scene').click({ position: { x: 300, y: 250 } });
    await expect(page.getByTestId('cliff-places')).toContainText('Taken: -33.');
    await expect(page.getByTestId('dev-cliffs')).toHaveAttribute('data-picking', 'no');
    await page.getByTestId('cliff-pick-point').click();
    await page.getByTestId('cliff-photo').click({ position: { x: 100, y: 60 } });
    await expect(page.getByTestId('cliff-pick-help')).toContainText('same point on the map');
    await page.getByTestId('scene').click({ position: { x: 350, y: 300 } });
    await expect(page.getByText('Matched point 1')).toBeVisible();
    await page.waitForTimeout(2000);
    await shot(page, 'places-desktop-light');
    expect(errors).toEqual([]);
  });

  test('at picture quality Low the walls are not drawn and the screen says so', async ({ page }) => {
    await page.goto('/dev/cliffs?quality=low&site=grose&store=low&reader=none');
    await expect(page.getByTestId('cliff-truth')).toBeVisible({ timeout: 180_000 });
    await findWalls(page);
    await expect(page.getByTestId('cliff-map-note')).toContainText('Low');
    expect(await state(page)).toBeNull();
  });
});

test.describe('narrow dark', () => {
  test.use({ viewport: { width: 412, height: 839 } });

  test('the steps and the surface can be read in the dark theme on a narrow window', async ({ page }) => {
    const errors = watch(page);
    await open(page, `site=grose&store=dark${Date.now()}&theme=dark`);
    await findWalls(page);
    await shot(page, 'panel-narrow-dark');
    await page.getByTestId('cliff-surface').scrollIntoViewIfNeeded();
    await shot(page, 'surface-narrow-dark');
    await page.getByTestId('dev-near').click();
    await page.waitForTimeout(4000);
    await shot(page, 'near-narrow-dark');
    expect(errors).toEqual([]);
  });
});
