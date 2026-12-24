/**
 * "How this simulation works" of .NET (e2e/model-card.spec.ts and the second test of e2e/validity-engines.spec.ts) from
 * the test page /dev/u4: the preview planned from a Setup choice, the card before a run, its groups, "How sure are we?"
 * with the figures of card.json, Copy as text, Escape and Back. Not carried over: the live card of a run (it needs the
 * simulation screen), the golden scenarios in a Web Worker (the .NET engine does not run in the page), and the lazy
 * chunk tests (.NET loads no chunk on demand).
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';

const shots = process.env.FS_SHOTS;
const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u4-${name}.png` });
};

const norm = (s: string): string => s.replace(/[\u00a0\u2009\u202f]/g, ' ').replace(/\s+/g, ' ').trim();
const BAD = /\b(undefined|NaN|Infinity|\[object)\b/;
const data = JSON.parse(readFileSync(resolve(fileURLToPath(import.meta.url), '../../../src/sim/validation/card.json'), 'utf8')) as {
  properties: { hold: number; total: number } | null;
  claims: { checked: number; partly: number };
};

function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

async function open(page: Page, query: string): Promise<void> {
  await page.goto(`/dev/u4?mock=1&${query}`);
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await page.getByTestId('dev-model-card').click();
  await expect(page.getByTestId('model-card')).toBeVisible();
}

async function openAllSections(page: Page): Promise<void> {
  const toggles = page.getByTestId('model-card').locator('.mc-toggle');
  for (let i = 0; i < (await toggles.count()); i++) {
    const t = toggles.nth(i);
    if ((await t.getAttribute('aria-expanded')) !== 'true') await t.click();
    await expect(t).toHaveAttribute('aria-expanded', 'true');
  }
}

test('model card: a preview planned from a Setup choice, its groups and figures, Copy, Escape and Back', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const errors = watch(page);
  await open(page, 'theme=light&planned=1');
  const card = page.getByTestId('model-card');
  await expect(card).toHaveAttribute('aria-modal', 'true');
  await expect(card).toHaveAttribute('role', 'dialog');
  await expect(page.getByTestId('model-card-mode')).toContainText('preview');
  const head = norm(await page.getByTestId('model-card-headline').innerText());
  expect(head).toContain('Planned: fire spreads in 2-D on a 30 m grid');
  expect(head).toMatch(/unless a short timing test on this phone, when the run starts, finds it far too slow/);
  expect(norm(await page.getByTestId('model-row-fire').innerText())).toContain('30 m cells (200 × 200');
  await shot(page, 'model-card-light');

  await openAllSections(page);
  for (const id of ['glance', 'limits', 'sure', 'data', 'layers', 'engine', 'words']) await expect(page.getByTestId(`model-section-${id}`)).toBeVisible();
  for (const id of ['terrain', 'fuel', 'weather', 'moisture', 'fire', 'atmosphere', 'coupling', 'embers', 'smoke', 'mountain', 'display', 'time']) {
    await expect(page.getByTestId(`model-row-${id}`)).toHaveCount(1);
  }
  const badges = card.locator('.mc-evidence');
  expect(await badges.count()).toBeGreaterThanOrEqual(12);
  for (const b of await badges.all()) {
    expect((await b.innerText()).trim().length).toBeGreaterThan(3);
    expect(await b.locator('svg').count()).toBeGreaterThan(0);
  }
  expect(await page.getByTestId('model-section-layers-body').locator('.mc-layer').count()).toBeGreaterThanOrEqual(30);
  await expect(page.getByTestId('model-section-engine-body')).toContainText(/no engine yet/);

  const sure = norm(await page.getByTestId('model-section-sure-body').innerText());
  expect(sure).toContain('Checked for each release');
  expect(sure).toContain(`${data.claims.checked} checked, ${data.claims.partly} partly`);
  expect(sure).toContain(data.properties ? `${data.properties.hold} of ${data.properties.total} hold` : 'Not recorded yet for this release');
  expect(sure).toContain('How far a finer grid changes the answer');
  expect(norm(await card.innerText())).not.toMatch(BAD);

  await page.getByTestId('model-card-copy').click();
  await expect(page.getByTestId('model-card-status')).toContainText('Copied');
  const clip = await page.evaluate(() => navigator.clipboard.readText());
  expect(clip).toContain('TRAINING AID · NOT FOR OPERATIONAL USE');
  for (const w of ['At a glance', 'What it can and cannot resolve', 'How sure are we?', 'Data in this run', 'Layers and what they show', 'Speed and memory right now', 'Words used']) expect(clip).toContain(w);
  expect(clip).not.toMatch(BAD);

  await page.keyboard.press('Escape');
  await expect(card).toHaveCount(0);
  await page.getByTestId('dev-model-card').click();
  await expect(card).toBeVisible();
  await page.goBack();
  await expect(card).toHaveCount(0);
  expect(errors).toEqual([]);
});

test('model card: two taps at once open one card, in the dark theme, and Back closes it without leaving the app', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/dev/u4?mock=1&theme=dark');
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await page.evaluate(() => {
    const row = document.querySelector('[data-testid="dev-model-card"]') as HTMLElement;
    row.click();
    row.click();
  });
  await expect(page.getByTestId('model-card')).toBeVisible();
  await page.waitForTimeout(500);
  await expect(page.getByTestId('model-card')).toHaveCount(1);
  await shot(page, 'model-card-dark');
  await page.goBack();
  await expect(page.getByTestId('model-card')).toHaveCount(0);
  expect(page.url()).toContain('/dev/u4');
  expect(errors).toEqual([]);
});
