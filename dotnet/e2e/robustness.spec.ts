/** The tests of e2e/robustness.spec.ts about Setup and its storage, on the .NET screens. */
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice } from '../../e2e/helpers';

test('a double tap on Build makes one simulation and does not cancel its own build', async ({ page }) => {
  await page.goto('/?mock=1&debug=1&theme=light');
  await acceptNotice(page);
  await page.getByTestId('build').dblclick();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 60_000 });
  await page.waitForTimeout(1500);
  await expect(page.getByTestId('sim')).toHaveCount(1);
  await expect(page.getByTestId('setup')).toHaveCount(0);
  await expect(page.getByTestId('building')).toHaveCount(0);
});

test('the Setup form and the accepted notice come back after a reload', async ({ page }) => {
  await page.goto('/?mock=1&theme=light');
  await acceptNotice(page);
  await page.getByTestId('site-grose').click();
  await page.getByTestId('extent').getByRole('radio', { name: '3 km' }).check({ force: true });
  await page.waitForTimeout(500);
  await page.reload();
  await expect(page.getByTestId('setup')).toBeVisible();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await expect(page.getByTestId('site-grose')).toHaveAttribute('aria-checked', 'true');
  await expect(page.getByTestId('extent').getByRole('radio', { name: '3 km' })).toBeChecked();
});

// Not run: these need ISetupData (the data planner and the storage of saved areas are not ported yet).
test.fixme('Setup: typing coordinates re-plans the data: a place away from the demo sites needs a download and does not work offline', () => {});
test.fixme('storage: deleting a saved area asks first (Cancel, Escape and Back keep it); Delete removes that area and its items and nothing else', () => {});
test.fixme('storage: when the phone refuses to delete a saved area or a stored copy, Setup says so', () => {});
