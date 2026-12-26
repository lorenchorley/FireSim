/**
 * The desktop engine on the screens, with the stand-in host of /dev/desktop (e2e/desktop-engine.spec.ts). Not here: what needs
 * the simulation screen (the statistics row, the layout of the chip), a real host, or a page served by the host that dies.
 */
import { expect, test } from '@playwright/test';
import { calls, chip, CODE, codeBox, LOOKS, missedProbes, openSetup, openStandIn, problem, row, rowLayout, shot, SIZES, watch, whereIsTheCode, withCode } from './desktopKit';

test('with no host there is no Engine row', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, 'nohost=1');
  await page.waitForTimeout(1500);
  await expect(row(page)).toHaveCount(0);
  await expect(page.getByTestId('engine-code')).toHaveCount(0);
  expect(errors).toEqual([]);
});

test('a host and no code: This device is chosen, Desktop shows a box for the code, a wrong code is said next to it and Setup stays', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page);
  await expect(row(page)).toBeVisible();
  await expect(page.getByTestId('engine').locator('legend')).toHaveText('Engine');
  await expect(chip(page, 'device')).toContainText('This device');
  await expect(chip(page, 'desktop')).toHaveText('Desktop');
  await expect(page.getByTestId('engine-address')).toBeHidden();
  await expect(chip(page, 'device').locator('input')).toBeChecked();
  await expect(codeBox(page)).toBeHidden();
  await expect(page.getByTestId('engine-hint')).toHaveText('The simulation runs on this device.');
  await expect(page.locator('#setup-run').getByTestId('engine-row')).toBeVisible();

  await chip(page, 'desktop').click();
  await expect(codeBox(page)).toBeVisible();
  await expect(page.getByTestId('engine-hint')).toContainText('Type the code the desktop shows');
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('Type the code the desktop shows, then build again.');
  await expect(codeBox(page)).toBeFocused();
  expect(await calls(page, 'connect')).toEqual([]);
  await shot(page, 'needs-code');

  await codeBox(page).fill('wrong 000');
  await expect(problem(page)).toHaveCount(0); // typing takes the words away
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The desktop did not accept that code.');
  await expect(problem(page)).toContainText('After several wrong tries it waits about a minute.');
  await expect(page.getByTestId('building')).toHaveCount(0);
  await expect(codeBox(page)).toBeFocused();
  await expect(codeBox(page)).toHaveValue('');
  await expect(page.getByTestId('continue-here-setup')).toHaveCount(0);
  expect(await page.locator('[role=alert], [role=alertdialog], .toast, dialog[open]').count()).toBe(0);
  expect(await calls(page, 'connect')).toEqual(['connect http://studio.invalid:4300 rightCode=False']);
  expect(await whereIsTheCode(page, 'WRONG000')).toEqual([]);
  expect(errors).toEqual([]);
});

test('a code the desktop is not taking for a while has its own words and is kept', async ({ page }) => {
  await openSetup(page, 'ratelimited=1');
  await chip(page, 'desktop').click();
  await codeBox(page).fill(CODE);
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The desktop is waiting before it takes another code. Try again in about a minute.');
  await expect(problem(page)).not.toContainText('did not accept');
  await expect(codeBox(page)).toHaveValue(CODE);
  await page.getByTestId('build').click();
  await expect.poll(async () => (await calls(page, 'connect')).length).toBe(2);
  await codeBox(page).fill('EFGH2345');
  await expect(problem(page)).toHaveCount(0);
});

test('a code that came with the address: Desktop is preselected, no box, and the run takes the link', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, withCode);
  await expect(chip(page, 'desktop').locator('input')).toBeChecked();
  await expect(codeBox(page)).toBeHidden();
  await expect(page.getByTestId('engine-hint')).toHaveText('The simulation runs on the desktop computer. The code came with the link you opened.');
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible();
  await expect.poll(async () => (await calls(page, 'init')).length).toBe(1);
  expect(await calls(page, 'connect')).toEqual(['connect http://studio.invalid:4300 rightCode=True']);
  expect(await calls(page, 'detect')).toEqual(['detect http://studio.invalid:4300 800']);
  expect(await whereIsTheCode(page, CODE)).toEqual([]);
  expect(errors).toEqual([]);
});

