/**
 * From e2e/air-tool.spec.ts, on lane U5's test page: placing A and B by map taps, Cancel, Swap, a preset,
 * Keep this line, the Map view tab and Turn off. The side view's own picture is checked in the TypeScript specs: the
 * demo engine has no air to draw. Back and Escape belong to the simulation screen (unit test of BackFromAirTool).
 */
import { expect, test, type Page } from '@playwright/test';

/** A point of the ground above the panel and below the sky, as fractions of the view. */
async function tap(page: Page, fx: number, fy: number): Promise<void> {
  const size = page.viewportSize()!;
  await page.mouse.click(size.width * fx, size.height * fy);
}

test('Air slice: place a line by taps, swap it, take a preset, keep it, turn it off', async ({ page }) => {
  test.setTimeout(400_000);
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.goto('/dev/panels?quality=low');
  await expect(page.getByTestId('dev-status')).toHaveText('Ready', { timeout: 120_000 });
  await page.getByTestId('tools-menu').click();
  const air = page.getByTestId('air-panel');
  const live = page.getByTestId('dev-live');
  await expect(air.getByTestId('slice-controls')).toBeVisible();
  await expect(air.getByTestId('slice-swap')).toBeDisabled();
  await expect(air.getByTestId('slice-off')).toBeHidden();

  // Cancel drops a placement and keeps the tool.
  await air.getByTestId('slice-set-a').click();
  await expect(air.getByTestId('slice-place')).toHaveText('Place A here');
  await expect(live).toContainText('Placing the start (A).');
  await air.getByTestId('slice-cancel').click();
  await expect(air.getByTestId('slice-place')).toBeHidden();
  await expect(live).toContainText('Placing cancelled.');

  await air.getByTestId('slice-set-a').click();
  console.log('DIAG', JSON.stringify(await page.evaluate(([fx, fy]) => {
    const [x, y] = [innerWidth * fx!, innerHeight * fy!];
    const e = document.elementFromPoint(x, y)!;
    const host = document.querySelector('[data-testid="scene"]')!;
    return { x, y, w: innerWidth, h: innerHeight, tag: e.tagName, cls: String((e as HTMLElement).className), parent: String(e.parentElement?.className), inHost: host.contains(e) };
  }, [0.3, 0.4])));
  page.on('console', (m) => console.log('PAGE', m.type(), m.text()));
  page.on('websocket', (ws) => ws.on('framesent', (f) => String(f.payload).includes('OnTap') && console.log('TAP SENT')));
  await tap(page, 0.3, 0.4);
  await expect(air.getByTestId('slice-note')).toContainText('The mark shows where A will go.');
  await air.getByTestId('slice-place').click();
  await expect(live).toContainText('Start (A) placed. Now set the end (B).');
  await air.getByTestId('slice-set-b').click();
  await tap(page, 0.75, 0.5);
  await air.getByTestId('slice-place').click();
  await expect(live).toContainText('Line placed.');
  await expect(air.getByTestId('slice-swap')).toBeEnabled();
  await expect(air.getByTestId('slice-off')).toBeVisible();
  await air.getByTestId('slice-swap').click();
  await expect(live).toContainText('A and B swapped.');

  await air.getByTestId('slice-presets-toggle').click();
  await air.getByTestId('slice-preset-along').click();
  await expect(live).toContainText('Slice along the wind, through the fire.');
  await expect(air.getByTestId('slice-keep')).toBeVisible();
  await air.getByTestId('slice-keep').click();
  await expect(live).toContainText('Line kept.');
  await expect(air.getByTestId('slice-keep')).toBeHidden();

  await air.getByTestId('slice-tab-map').click();
  await expect(air.getByTestId('slice-map-tab')).toBeVisible();
  await expect(live).toContainText('Map view: wind arrows and flow lines.');
  await air.getByTestId('slice-tab-side').click();
  await air.getByTestId('slice-off').click();
  await expect(live).toContainText('Slice turned off.');
  await expect(air.getByTestId('slice-off')).toBeHidden();
  await expect(air.getByTestId('slice-swap')).toBeDisabled();
  await air.getByTestId('air-close').click();
  await expect(air).toHaveCount(0);
  expect(errors).toEqual([]);
});
