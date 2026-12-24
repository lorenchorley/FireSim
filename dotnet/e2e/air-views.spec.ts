/**
 * The air views, the comparison of two runs and the playback, on their test pages (Fs.Web/Components/Dev).
 * FS_RUNS: folder with recorded runs katoomba3-standard, katoomba3-fast and katoomba3-high. Without it only the demo engine is tested.
 */
import { expect, test, type Page } from '@playwright/test';

// The recorded ground is large and the container draws it without a graphics card: about one frame per second.
test.setTimeout(300_000);

const shots = process.env.FS_SHOTS;
const recorded = !!process.env.FS_RUNS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/v-${name}.png`, timeout: 120_000 });
};

interface Air {
  __firesimAir?: { sample(n: number): number[][]; particleReport(): { count: number; stepMs: number; fps: number | null; frameP95Ms: number | null; rate: number } | null };
}

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

/** Radio and check boxes of the app are drawn over: the label is what a person taps. */
const pick = (page: Page, testId: string, value: string) => page.getByTestId(testId).locator(`[data-value="${value}"]`).click();
const places = (page: Page): Promise<number[][]> => page.evaluate(() => (window as unknown as Air).__firesimAir!.sample(3000));

const looks = [
  { name: 'phone-light', theme: 'light', size: { width: 412, height: 839 } },
  { name: 'desktop-dark', theme: 'dark', size: { width: 1280, height: 800 } },
];

for (const look of looks) {
  test.describe(look.name, () => {
    test.use({ viewport: look.size });

    test('the moving air follows the height band when a person chooses the air at the ground', async ({ page }) => {
      test.skip(!recorded, 'needs FS_RUNS');
      const errors = watch(page);
      await page.goto(`/dev/air?quality=low&run=katoomba3-standard&theme=${look.theme}`);
      await expect(page.getByTestId('playback-play')).toBeEnabled();
      await page.getByTestId('playback-time').fill('700');
      await page.getByTestId('air-particles-on').click();
      await expect(page.getByTestId('air-rate')).toBeVisible();
      await page.waitForTimeout(3000);
      await shot(page, `particles-all-${look.name}`);
      await pick(page, 'air-band', 'smoke');
      await page.waitForTimeout(3000);
      await shot(page, `particles-smoke-${look.name}`);
      await pick(page, 'air-band', 'ground');
      await page.waitForTimeout(3000);
      await shot(page, `particles-ground-${look.name}`);
      const visible = (await places(page)).filter((p) => p[3]! > 0.05);
      expect(visible.length).toBeGreaterThan(200);
      expect(Math.max(...visible.map((p) => p[4]!))).toBeLessThan(250);
      expect(errors).toEqual([]);
    });

    test('the section shows numbers of the front when the fire spreads', async ({ page }) => {
      test.skip(!recorded, 'needs FS_RUNS');
      const errors = watch(page);
      await page.goto(`/dev/air?quality=low&run=katoomba3-standard&theme=${look.theme}`);
      await expect(page.getByTestId('front-section')).toBeVisible();
      await expect(page.getByTestId('playback-play')).toBeEnabled();
      await page.getByTestId('playback-time').fill('700');
      await expect(page.getByTestId('section-facts')).toContainText('m/s');
      await page.getByTestId('front-section').scrollIntoViewIfNeeded();
      await page.waitForTimeout(1000);
      await shot(page, `section-change-${look.name}`);
      await page.getByTestId('section-change').click();
      await page.waitForTimeout(500);
      await shot(page, `section-whole-${look.name}`);
      expect(errors).toEqual([]);
    });

    test('the comparison shows numbers and patterns when two runs have different cells', async ({ page }) => {
      test.skip(!recorded, 'needs FS_RUNS');
      const errors = watch(page);
      await page.goto(`/dev/compare?quality=low&a=katoomba3-standard&b=katoomba3-high&theme=${look.theme}`);
      await expect(page.getByTestId('compare-table')).toContainText('ha');
      await page.waitForTimeout(1500);
      await shot(page, `compare-arrival-${look.name}`);
      await pick(page, 'compare-kind', 'burnt');
      await page.waitForTimeout(1000);
      await shot(page, `compare-burnt-${look.name}`);
      await pick(page, 'compare-kind', 'wind');
      await page.waitForTimeout(1000);
      await shot(page, `compare-wind-${look.name}`);
      await page.getByTestId('compare-toggle').click();
      await page.waitForTimeout(1000);
      await shot(page, `compare-closed-${look.name}`);
      expect(errors).toEqual([]);
    });
  });
}

test('the playback runs to the end and stops when a person plays a demo run', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/dev/air?quality=low&run=demo&theme=light');
  await expect(page.getByTestId('playback-play')).toBeEnabled();
  await page.getByTestId('playback-speed').selectOption('1200');
  await page.getByTestId('playback-play').click();
  await expect(page.getByTestId('playback-play')).toHaveAccessibleName('Play again', { timeout: 40_000 });
  expect(Number(await page.getByTestId('playback-time').inputValue())).toBe(7200);
  await shot(page, 'playback-demo');
  expect(errors).toEqual([]);
});

test('the page says why there is no moving air when the run holds no air above the ground', async ({ page }) => {
  await page.goto('/dev/air?quality=low&run=demo&theme=light');
  await expect(page.getByTestId('playback-play')).toBeEnabled();
  await page.getByTestId('air-particles-on').click();
  await expect(page.getByTestId('air-particles-why')).toContainText('no air above the ground');
  await expect(page.getByTestId('section-why')).toContainText('no air above the ground');
});

test('the comparison works on the demo engine when the second fire starts elsewhere', async ({ page }) => {
  await page.goto('/dev/compare?quality=low&theme=light');
  await expect(page.getByTestId('compare-table')).toContainText('ha');
});

test('the moving air stands still when a person asked for less movement', async ({ page }) => {
  test.skip(!recorded, 'needs FS_RUNS');
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('/dev/air?quality=low&run=katoomba3-standard&theme=light');
  await expect(page.getByTestId('playback-play')).toBeEnabled();
  await page.getByTestId('air-particles-on').click();
  await page.waitForTimeout(2000);
  const before = await places(page);
  await page.waitForTimeout(1000);
  expect(await places(page)).toEqual(before);
  await shot(page, 'particles-still');
});

/** Not a pass mark: the numbers go into the report with the machine they come from. */
test('the cost of the moving air is written down', async ({ page }) => {
  test.skip(!recorded, 'needs FS_RUNS');
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto('/dev/air?quality=low&run=katoomba3-standard&theme=light');
  await expect(page.getByTestId('playback-play')).toBeEnabled();
  await page.getByTestId('playback-time').fill('600');
  await page.getByTestId('playback-play').click();
  const report = async () => {
    await page.waitForTimeout(10_000);
    const r = await page.evaluate(() => {
      const w = window as unknown as Air & { __firesim?: { view?: { frameStats?(): { fps10: number | null; frameP95Ms: number | null } } } };
      return { air: w.__firesimAir!.particleReport(), map: w.__firesim?.view?.frameStats?.() ?? null };
    });
    return JSON.stringify(r);
  };
  console.log('MEASURE without', await report());
  await page.getByTestId('air-particles-on').click();
  for (const count of ['3000', '8000', '20000']) {
    await pick(page, 'air-count', count);
    console.log(`MEASURE ${count}`, await report());
  }
});