test('an unreachable desktop is said on Setup, and "Continue on this device" builds and runs it here', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, `${withCode}&unreachable=1`);
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('Could not reach the desktop. Check that it is still running, then try again.');
  const go = page.getByTestId('continue-here-setup');
  await expect(go).toHaveText('Continue on this device');
  expect(await missedProbes(go)).toBe(0);
  await shot(page, 'unreachable');
  await page.waitForTimeout(1000);
  await expect(page.getByTestId('setup')).toBeVisible(); // nothing started by itself
  await go.click();
  await expect(page.getByTestId('sim')).toBeVisible();
  expect(await calls(page, 'connect')).toHaveLength(1);
  expect(await calls(page, 'init')).toEqual([]);
  expect(errors).toEqual([]);
});

test('This device on a host page: the run never touches the desktop', async ({ page }) => {
  await openSetup(page);
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible();
  expect(await calls(page, 'connect')).toEqual([]);
});

test('the link is cut in a run: the chip offers "Continue on this device", nothing happens until it is tapped, and the tap says so', async ({ page }) => {
  const errors = watch(page);
  await openStandIn(page, withCode);
  await page.getByTestId('build').click();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  await expect(page.getByTestId('error-chip')).toBeHidden();
  await page.getByTestId('dev-fail-link').click();
  const chipEl = page.getByTestId('error-chip');
  const go = page.getByTestId('continue-here');
  await expect(chipEl).toContainText('The desktop connection closed.');
  await expect(go).toHaveText('Continue on this device');
  await shot(page, 'link-cut');
  await page.waitForTimeout(1000);
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  await go.click();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on this device again, from the start.');
  await expect(chipEl).toBeHidden();
  await expect(go).toHaveCount(0);
  await expect(page.getByTestId('dev-announced')).not.toBeEmpty();
  expect(await calls(page, 'init')).toHaveLength(1);
  expect((await calls(page, 'close')).length).toBeGreaterThanOrEqual(1);
  await shot(page, 'continued');
  await page.getByTestId('dev-new').click();
  await expect(chip(page, 'device').locator('input')).toBeChecked();
  expect(errors).toEqual([]);
});

test('an engine error with the link open is only a message; the end of the link, said by onClosed alone, offers the action', async ({ page }) => {
  await openStandIn(page, withCode);
  await page.getByTestId('build').click();
  await page.getByTestId('dev-engine-error').click();
  const chipEl = page.getByTestId('error-chip');
  const go = page.getByTestId('continue-here');
  await expect(chipEl).toContainText('The engine had a problem.');
  await expect(go).toBeHidden();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  expect(await calls(page, 'close')).toEqual([]);
  await page.getByTestId('dev-close-quiet').click();
  await expect(chipEl).toContainText('The desktop connection closed.');
  await expect(chipEl).not.toContainText('The engine had a problem.');
  await expect(go).toBeVisible();
});

test('a link with no onClosed: an error of the controller is taken for the end of the link', async ({ page }) => {
  await openStandIn(page, `${withCode}&noonclosed=1`);
  await page.getByTestId('build').click();
  await page.getByTestId('dev-fail-link').click();
  await expect(page.getByTestId('continue-here')).toBeVisible();
});

for (const [w, h] of SIZES) {
  test(`the Engine row at ${w} x ${h}: inside the screen, 44 px hit areas, text of 14 px or more, in light, dark and high contrast`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: h });
    for (const look of LOOKS) {
      await openSetup(page, look);
      await chip(page, 'desktop').click();
      await expect(codeBox(page)).toBeVisible();
      await page.getByTestId('build').click(); // no code yet: the words show under the box
      await expect(problem(page)).toBeVisible();
      await row(page).scrollIntoViewIfNeeded();
      const m = await rowLayout(page, 'engine-row');
      expect(m.bad, look).toEqual([]);
      expect(m.small, look).toEqual([]);
      expect(m.scrollW, look).toBeLessThanOrEqual(m.clientW);
      expect(await missedProbes(chip(page, 'device')), `${look}: This device chip`).toBe(0);
      expect(await missedProbes(chip(page, 'desktop')), `${look}: Desktop chip`).toBe(0);
      expect(await missedProbes(codeBox(page)), `${look}: code box`).toBe(0);
      expect((await codeBox(page).boundingBox())!.height).toBeGreaterThanOrEqual(44);
      await shot(page, `engine-row-${w}x${h}-${look.replace(/[^a-z]+/g, '-')}`);
    }
  });
}
