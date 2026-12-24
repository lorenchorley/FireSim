/**
 * The validation card of .NET (the second test of e2e/validity-engines.spec.ts) from the test page /dev/u4: "How sure are
 * we?" shows the figures of src/sim/validation/card.json, the same file as the TypeScript reads. Not carried over: the card
 * of a run (it needs the simulation screen) and the golden scenarios in a Web Worker (the .NET engine is not in the page).
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';

const data = JSON.parse(readFileSync(resolve(fileURLToPath(import.meta.url), '../../../src/sim/validation/card.json'), 'utf8')) as {
  properties: { hold: number; total: number } | null;
  claims: { checked: number; partly: number };
};

test('the validation card shows the figures of card.json when "How sure are we?" is opened', async ({ page }) => {
  await page.goto('/dev/u4?mock=1&planned=1');
  await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
  await page.getByTestId('dev-model-card').click();
  await expect(page.getByTestId('model-card')).toBeVisible();
  const sure = page.getByTestId('model-section-sure');
  if ((await sure.getAttribute('aria-expanded')) !== 'true') await sure.click();
  const body = page.getByTestId('model-section-sure-body');
  await expect(body).toContainText('Checked for each release');
  const text = (await body.innerText()).replace(/[\u00a0\u2009\u202f]/g, ' ').replace(/\s+/g, ' ');
  expect(text).toContain(`${data.claims.checked} checked, ${data.claims.partly} partly`);
  expect(text).toContain(data.properties ? `${data.properties.hold} of ${data.properties.total} hold` : 'Not recorded yet for this release');
  expect(text).toContain('How far a finer grid changes the answer');
  expect(text).not.toMatch(/\b(undefined|NaN|Infinity)\b|\[object/);
});
