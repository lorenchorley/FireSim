/**
 * Every place opens as itself, with the real builder and engine and nothing from the network: the nine demo areas with a
 * weather preset, those that have one with a historic day, and one's own coordinates. In a released version every area with
 * a historic day opened Katoomba. So the ground itself is checked, not its name: each height must be the one that the
 * TypeScript builder gives for this place.
 */
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import { DEMO_SITES } from '../../src/data/demoSites';
import { REPLAYS } from '../../src/scenario/replays';

const shots = process.env.FS_SHOTS;
test.use({ deviceScaleFactor: 1 }); // the ground is drawn without a graphics card here: seven times fewer pixels, the same checks

interface Place {
  name: string;
  centre: { lat: number; lon: number };
  demoSiteId?: string;
  replayId?: string;
}
interface Reference {
  source: string;
  cells: number;
  sha256: string;
  weatherKind: string;
  startTime?: number;
  weather?: string;
}

const withPreset: Place[] = DEMO_SITES.map((s) => ({ name: s.id, centre: s.centre, demoSiteId: s.id }));
const withDay: Place[] = REPLAYS.map((r) => ({ name: `${r.site} on ${r.date}`, centre: DEMO_SITES.find((s) => s.id === r.site)!.centre, demoSiteId: r.site, replayId: r.id }));
/** Inside the bundled square of the Grose valley, about 1 km from its centre: the bundled ground and photo serve it. */
const own: Place = { name: 'own place near Blackheath', centre: { lat: -33.625, lon: 150.34 } };
/** Not in the square of any demo area: without the network there is no ground for it, so the app must say that its own is made up. */
const far: Place = { name: 'own place near Goulburn', centre: { lat: -34.75, lon: 149.72 } };
const noDay = DEMO_SITES.filter((s) => !REPLAYS.some((r) => r.site === s.id));

let reference: Record<string, Reference>;
test.beforeAll(() => {
  test.setTimeout(180_000);
  const places = JSON.stringify([...withPreset, ...withDay, own, far]);
  reference = JSON.parse(execFileSync(process.env.NODE22 ?? process.execPath, [join(import.meta.dirname, 'areas-reference.mjs'), places], { encoding: 'utf8', maxBuffer: 1 << 24 }).trim().split('\n').at(-1)!);
});

interface Hook {
  view: { groundState(): { imagery: boolean } };
  scenario: {
    origin: { lat: number; lon: number };
    startTime: number;
    terrain: { source: string; elevation: Float32Array; grid: { nx: number; ny: number } };
    weather: { kind: string; hours: { time: number; temperature: number; relativeHumidity: number; windSpeed10: number; windDir10: number }[] };
  };
  snapshot?: unknown;
}

async function setup(page: Page): Promise<void> {
  await page.addInitScript(() => localStorage.setItem('firesim.settings', JSON.stringify({ pictureQuality: 'low' }))); // as wind-detail.spec.ts does: the ground is the same
  // The photo of the ground is cut out of the area's square (src/ui/imagery.ts): note which file. The cards of Setup only show theirs.
  await page.addInitScript(() => {
    const cut: string[] = ((window as unknown as { __cut: string[] }).__cut = []);
    const draw = CanvasRenderingContext2D.prototype.drawImage as (...a: unknown[]) => void;
    CanvasRenderingContext2D.prototype.drawImage = function (this: CanvasRenderingContext2D, ...a: unknown[]) {
      if (a.length === 9 && a[0] instanceof HTMLImageElement) cut.push(a[0].src);
      draw.apply(this, a);
    } as typeof CanvasRenderingContext2D.prototype.drawImage;
  });
  await page.goto('/?debug=1&theme=light');
  await page.getByTestId('accept-notice').click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await expect(online).not.toBeChecked();
}

