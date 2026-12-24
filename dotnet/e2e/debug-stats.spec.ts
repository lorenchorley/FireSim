/**
 * "Simulation debug statistics" of .NET (e2e/debug-stats.spec.ts, the test before any run) from the test page /dev/u4:
 * the groups, the phone facts read by wwwroot/js/device.js, Copy as text, Escape and Back. Not carried over: the tests of a
 * run (they need the simulation screen) and the rows of the menu, Setup and Settings (their screens are other lanes).
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u4-${name}.png` });
};

const BAD = /\b(undefined|NaN|Infinity|null)\b|\[object/;
const GROUPS = [
  'Summary', 'Run', 'Choices', 'Grids', 'Speed', 'Speed history', 'Step', 'Worker duty', 'Where the time goes',
  'Step quality', 'Embers', 'Re-runs', 'Memory', 'Display (main thread)', 'Phone: hardware',
  'Phone: software and graphics', 'What this phone can do', 'Recent events',
];
const norm = (s: string): string => s.replace(/[\u00a0\u2009\u202f]/g, ' ').replace(/\s+/g, ' ').trim();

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
  await page.getByTestId('dev-debug-stats').click();
  await expect(page.getByTestId('debug-stats')).toBeVisible();
}

test('statistics before any run: groups, phone facts, Copy as text, Escape, Back and the back arrow', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const errors = watch(page);
  const external: string[] = [];
  page.on('request', (r) => {
    const u = r.url();
    if (!u.startsWith('http://127.0.0.1') && !u.startsWith('data:') && !u.startsWith('blob:')) external.push(u);
  });
  await open(page, 'light');
  const screen = page.getByTestId('debug-stats');
  await expect(screen).toHaveAttribute('role', 'dialog');
  await expect(screen).toHaveAttribute('aria-modal', 'true');
  await page.getByTestId('debug-stats-copy').click();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Copied');
  const early = await page.evaluate(() => navigator.clipboard.readText());
  expect(early).not.toContain('Reading...');
  expect(early).toContain('GPU vendor and renderer');
  expect(early).toContain('Battery:');
  await expect(page.getByRole('heading', { name: 'Simulation debug statistics', level: 1 })).toBeVisible();
  const { version } = JSON.parse(readFileSync(resolve(fileURLToPath(import.meta.url), '../../../package.json'), 'utf8')) as { version: string };
  await expect(page.getByTestId('debug-stats-header')).toContainText(`app ${version} (build `);
  await expect(page.getByTestId('debug-stats-header')).toContainText('no run yet');
  // .NET has only the demo engine so far: the screen says so, as the TypeScript does with ?mock=1.
  await expect(page.getByTestId('debug-stats-headline')).toContainText('The demo engine is running: nothing is simulated');
  await expect(page.getByTestId('debug-stats-state')).toHaveText('Demo engine');
  await expect(page.getByTestId('debug-group-summary')).toHaveAttribute('aria-expanded', 'false');
  await expect(screen.locator('.mc-toggle-title')).toHaveText(GROUPS);
  await shot(page, 'statistics-light');

  const toggles = screen.locator('.mc-toggle');
  for (let i = 0; i < GROUPS.length; i++) {
    const t = toggles.nth(i);
    if ((await t.getAttribute('aria-expanded')) !== 'true') await t.click();
    await expect(t).toHaveAttribute('aria-expanded', 'true');
  }
  await expect(page.getByTestId('debug-group-run-body')).toContainText('No run yet');
  const software = page.getByTestId('debug-group-software-body');
  await expect(software).toContainText('WebGL2');
  await expect.poll(async () => norm(await software.innerText())).not.toContain('Reading...');
  expect(norm(await software.innerText())).toContain(await page.evaluate(() => navigator.userAgent));
  expect(norm(await screen.innerText())).not.toMatch(BAD);
  await software.scrollIntoViewIfNeeded();
  await shot(page, 'statistics-phone');

  await page.keyboard.press('Escape');
  await expect(screen).toHaveCount(0);
  await page.getByTestId('dev-debug-stats').click();
  await expect(screen).toBeVisible();
  await page.goBack();
  await expect(screen).toHaveCount(0);
  await page.getByTestId('dev-debug-stats').click();
  await page.getByTestId('debug-stats-close').click();
  await expect(screen).toHaveCount(0);
  expect(external).toEqual([]);
  expect(errors).toEqual([]);
});

test('statistics in the dark theme', async ({ page }) => {
  const errors = watch(page);
  await open(page, 'dark');
  await shot(page, 'statistics-dark');
  expect(errors).toEqual([]);
});
