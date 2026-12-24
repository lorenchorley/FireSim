/**
 * The Data sets screen of .NET (e2e/datasets.spec.ts) on a recorded inventory: the mock engine of .NET has none yet, so
 * the test page /dev/u4 puts tests/fixtures/datasets/katoomba-bundled.json into the run. Not carried over: "Show on map"
 * and the run going on underneath (they need the simulation screen), and the planned data (it needs the data lanes).
 */
import { expect, test, type Page } from '@playwright/test';

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u4-${name}.png` });
};

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

async function open(page: Page, theme: string): Promise<void> {
  await page.goto(`/dev/u4?mock=1&theme=${theme}`);
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await page.getByTestId('dev-datasets-recorded').click();
  await expect(page.getByTestId('datasets-screen')).toBeVisible();
}

test('data sets: summary, filters, sort, detail, copy, Escape and Back one level at a time', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const errors = watch(page);
  await open(page, 'light');
  const screen = page.getByTestId('datasets-screen');
  const rows = screen.locator('[data-testid^=dataset-row-]');
  await expect(rows.first()).toBeVisible();
  const n = await rows.count();
  expect(n).toBeGreaterThan(5);
  await expect(screen.getByTestId('datasets-totals').locator('[data-stat=count] .stat-num')).toHaveText(String(n));
  await expect(screen.getByTestId('origin-mix')).toBeVisible();
  await expect(screen.getByTestId('datasets-summary')).toContainText('Fire grid');
  await expect(screen.getByTestId('storage-result')).toBeAttached();
  expect(await screen.innerText()).not.toMatch(/\b(undefined|NaN|Infinity)\b/);
  await shot(page, 'datasets-light');

  await screen.getByTestId('datasets-filters').getByRole('radio', { name: /^Terrain/ }).check({ force: true });
  await expect(rows).not.toHaveCount(n);
  await expect(screen.getByTestId('dataset-row-terrain')).toBeVisible();
  await screen.getByTestId('datasets-filters').getByRole('radio', { name: /^All/ }).check({ force: true });
  await expect(rows).toHaveCount(n);

  await screen.getByTestId('datasets-sort').click();
  await expect(screen.getByTestId('datasets-sort-menu')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(screen.getByTestId('datasets-sort-menu')).toBeHidden();
  await expect(screen).toBeVisible();
  await screen.getByTestId('datasets-sort').click();
  await screen.getByTestId('datasets-sort-menu').locator('[data-sort=name]').click();
  const titles = await screen.locator('[data-testid^=dataset-row-] .list-title').allInnerTexts();
  expect(titles).toEqual([...titles].sort((a, b) => a.localeCompare(b, 'en')));

  await screen.getByTestId('dataset-row-terrain').click();
  const detail = page.getByTestId('dataset-detail');
  await expect(detail).toBeVisible();
  for (const id of ['dataset-identity', 'dataset-source', 'dataset-space', 'dataset-size', 'dataset-trust', 'dataset-copy']) await expect(detail.getByTestId(id)).toBeVisible();
  expect(await detail.innerText()).not.toMatch(/\b(undefined|NaN|Infinity)\b/);
  await shot(page, 'datasets-detail');

  await detail.getByTestId('copy-details').click();
  await expect(detail.getByTestId('detail-copy-status')).toContainText('Copied');
  expect(await page.evaluate(() => navigator.clipboard.readText())).toContain('Ground height');
  await detail.getByTestId('copy-link-licence').click();
  await expect(detail.getByTestId('open-licence')).toBeVisible();
  expect(await page.evaluate(() => navigator.clipboard.readText())).toMatch(/^https:\/\//);
  await detail.getByTestId('open-licence').click();
  await expect(page.getByTestId('confirm-open-link')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('confirm-open-link')).toHaveCount(0);

  await page.keyboard.press('Escape');
  await expect(detail).toBeHidden();
  await expect(screen.getByTestId('datasets-list-page')).toBeVisible();
  await expect(screen.getByTestId('dataset-row-terrain')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(screen).toHaveCount(0);

  await page.getByTestId('dev-datasets').click();
  await page.getByTestId('dataset-row-terrain').click();
  await expect(detail).toBeVisible();
  await page.goBack();
  await expect(detail).toBeHidden();
  await expect(screen).toBeVisible();
  await page.goBack();
  await expect(screen).toHaveCount(0);

  await page.getByTestId('dev-datasets').click();
  await page.getByTestId('datasets-export').getByTestId('copy-csv').click();
  await expect(page.getByTestId('export-status')).toContainText('Copied');
  const csv = await page.evaluate(() => navigator.clipboard.readText());
  expect(csv.split('\r\n').filter(Boolean)).toHaveLength(n + 1);
  expect(errors).toEqual([]);
});

test('data sets in the dark theme, and before any run', async ({ page }) => {
  const errors = watch(page);
  await open(page, 'dark');
  await shot(page, 'datasets-dark');
  await page.goto('/dev/u4?mock=1&theme=dark');
  await page.getByTestId('dev-datasets').click();
  const screen = page.getByTestId('datasets-screen');
  // No shell registers the data planner yet (ISetupData): the screen says so in the TypeScript's words.
  await expect(screen.getByTestId('datasets-summary')).toContainText('The data plan is not available right now.');
  await expect(screen.getByTestId('datasets-storage')).toContainText('could not be read on this phone');
  await shot(page, 'datasets-empty');
  await page.getByTestId('datasets-close').click();
  await expect(screen).toHaveCount(0);
  expect(errors).toEqual([]);
});
