/**
 * Cliffs from photos on its test page (/dev/cliffs): the steps of the screen, the question before a photo leaves, the photo's
 * detail on the walls of the 3-D map, save, remove and a change of area. The reader is a recorded answer.
 * FS_SHOTS: folder for pictures.
 */
import { expect, test, type Page } from '@playwright/test';
import { writeFileSync } from 'node:fs';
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

/** The walls of the study photo, looked at one view at a time. Each test stands alone and takes some minutes. */
test.describe('shaped walls', () => {
  test.use({ viewport: { width: 640, height: 400 }, deviceScaleFactor: 1 });

  // The first test of a run draws the walls and saves them; the others load them.
  const store = process.env.FS_CLIFF_STORE ?? 'shaped';

  async function walls(page: Page): Promise<void> {
    await open(page, `site=grose&store=${store}&theme=light`);
    const saved = await page.getByTestId('cliff-mark').waitFor({ timeout: 90_000 }).then(() => true, () => false);
    if (!saved) {
      await drawDetail(page, true);
      await page.getByTestId('cliff-save').click();
      await expect(page.getByTestId('cliff-saved')).toBeVisible();
    }
    await expect.poll(async () => (await state(page))?.shown, { timeout: 180_000 }).toBe(true);
  }

  /** The eye on the line from what the photo shows to where it was taken, `metres` from there. */
  const fromPhoto = (page: Page, metres: number): Promise<void> =>
    page.evaluate((metres) => {
      const view = (window as any).__firesim.view;
      const u = view.scene.getObjectByName('terrain').material.uniforms;
      const [e, f] = [u.uFsEye.value, u.uFsForward.value];
      const to = [e.x + 900 * f.x, e.y + 900 * f.y, e.z + 900 * f.z];
      const field = (2 * Math.atan(0.5 / u.uFsFocal.value.x) * 180) / Math.PI;
      (window as any).__look([to[0] - metres * f.x, to[1] - metres * f.y, to[2] - metres * f.z], to, field);
    }, metres);

  /** Gives the page `__look(eye, to, horizontal field)` in x, y, height. */
  const lookTool = (page: Page): Promise<void> =>
    page.evaluate(() => {
      (window as any).__look = (eye: number[], to: number[], field: number) => {
        const view = (window as any).__firesim.view;
        const vex = view.u.uVex.value as number;
        const controls = view.rig.controls;
        controls.maxPolarAngle = Math.PI;
        controls.minDistance = 1;
        controls.enableDamping = false;
        controls.target.set(to[0], to[2]! * vex, -to[1]!);
        view.camera.position.set(eye[0], eye[2]! * vex, -eye[1]!);
        view.camera.fov = (2 * Math.atan(Math.tan((field * Math.PI) / 360) / view.camera.aspect) * 180) / Math.PI;
        view.camera.updateProjectionMatrix();
        controls.update();
        view.dirty = true;
      };
    });

  /** One whole picture of the map, once the trees are placed. */
  async function picture(page: Page, name: string): Promise<void> {
    await page.waitForFunction(() => {
      const view = (window as any).__firesim.view;
      return !view.vegPending && !view.vegetation?.placing;
    }, null, { timeout: 180_000 });
    const png = await page.evaluate(() => {
      const view = (window as any).__firesim.view;
      view.renderNow();
      view.renderNow();
      return view.renderer.domElement.toDataURL('image/png') as string;
    });
    if (shots) writeFileSync(`${shots}/cliff-${name}.png`, Buffer.from(png.split(',')[1]!, 'base64'));
  }

  async function start(page: Page): Promise<string[]> {
    const errors = watch(page);
    await walls(page);
    await lookTool(page);
    return errors;
  }

  test('near view, the detail on and off', async ({ page }) => {
    const errors = await start(page);
    const shape = await page.evaluate(() => (window as any).__firesimCliff.shape());
    console.log(`fine triangles of the moved walls: ${shape.triangles}, shrubs: ${shape.shrubs}`);
    expect(shape.triangles).toBeGreaterThan(0);
    await fromPhoto(page, 450);
    await picture(page, 'near-on');
    await page.evaluate(() => (window as any).__firesimCliff.shown(false));
    await picture(page, 'near-off');
    expect(errors).toEqual([]);
  });

  test('the walls by sight', async ({ page }) => {
    const errors = await start(page);
    await page.evaluate(() => (window as any).__firesimCliff.bySight(true));
    await fromPhoto(page, 900);
    await picture(page, 'sight');
    expect(errors).toEqual([]);
  });

  test('shrubs near by, before the fire, while it burns and after', async ({ page }) => {
    const errors = await start(page);
    // The shrub with the most others around it, seen from 20 m on the side of the photo's eye.
    await page.evaluate(() => {
      const { view } = (window as any).__firesim;
      const count = (window as any).__firesimCliff.shape().shrubs as number;
      const group = view.scene.getObjectByName('cliff-shrubs');
      const data = group.children[0].material.uniforms.uPlantPlace.value.image.data as Float32Array;
      const all = Array.from({ length: count }, (_, i) => [data[4 * i]!, data[4 * i + 1]!, data[4 * i + 2]!]);
      const around = all.map((p) => all.filter((q) => Math.hypot(p[0]! - q[0]!, p[1]! - q[1]!, p[2]! - q[2]!) < 10).length);
      const at = all[around.indexOf(Math.max(...around))]!;
      const e = view.scene.getObjectByName('terrain').material.uniforms.uFsEye.value;
      const d = Math.hypot(e.x - at[0]!, e.y - at[1]!);
      (window as any).__shrub = at;
      (window as any).__look([at[0]! + ((e.x - at[0]!) * 22) / d, at[1]! + ((e.y - at[1]!) * 22) / d, at[2]! + 5], [at[0], at[1], at[2]! + 1], 55);
    });
    await picture(page, 'shrubs-before');
    // A made-up fire over the 60 m around that shrub: only the shrubs read it here, the ground does not show it.
    const burn = (ago: number) =>
      page.evaluate((ago) => {
        const { view } = (window as any).__firesim;
        const at = (window as any).__shrub as number[];
        const grid = view.fuel.grid;
        const n = grid.nx * grid.ny;
        const burnState = new Uint8Array(n);
        const arrivalTime = new Float32Array(n).fill(Infinity);
        for (let k = 0; k < n; k++) {
          if (Math.hypot(grid.x0 + (k % grid.nx) * grid.cellSize - at[0]!, grid.y0 + Math.floor(k / grid.nx) * grid.cellSize - at[1]!) > 60) continue;
          burnState[k] = 1;
          arrivalTime[k] = 5000 - ago;
        }
        const all = (v: number) => new Float32Array(n).fill(v);
        view.displayTime = view.timeFrom = view.timeTo = 5000;
        const fire = { grid, burnState, arrivalTime, spreadDir: all(0), ros: all(0.5), intensity: all(3000), flameHeight: all(3) };
        view.snap = { fire, time: 5000, atmosphere: null, spotFires: [], stats: null, layers: null, moisture: null, fireWind: null };
      }, ago);
    await burn(40);
    await picture(page, 'shrubs-burning');
    await burn(600);
    await picture(page, 'shrubs-after');
    expect(errors).toEqual([]);
  });

  test('the time of one picture, without and with the shape and the shrubs', async ({ page }) => {
    const errors = await start(page);
    await fromPhoto(page, 900);
    await picture(page, 'middle');
    const times = await page.evaluate(() => {
      const { view } = (window as any).__firesim;
      const cliff = (window as any).__firesimCliff;
      const ground = view.scene.getObjectByName('terrain').geometry;
      cliff.shown(false);
      const whole = ground.getIndex();
      cliff.shown(true);
      const kept = ground.getIndex();
      const fine = view.scene.getObjectByName('cliff-relief');
      const shrubs = view.scene.getObjectByName('cliff-shrubs');
      const gl = view.renderer.getContext() as WebGL2RenderingContext;
      const pixel = new Uint8Array(4);
      view.renderer.info.autoReset = false;
      const one = () => {
        view.renderer.info.reset();
        const t0 = performance.now();
        view.renderNow();
        gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
        return [performance.now() - t0, view.renderer.info.render.triangles as number];
      };
      const measure = (name: string, paint: boolean, shape: boolean, bushes: boolean) => {
        cliff.shown(paint);
        ground.setIndex(shape ? kept : whole);
        fine.visible = shape;
        shrubs.visible = bushes;
        one(); // the first picture of a state also prepares it
        const five = [one(), one(), one(), one(), one()].sort((a, b) => a[0]! - b[0]!);
        return `${name}: ${Math.round(five[2]![0]!)} ms, ${five[2]![1]} triangles`;
      };
      const out = [
        measure('nothing from the photo', false, false, false),
        measure('paint only', true, false, false),
        measure('paint and shape', true, true, false),
        measure('paint, shape and shrubs', true, true, true),
        measure('nothing from the photo, again', false, false, false),
      ];
      view.renderer.info.autoReset = true;
      return out;
    });
    console.log(times.join('\n'));
    expect(errors).toEqual([]);
  });
});
