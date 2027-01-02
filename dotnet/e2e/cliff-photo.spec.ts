/**
 * Cliffs from photos on its test page (/dev/cliffs): the steps of the screen, the question before a photo leaves, the photo's
 * detail on the walls of the 3-D map, save, remove and a change of area. The reader is a recorded answer.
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
  __firesimCliff?: { state(): { shown: boolean; bySight: boolean } | null; shape(): { triangles: number; shrubs: number } };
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

/** A photo, the places, the camera. With `study`, the study's photo; else one drawn from the terrain. */
async function findCamera(page: Page, study = false): Promise<void> {
  await page.getByTestId(study ? 'dev-study' : 'dev-photo').click();
  await expect(page.getByTestId('cliff-photo')).toBeVisible({ timeout: 120_000 });
  await page.getByTestId('dev-places').click();
  await page.getByTestId('cliff-run').click();
  await expect(page.getByTestId('cliff-found-photo')).toBeVisible({ timeout: 300_000 });
}

/** The same, then the reading of the photo after a yes: the walls have its detail. */
async function drawDetail(page: Page, study = false): Promise<void> {
  await findCamera(page, study);
  await page.getByTestId('cliff-ask').click();
  await page.getByTestId('cliff-send-yes').click();
  await expect(page.getByTestId('cliff-surface')).toContainText('recorded answer', { timeout: 300_000 });
  await expect.poll(async () => (await state(page))?.shown, { timeout: 180_000 }).toBe(true);
}

/** The map's camera where the photo's was found (or `far` metres from what it looks at), its field the photo's. */
async function lookAsThePhoto(page: Page, far?: number): Promise<void> {
  await page.getByTestId('dev-view').click();
  await expect(page.getByTestId('dev-cliffs')).toHaveAttribute('data-view', /,/);
  const numbers = (await page.getByTestId('dev-cliffs').getAttribute('data-view'))!.split(',').map(Number);
  await page.evaluate(
    ([v, far]) => {
      const [ex, ey, ez, tx, ty, tz, field] = v as number[];
      const view = (window as unknown as { __firesim: { view: any } }).__firesim.view;
      const length = Math.hypot(ex! - tx!, ey! - ty!, ez! - tz!);
      const k = far ? (far as number) / length : 1;
      const vex = view.u.uVex.value as number;
      const controls = view.rig.controls;
      controls.maxPolarAngle = Math.PI;
      controls.minDistance = 1;
      controls.enableDamping = false;
      controls.target.set(tx!, tz! * vex, -ty!);
      view.camera.position.set(tx! + (ex! - tx!) * k, (tz! + (ez! - tz!) * k) * vex, -(ty! + (ey! - ty!) * k));
      view.camera.fov = (2 * Math.atan(Math.tan((field! * Math.PI) / 360) / view.camera.aspect) * 180) / Math.PI;
      view.camera.updateProjectionMatrix();
      controls.update();
      view.dirty = true;
    },
    [numbers, far] as const,
  );
  // A frame without a graphics card takes seconds.
  await page.waitForTimeout(15_000);
}

const scene = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.getByTestId('scene').screenshot({ path: `${shots}/cliff-${name}.png`, timeout: 180_000 });
};

test.describe('desktop light', () => {
  // One picture point per page point: the container draws without a graphics card.
  test.use({ viewport: { width: 1100, height: 700 }, deviceScaleFactor: 1 });

  test('without a reading nothing is drawn and the screen says so', async ({ page }) => {
    const errors = watch(page);
    await open(page, `site=grose&store=plain${Date.now()}&theme=light`);
    await expect(page.getByTestId('cliff-truth')).toContainText('not a measurement');
    await findCamera(page);
    await expect(page.getByTestId('cliff-nothing')).toContainText('as before');
    await expect(page.getByTestId('cliff-surface')).toBeHidden();
    expect(await state(page)).toBeNull();
    await page.getByTestId('cliff-ask').click();
    await expect(page.getByTestId('cliff-send-question')).toContainText('will leave this computer');
    await shot(page, 'question-desktop-light');
    await page.getByTestId('cliff-send-yes').click();
    await expect(page.getByTestId('cliff-drawn')).toContainText('ledge', { timeout: 300_000 });
    await expect(page.getByTestId('cliff-mark')).toContainText('2026-01-15');
    await shot(page, 'found-desktop-light');
    expect(errors).toEqual([]);
  });

  test("the study photo's detail: on and off from the same camera, near and middle", async ({ page }) => {
    // Seven frames of moved walls and their shrubs without a graphics card took more than the ten minutes of the other tests.
    test.setTimeout(1_200_000);
    const errors = watch(page);
    await open(page, `site=grose&store=pairs${Date.now()}&theme=light`);
    await drawDetail(page, true);
    // The walls are moved out and in by fine triangles of their own, and carry shrubs.
    const shape = await page.evaluate(() => (window as unknown as Cliff).__firesimCliff!.shape());
    console.log(`fine triangles of the moved walls: ${shape.triangles}, shrubs: ${shape.shrubs}`);
    expect(shape.triangles).toBeGreaterThan(0);
    expect(shape.shrubs).toBeGreaterThan(0);
    await page.getByTestId('dev-open').click();
    for (const [name, far] of [['photo-place', undefined], ['middle', 900], ['near', 450]] as const) {
      await lookAsThePhoto(page, far);
      await scene(page, `${name}-on`);
      await page.getByTestId('dev-open').click();
      await flip(page, 'cliff-shown');
      await expect.poll(async () => (await state(page))?.shown).toBe(false);
      await page.getByTestId('dev-open').click();
      await page.waitForTimeout(8000);
      await scene(page, `${name}-off`);
      await page.getByTestId('dev-open').click();
      await flip(page, 'cliff-shown');
      await expect.poll(async () => (await state(page))?.shown).toBe(true);
      await page.getByTestId('dev-open').click();
    }
    await page.getByTestId('dev-open').click();
    await flip(page, 'cliff-by-sight');
    await expect(page.getByTestId('cliff-legend')).toBeVisible();
    await page.getByTestId('dev-open').click();
    await lookAsThePhoto(page);
    await scene(page, 'sight');
    expect(errors).toEqual([]);
  });

  test('saved walls come back, are gone when the area changes, and can be removed', async ({ page }) => {
    const errors = watch(page);
    const store = `keep${Date.now()}`;
    await open(page, `site=grose&store=${store}&theme=light`);
    await drawDetail(page);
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

  test('at picture quality Low the detail is not drawn and the screen says so', async ({ page }) => {
    await page.goto('/dev/cliffs?quality=low&site=grose&store=low');
    await expect(page.getByTestId('cliff-truth')).toBeVisible({ timeout: 180_000 });
    await findCamera(page);
    await page.getByTestId('cliff-ask').click();
    await page.getByTestId('cliff-send-yes').click();
    await expect(page.getByTestId('cliff-map-note')).toContainText('Low', { timeout: 300_000 });
    expect(await state(page)).toBeNull();
  });
});

test.describe('narrow dark', () => {
  test.use({ viewport: { width: 412, height: 839 } });

  test('the steps and the surface can be read in the dark theme on a narrow window', async ({ page }) => {
    const errors = watch(page);
    await open(page, `site=grose&store=dark${Date.now()}&theme=dark`);
    await drawDetail(page);
    await shot(page, 'panel-narrow-dark');
    await page.getByTestId('cliff-surface').scrollIntoViewIfNeeded();
    await shot(page, 'surface-narrow-dark');
    expect(errors).toEqual([]);
  });
});
