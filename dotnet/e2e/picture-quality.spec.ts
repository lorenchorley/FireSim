/**
 * Picture quality (Settings, Simulation) on the .NET screens: the Settings parts of e2e/picture-quality.spec.ts. What the
 * 3-D view then draws is marked fixme until the simulation screen gives the map the tier (SettingsModel.ResolveRenderQuality).
 */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice } from '../../e2e/helpers';

/** Make the page report these cores and this memory (GB), as a phone would. */
async function phone(page: Page, cores: number, memoryGb: number): Promise<void> {
  await page.addInitScript(
    ([c, m]) => {
      Object.defineProperty(navigator, 'hardwareConcurrency', { get: () => c, configurable: true });
      Object.defineProperty(navigator, 'deviceMemory', { get: () => m, configurable: true });
    },
    [cores, memoryGb],
  );
}

async function openSettings(page: Page): Promise<void> {
  await page.goto('/?mock=1&debug=1&theme=light');
  await acceptNotice(page);
  await page.getByTestId('open-settings').click();
  await expect(page.getByTestId('settings')).toBeVisible();
}

test('High set in Settings on a phone the guess calls Low shows the heads-up, a quiet line', async ({ page }) => {
  await phone(page, 4, 3);
  await openSettings(page);
  const picture = page.getByTestId('picture-quality');
  const note = page.getByTestId('picture-quality-note');
  await expect(picture.getByRole('radio', { name: 'Auto' })).toBeChecked();
  await expect(note).toBeHidden();
  await picture.getByRole('radio', { name: 'High' }).check();
  await expect(note).toBeVisible();
  await expect(note).toHaveText('This phone looks like a Low device (4 cores, 3 GB). High may run slowly or close the app.');
  expect(await note.getAttribute('role'), 'a quiet line, never an alert').toBeNull();
  await picture.getByRole('radio', { name: 'Medium' }).check();
  await expect(note).toBeHidden();
});

test('Low set in Settings on a phone the guess calls High shows no heads-up, and the choice is kept', async ({ page }) => {
  await phone(page, 8, 8);
  await openSettings(page);
  await page.getByTestId('picture-quality').getByRole('radio', { name: 'Low' }).check();
  await expect(page.getByTestId('picture-quality-note')).toBeHidden();
  await page.getByTestId('close-settings').click();
  await expect(page.getByTestId('settings')).toHaveCount(0);
  await page.reload();
  await page.getByTestId('open-settings').click();
  await expect(page.getByTestId('picture-quality').getByRole('radio', { name: 'Low' })).toBeChecked();
});

test('Auto under the Detail profile on a Low phone gets the same heads-up', async ({ page }) => {
  await phone(page, 4, 3);
  await openSettings(page);
  await page.getByTestId('performance').getByRole('radio', { name: 'Detail' }).check();
  await expect(page.getByTestId('picture-quality').getByRole('radio', { name: 'Auto' })).toBeChecked();
  await expect(page.getByTestId('picture-quality-note'), 'Detail asks for High on a Low phone: the same heads-up').toBeVisible();
});

test('Auto under Balanced on a Medium phone shows no heads-up', async ({ page }) => {
  await phone(page, 6, 4);
  await openSettings(page);
  await expect(page.getByTestId('performance').getByRole('radio', { name: 'Balanced' })).toBeChecked();
  await expect(page.getByTestId('picture-quality').getByRole('radio', { name: 'Auto' })).toBeChecked();
  await expect(page.getByTestId('picture-quality-note')).toBeHidden();
});

// Not run: the simulation screen does not yet give the map the chosen tier, and there is no bundled Katoomba scenario.
test.fixme('High set in Settings gives a High view on a phone the guess calls Low', () => {});
test.fixme('Low set in Settings gives a Low view on a phone the guess calls High, and tree sway starts off', () => {});
test.fixme('Auto under the Detail profile asks for High (on a Low phone, so it is not the guess)', () => {});
test.fixme("Auto under Balanced is the guess of the page's own navigator values", () => {});
