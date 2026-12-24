/**
 * The speed test of .NET (e2e/speed-test.spec.ts) from the test page /dev/u4: the .NET kernels run off the screen's thread,
 * the words, the copied text, closing and hiding mid-test. Not carried over: the worker checks (.NET uses no web worker),
 * the button off while a run plays and the "a test changes no result" run (both need the simulation screen).
 */
import { expect, test, type Page } from '@playwright/test';

const shots = process.env.FS_SHOTS;
const BAD = /\b(undefined|NaN|Infinity|null)\b|\[object/;
const norm = (s: string): string => s.replace(/[\u00a0\u2009\u202f]/g, ' ').replace(/\s+/g, ' ').trim();
const screen = (page: Page) => page.getByTestId('debug-stats');
const button = (page: Page) => page.getByTestId('speed-test');
const status = (page: Page) => page.getByTestId('speed-test-status');
const row = (page: Page) => page.locator('[data-testid=debug-group-canDo-body] [data-row=speed-test] .mc-fact-value');

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

async function openGroup(page: Page): Promise<void> {
  const toggle = page.getByTestId('debug-group-canDo');
  if ((await toggle.getAttribute('aria-expanded')) !== 'true') await toggle.click();
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await button(page).scrollIntoViewIfNeeded();
}

async function open(page: Page): Promise<void> {
  await page.goto('/dev/u4?mock=1&theme=light');
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await page.getByTestId('dev-debug-stats').click();
  await expect(screen(page)).toBeVisible();
  await openGroup(page);
}

test('the speed test: about two seconds, both numbers, the same in the copied text, nothing pops up', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const errors = watch(page);
  await open(page);
  await expect(row(page)).toHaveText('Not run yet. Takes about 2 seconds.');
  await expect(button(page)).toBeEnabled();
  await expect(button(page)).toHaveText('Run the speed test');
  await expect(status(page)).toHaveAttribute('aria-live', 'polite');
  await expect(status(page)).toHaveText('');
  expect((await button(page).boundingBox())!.height).toBeGreaterThanOrEqual(40);

  const t0 = Date.now();
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await expect(button(page)).toBeDisabled();
  await expect(status(page)).toContainText('Done', { timeout: 60_000 });
  expect(Date.now() - t0).toBeGreaterThan(1800);
  await expect(button(page)).toBeEnabled();
  const result = norm(await row(page).innerText());
  expect(result).toMatch(/^Air kernel [\d.]+ million cell updates a second \(/);
  expect(result).toMatch(/Memory copy [\d.]+ GB a second \(/);
  expect(result).toMatch(/Test version 1, \d\d:\d\d\./);
  expect(result).toContain('.NET kernels');
  expect(result).toContain('does not predict a run');
  expect(result).not.toMatch(BAD);
  if (shots) await page.screenshot({ path: `${shots}/u4-speed-test.png` });

  await page.getByTestId('debug-stats-copy').click();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Copied');
  const clip = await page.evaluate(() => navigator.clipboard.readText());
  expect(clip).toMatch(/\n {2}Speed test: Air kernel [\d.]+ million cell updates a second \(/);
  expect(clip).not.toMatch(BAD);
  expect(await page.locator('[role=alert]').count()).toBe(0);
  expect(errors).toEqual([]);
});

test('closing the screen mid-test shows nothing; a hidden app stops the test; a stopped test leaves the button ready', async ({ page }) => {
  const errors = watch(page);
  await open(page);
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await page.keyboard.press('Escape');
  await expect(screen(page)).toHaveCount(0);
  await page.waitForTimeout(2500);
  await page.getByTestId('dev-debug-stats').click();
  await openGroup(page);
  await expect(row(page)).toHaveText('Not run yet. Takes about 2 seconds.');

  const hide = (hidden: boolean): Promise<void> =>
    page.evaluate((h) => {
      Object.defineProperty(document, 'hidden', { value: h, configurable: true });
      document.dispatchEvent(new Event('visibilitychange'));
    }, hidden);
  await button(page).click();
  await expect(status(page)).toHaveText('Testing, about 2 seconds.');
  await hide(true);
  await expect(button(page)).toBeDisabled();
  await expect(row(page)).not.toContainText('Air kernel');
  await hide(false);
  await expect(status(page)).toHaveText('The test was stopped. Run it again when you are ready.', { timeout: 10_000 });
  await expect(button(page)).toBeEnabled();
  await button(page).click();
  await expect(status(page)).toContainText('Done', { timeout: 60_000 });
  expect(errors).toEqual([]);
});
