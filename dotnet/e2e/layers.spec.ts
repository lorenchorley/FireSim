/**
 * From e2e/layers.spec.ts, on lane U5's test page with the demo engine: every catalog layer once, availability, (i), radio
 * heat maps, the Plain map type, remembered choices and Reset. The ground and GPU checks need the screen's test hook and
 * stay in the TypeScript spec until the .NET screen has one.
 */
import { expect, test, type Page } from '@playwright/test';
import { LAYER_CATALOG } from '../../src/render/layerCatalog';
import { SCENE_WITH_SETTINGS } from '../../src/ui/screens/sim/layersModel';

async function openPage(page: Page): Promise<void> {
  await page.goto('/dev/panels?quality=low');
  await expect(page.getByTestId('dev-status')).toHaveText('Ready', { timeout: 120_000 });
}

const saved = (page: Page) => page.evaluate(() => JSON.parse(localStorage.getItem('firesim.layers') ?? 'null') as { layers?: Record<string, unknown>; plainGround?: boolean } | null);

test('Layers panel: every catalog layer once, availability, (i), radio heat maps, plain ground, remembered choices, reset', async ({ page }) => {
  test.setTimeout(400_000);
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await openPage(page);
  await page.getByTestId('dev-layers').click();
  const panel = page.getByTestId('layers-panel');
  await expect(panel).toBeVisible();

  for (const l of LAYER_CATALOG) {
    if (l.scene === 'imagery') await expect(panel.locator(`[data-maptype="photo"][data-layer="${l.id}"]`)).toHaveCount(1);
    else if (SCENE_WITH_SETTINGS.has(l.scene!)) await expect(panel.locator(`.lp-switch[data-layer="${l.id}"]`)).toHaveCount(1);
    else if (l.scene) await expect(panel.locator(`.lp-tile[data-layer="${l.id}"]`)).toHaveCount(1);
    if (l.heat) {
      await expect(panel.locator(`.lp-heat[data-layer="${l.id}"]`)).toHaveCount(1);
      await expect(panel.getByTestId(`overlay-${l.heat.overlay}`)).toHaveCount(1);
    }
  }
  await expect(panel.getByTestId('legend')).toHaveCount(0);

  const fireGroup = panel.getByTestId('layer-group-fire-and-weather');
  await expect(fireGroup).toHaveAttribute('aria-expanded', 'false');
  await fireGroup.click();
  await expect(panel.locator('.lp-heat[data-layer="arrival"]')).toContainText('Needs a fire: mark one first');
  await panel.getByTestId('overlay-arrival').click();
  await expect(panel.getByTestId('overlay-arrival')).toHaveAttribute('aria-pressed', 'false');
  await expect(panel.getByTestId('heat-info-arrival')).toBeVisible();
  await fireGroup.click();

  await panel.getByTestId('layer-info-btn-roads').click();
  const info = panel.getByTestId('layer-info-tiles');
  await expect(info).toBeVisible();
  for (const k of ['What it shows', 'Why it matters', 'Where the data come from', 'How fine', 'How it is drawn', 'Available here']) await expect(info).toContainText(k);
  await panel.getByTestId('layer-info-btn-roads').click();
  await expect(info).toBeHidden();

  const flames = panel.getByTestId('layer-flames');
  await expect(flames).toHaveAttribute('aria-pressed', 'true');
  await flames.click();
  await expect(flames).toHaveAttribute('aria-pressed', 'false');

  await panel.getByTestId('overlay-slope').click();
  await expect(panel.getByTestId('overlay-slope')).toHaveAttribute('aria-pressed', 'true');
  await expect(panel.getByTestId('legend')).toHaveCount(1);
  await panel.getByTestId('overlay-aspect').click();
  await expect(panel.getByTestId('overlay-slope')).toHaveAttribute('aria-pressed', 'false');
  await expect(panel.getByTestId('overlay-aspect')).toHaveAttribute('aria-pressed', 'true');
  await panel.getByTestId('overlay-aspect').click();
  await expect(panel.getByTestId('legend')).toHaveCount(0);

  await panel.getByTestId('maptype-plain').click();
  await expect(panel.getByTestId('maptype-plain')).toHaveAttribute('aria-checked', 'true');
  await panel.getByTestId('overlay-slope').click();

  await expect.poll(async () => (await saved(page))?.layers?.overlay).toBe('slope');
  expect((await saved(page))?.plainGround).toBe(true);
  expect((await saved(page))?.layers?.flames).toBe(false);

  // A new run: the choices come back, and the heat map is on the map with its legend.
  await openPage(page);
  await expect(page.getByTestId('map-legend')).toContainText('Slope');
  await page.getByTestId('dev-layers').click();
  await expect(panel.getByTestId('overlay-slope')).toHaveAttribute('aria-pressed', 'true');
  await expect(panel.getByTestId('layer-flames')).toHaveAttribute('aria-pressed', 'false');
  await expect(panel.getByTestId('maptype-plain')).toHaveAttribute('aria-checked', 'true');

  await panel.getByTestId('layers-reset').click();
  await expect(panel.getByTestId('layer-flames')).toHaveAttribute('aria-pressed', 'true');
  await expect(panel.getByTestId('overlay-slope')).toHaveAttribute('aria-pressed', 'false');
  await expect.poll(() => saved(page)).toBeNull();
  expect(errors).toEqual([]);
});
