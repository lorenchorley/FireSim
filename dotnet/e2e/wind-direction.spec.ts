/**
 * From e2e/wind-direction.spec.ts, on lane U5's test page: the dial, the When choices and the status lines, Apply (the list
 * entry and the announcement), a typed time, Remove. What the engine then does with the wind belongs to the simulation screen.
 */
import { expect, test } from '@playwright/test';
import { WIND_HINT } from '../../src/ui/screens/sim/windPanelModel';

test('Wind direction: hold or turn, a typed time, the list and Remove', async ({ page }) => {
  test.setTimeout(400_000);
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.goto('/dev/panels?map=2d');
  await expect(page.getByTestId('dev-status')).toHaveText('Ready', { timeout: 120_000 });
  await page.getByTestId('dev-wind').click();
  const panel = page.getByTestId('wind-panel');
  await expect(panel).toContainText(WIND_HINT);
  const apply = panel.getByTestId('apply-wind');

  // A dial left on the wind holds it; turned away from it, it turns it.
  await expect(apply).toHaveText(/^Hold wind from /);
  const dial = panel.getByRole('slider');
  await dial.focus();
  for (let i = 0; i < 6; i++) await page.keyboard.press('ArrowRight');
  await expect(apply).toHaveText(/^Turn wind to /);
  await expect(panel.getByTestId('wind-status')).toContainText('Before the change: from ');
  await expect(panel.getByTestId('wind-status')).toContainText('Starts turning at ');

  // A typed time that cannot be read turns Apply off and says why.
  await panel.getByTestId('wind-when').locator('input[value="at"]').check();
  const time = panel.getByTestId('wind-time');
  await expect(time).toBeVisible();
  await time.fill('');
  await expect(panel.getByTestId('wind-time-msg')).toHaveText('Enter a time such as 14:35.');
  await expect(apply).toBeDisabled();
  await panel.getByTestId('wind-when').locator('input[value="now"]').check();

  await apply.click();
  const list = panel.getByTestId('wind-list');
  await expect(list.getByRole('listitem')).toHaveCount(1);
  await expect(page.getByTestId('dev-live')).toContainText('Wind direction change set.');
  await list.getByRole('button', { name: /^Remove the wind change to / }).click();
  await expect(list.getByRole('listitem')).toHaveCount(0);
  await expect(page.getByTestId('dev-live')).toContainText('Wind change removed.');
  expect(errors).toEqual([]);
});