/** Builds what the form says and compares the ground, the photo and its credit with the place. */
async function openAndCheck(page: Page, place: Place, site: string | null): Promise<void> {
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 60_000 });
  await expect.poll(() => page.evaluate(() => !!(window as unknown as { __firesim?: Hook }).__firesim?.snapshot), { timeout: 90_000 }).toBe(true);
  const got = await page.evaluate(async () => {
    const { scenario: s, view } = (window as unknown as { __firesim: Hook }).__firesim;
    const sha = async (b: BufferSource): Promise<string> => [...new Uint8Array(await crypto.subtle.digest('SHA-256', b))].map((x) => x.toString(16).padStart(2, '0')).join('');
    const e = s.terrain.elevation;
    return {
      origin: s.origin,
      source: s.terrain.source,
      cells: e.length,
      low: Math.round(e.reduce((a, b) => Math.min(a, b))),
      high: Math.round(e.reduce((a, b) => Math.max(a, b))),
      sha256: await sha(e.slice()),
      startTime: s.startTime,
      weatherKind: s.weather.kind,
      weather: await sha(new TextEncoder().encode(JSON.stringify(s.weather.hours.map((h) => [h.time, h.temperature, h.relativeHumidity, h.windSpeed10, h.windDir10])))),
      photo: view.groundState().imagery,
      cut: (window as unknown as { __cut: string[] }).__cut.filter((u) => u.endsWith('/imagery.jpg')),
    };
  });
  const photos = got.cut.map((u) => u.split('/').slice(-3).join('/'));
  const credit = (await page.getByTestId('map-credit').textContent())?.trim() ?? '';
  console.log(`AREA | ${place.name} | ${got.low} to ${got.high} m | ${got.cells} cells | ${got.source} | photo ${got.photo ? photos.join(' ') : 'none'} | ${credit}`);
  if (shots) await page.screenshot({ path: `${shots}/area-${place.name.replace(/\W+/g, '-')}.png` });

  const want = reference[place.name]!;
  expect(got.origin).toEqual(place.centre);
  if (site) expect(want.source).toContain(`'${site}'`);
  else for (const s of DEMO_SITES) expect(want.source).not.toContain(`'${s.id}'`);
  expect({ source: got.source, cells: got.cells, sha256: got.sha256 }).toEqual({ source: want.source, cells: want.cells, sha256: want.sha256 });
  expect(got.weatherKind).toBe(want.weatherKind);
  if (place.replayId) expect({ startTime: got.startTime, weather: got.weather }).toEqual({ startTime: want.startTime, weather: want.weather });
  if (!site) {
    expect({ photo: got.photo, photos }).toEqual({ photo: false, photos: [] });
    return;
  }
  expect(got.photo).toBe(true);
  expect(photos).toEqual([`demo/${site}/imagery.jpg`]);
  expect(credit).toContain('Spatial Services');
}

for (const place of withPreset) {
  test(`preset: ${place.name} opens on its own ground, with its own photo`, async ({ page }) => {
    test.setTimeout(240_000);
    await setup(page);
    await page.getByTestId(`site-${place.demoSiteId}`).click();
    await openAndCheck(page, place, place.demoSiteId!);
  });
}

for (const place of withDay) {
  test(`historic day: ${place.name} opens on its own ground, with the weather of that day`, async ({ page }) => {
    test.setTimeout(240_000);
    await setup(page);
    // The way of the fault: the weather source first, then the area. The day must follow the area.
    await page.getByTestId('weather-source').getByRole('radio', { name: 'Historic fire' }).check();
    await page.getByTestId(`site-${place.demoSiteId}`).click();
    await expect(page.getByTestId(`replay-${place.replayId}`)).toHaveAttribute('aria-checked', 'true');
    await openAndCheck(page, place, place.demoSiteId!);
  });
}

test('own coordinates open on the ground of that place, not on a demo area centre', async ({ page }) => {
  test.setTimeout(240_000);
  await setup(page);
  await page.getByTestId('manual-coords').fill(`${own.centre.lat}, ${own.centre.lon}`);
  const use = page.getByTestId('manual-use');
  await expect(page.getByTestId('manual-fix')).toBeVisible();
  if (await use.isVisible()) await use.click();
  await openAndCheck(page, own, 'grose');
});

test('own coordinates far from every demo area, without the network: the made-up ground says that it is not the real place', async ({ page }) => {
  test.setTimeout(240_000);
  await setup(page);
  await page.getByTestId('manual-coords').fill(`${far.centre.lat}, ${far.centre.lon}`);
  await expect(page.getByTestId('manual-fix')).toBeVisible();
  const use = page.getByTestId('manual-use');
  if (await use.isVisible()) await use.click();
  await openAndCheck(page, far, null);
  await page.getByTestId('tab-stats').click();
  const said = page.getByTestId('data-used').getByText('SYNTHETIC TERRAIN is used (not the real place)').first();
  await said.scrollIntoViewIfNeeded();
  await expect(said).toBeVisible();
  if (shots) await page.screenshot({ path: `${shots}/area-far-warning.png` });
});

for (const site of noDay) {
  test(`historic day: ${site.id} has none, and says so instead of opening another area`, async ({ page }) => {
    await setup(page);
    await page.getByTestId('weather-source').getByRole('radio', { name: 'Historic fire' }).check();
    await page.getByTestId(`site-${site.id}`).click();
    await expect(page.getByTestId('no-day-here')).toBeVisible();
    await page.getByTestId('build').click({ force: true });
    await expect(page.getByTestId('building')).toHaveCount(0);
    await expect(page.getByTestId('setup')).toBeVisible();
  });
}
