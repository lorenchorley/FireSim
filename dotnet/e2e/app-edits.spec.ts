/**
 * A fuel brush edit and a spot fire in the past, play on, and the spot fire taken away again.
 * The steps of the end of app.spec.ts (which says why they are apart), on the same fire. The 3-D picture is not drawn (app-kit.ts).
 */
import { expect, test } from '../../e2e/fixtures';
import { jumpWithPopover, pickTool, session } from '../../e2e/helpers';
import { ESCARPMENT, escarpmentRun, flyTo, pause, playUntil } from './app-kit';

test('real engine end to end: edits and a spot fire in the past, then undone', async ({ page }) => {
  test.setTimeout(400_000);
  const { D, done } = await escarpmentRun(page);
  await jumpWithPopover(page, 7200);
  await expect.poll(async () => (await session(page)).viewTime, { timeout: 200_000 }).toBe(7200); // (computed, then shown)
  await jumpWithPopover(page, 3600);
  await expect.poll(async () => (await session(page)).viewTime).toBe(3600);
  const rewound = await session(page);

  // ── A fuel brush edit (a fresh bulldozer line: no fuel) ahead of the fire, in the past → the worker rewinds ──
  await pickTool(page, 'fuel');
  await page.getByTestId('fuel-nofuel').click();
  await flyTo(page, ESCARPMENT[0] + 900, ESCARPMENT[1] - 500, 2500);
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('apply-fuel').click();
  await expect(page.getByTestId('fuel-panel')).toContainText('Your fuel changes');
  await page.getByTestId('fuel-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect.poll(async () => (await session(page)).fuelEdits).toBe(1);

  // ── A spot fire ahead of the main fire ──
  await pickTool(page, 'fire');
  await page.getByTestId('fire-origin').getByRole('radio', { name: 'Spot fire' }).check({ force: true });
  await flyTo(page, ESCARPMENT[0] + 1500, ESCARPMENT[1] - 1200, 2500);
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await expect(page.getByTestId('fire-panel')).toContainText('Spot fire ahead');
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect.poll(async () => (await session(page)).ignitions).toEqual(['observed', 'spot']);

  // ── Play on from the edit: the re-run passes the old head and the fire keeps growing ──
  const after = await playUntil(page, 7800, D);
  expect(after.area).toBeGreaterThan(rewound.area);
  await pause(page);

  // ── Undo the spot fire (a wrong mark): the worker re-runs from its time without it ──
  await pickTool(page, 'fire');
  await page.getByTestId('fire-panel').getByTestId('remove-ignition').last().click();
  await expect(page.getByTestId('fire-panel')).not.toContainText('Spot fire ahead');
  await expect.poll(async () => (await session(page)).ignitions).toEqual(['observed']);
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect.poll(async () => (await session(page)).headTime, { timeout: 60_000 }).toBeGreaterThanOrEqual(7800);
  await done();
});
