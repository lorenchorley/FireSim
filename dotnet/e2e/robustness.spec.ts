/** The tests of e2e/robustness.spec.ts about Setup and its storage, on the .NET screens. */
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice } from '../../e2e/helpers';
import { APP, AREA_ID, areaStored, refuseDeletes, removeArea, saveArea } from './doors';

test('a double tap on Build makes one simulation and does not cancel its own build', async ({ page }) => {
  await page.goto(`/?${APP}&theme=light`);
  await acceptNotice(page);
  await page.getByTestId('build').dblclick();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 60_000 });
  await page.waitForTimeout(1500);
  await expect(page.getByTestId('sim')).toHaveCount(1);
  await expect(page.getByTestId('setup')).toHaveCount(0);
  await expect(page.getByTestId('building')).toHaveCount(0);
});

test('the Setup form and the accepted notice come back after a reload', async ({ page }) => {
  await page.goto(`/?${APP}&theme=light`);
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

test('Setup: typing coordinates re-plans the data: a place away from the demo sites needs a download and does not work offline', async ({ page }) => {
  await page.goto(`/?${APP}&theme=light`);
  await acceptNotice(page);
  const plan = page.getByTestId('plan-total');
  await page.getByTestId('site-katoomba').click();
  await expect(plan).toContainText('Works offline: yes'); // the bundled demo site needs nothing
  await page.waitForTimeout(800); // the plan has settled: nothing else is about to re-plan it
  await page.getByTestId('manual-coords').fill('-33.70, 149.86');
  await expect(plan).toContainText(/≈ [\d.]+ (KB|MB|GB) to download/); // not "Nothing to download"
  await expect(plan).toContainText('Works offline: no');
  await expect(page.getByTestId('plan-terrain')).toContainText(/Live/);
  // And back: another demo site is bundled again.
  await page.getByTestId('site-katoomba').click();
  await expect(plan).toContainText('Works offline: yes');
});

test('storage: deleting a saved area asks first (Cancel, Escape and Back keep it); Delete removes that area and its items and nothing else, in Setup and in the Data sets screen', async ({ page }) => {
  test.setTimeout(180_000);
  await page.goto(`/?${APP}&theme=light`);
  await acceptNotice(page);
  await saveArea(page);
  expect(await areaStored(page)).toEqual({ meta: true, items: 7 });
  await page.reload();
  await expect(page.getByTestId('setup')).toBeVisible();
  const del = page.getByTestId(`delete-pack-${AREA_ID}`);
  await del.scrollIntoViewIfNeeded();
  await expect(del).toBeVisible({ timeout: 15_000 });

  // Setup: Cancel, Escape and Back each keep it.
  await del.click();
  const dialog = page.getByTestId('confirm-dialog');
  await expect(dialog).toContainText('E2E test area');
  await expect(page.getByTestId('confirm-cancel')).toBeFocused();
  await page.getByTestId('confirm-cancel').click();
  await expect(dialog).toHaveCount(0);
  await del.click();
  await expect(dialog).toBeVisible(); // the host opens it: a key or Back pressed before that is not for the dialog
  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await del.click();
  await expect(dialog).toBeVisible();
  await page.goBack();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByTestId('setup')).toBeVisible();
  expect(await areaStored(page)).toEqual({ meta: true, items: 7 });

  // Data sets screen (outside a run): the same; Cancel keeps, Delete removes this area only.
  await page.getByTestId('open-datasets').click();
  const screen = page.getByTestId('datasets-screen');
  const dsDel = screen.getByTestId(`delete-pack-${AREA_ID}`);
  await expect(dsDel).toBeVisible({ timeout: 15_000 });
  await dsDel.scrollIntoViewIfNeeded();
  await dsDel.click();
  await expect(page.getByTestId('confirm-delete-pack')).toBeVisible();
  await page.getByTestId('confirm-cancel').click();
  expect(await areaStored(page)).toEqual({ meta: true, items: 7 });
  await dsDel.click();
  await page.getByTestId('confirm-ok').click();
  await expect(screen.getByTestId('storage-result')).toContainText(/Deleted/, { timeout: 15_000 });
  expect(await areaStored(page)).toEqual({ meta: false, items: 0 });
  await expect(screen.getByTestId(`delete-pack-${AREA_ID}`)).toHaveCount(0);
});

test('storage: when the phone refuses to delete a saved area or a stored copy, Setup says so (it never reports a delete that did not happen)', async ({ page }) => {
  test.setTimeout(120_000);
  await page.goto(`/?${APP}&theme=light`);
  await acceptNotice(page);
  await saveArea(page);
  await page.reload();
  await expect(page.getByTestId('setup')).toBeVisible();
  const del = page.getByTestId(`delete-pack-${AREA_ID}`);
  await del.scrollIntoViewIfNeeded();
  await expect(del).toBeVisible({ timeout: 15_000 });
  // The device refuses every delete from now on (a full or damaged store).
  await refuseDeletes(page, true);
  await del.click();
  await page.getByTestId('confirm-ok').click();
  await expect(page.getByText(/Could not delete .E2E test area/)).toBeVisible({ timeout: 10_000 });
  await expect(page.getByText(/^Deleted /)).toHaveCount(0);
  expect(await areaStored(page)).toEqual({ meta: true, items: 7 });
});

// The store is that of the host, not of the page: leave nothing for the next test.
test.afterEach(async ({ page }) => {
  await refuseDeletes(page, false);
  await removeArea(page);
});
