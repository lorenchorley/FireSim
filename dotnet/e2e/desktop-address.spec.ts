/**
 * The typed address (a phone application), with the stand-in host of /dev/desktop (e2e/desktop-address.spec.ts). Not here:
 * the Capacitor preferences, the model card's planning text, the statistics row and the host that dies.
 */
import { expect, test } from '@playwright/test';
import { addressBox, calls, chip, CODE, codeBox, LOOKS, missedProbes, openSetup, problem, row, rowLayout, shot, SIZES, watch, whereIsTheCode } from './desktopKit';

const ADDRESS = '192.168.1.20';
const BASE = 'http://192.168.1.20:4300';
const TYPED = `typed=1&base=${encodeURIComponent(BASE)}`;

async function typeAndBuild(page: import('@playwright/test').Page, address: string, code: string): Promise<void> {
  if (!(await addressBox(page).isVisible())) await chip(page, 'desktop').click();
  await addressBox(page).fill(address);
  await codeBox(page).fill(code);
  await page.getByTestId('build').click();
}

test('nobody is asked before Build: the row, the words for an empty and a wrong address', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, TYPED);
  await page.waitForTimeout(1500);
  expect(await calls(page, 'detect')).toEqual([]);
  await expect(chip(page, 'device').locator('input')).toBeChecked();
  await expect(chip(page, 'desktop')).toHaveText('Desktop (another computer)');
  await expect(addressBox(page)).toBeHidden();
  await expect(codeBox(page)).toBeHidden();

  await chip(page, 'desktop').click();
  await expect(addressBox(page)).toBeVisible();
  await expect(page.locator('label[for]').filter({ hasText: 'Desktop address' })).toBeVisible();
  await expect(addressBox(page)).toHaveAttribute('placeholder', ADDRESS);
  await expect(addressBox(page)).toHaveAttribute('inputmode', 'url');
  await expect(page.getByTestId('engine-hint')).toHaveText('The simulation runs on another computer on this network. Type the address and the code the desktop shows. The link is not encrypted: use a network you trust.');
  const a = (await addressBox(page).boundingBox())!;
  const c = (await codeBox(page).boundingBox())!;
  expect(a.y + a.height).toBeLessThanOrEqual(c.y + 1);

  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('Type the desktop’s address, for example 192.168.1.20, then build again.');
  await expect(addressBox(page)).toBeFocused();
  await addressBox(page).fill('ws://192.168.1.20');
  await expect(problem(page)).toHaveCount(0);
  await codeBox(page).fill(CODE);
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The address can start with http:// or with nothing at all.');
  await addressBox(page).fill('192.168.1.20/app');
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('Leave out anything after it.');
  await addressBox(page).fill('fe80::1');
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('Put an IPv6 address in square brackets');
  expect(await calls(page, 'detect')).toEqual([]);
  expect(errors).toEqual([]);
});

test('no desktop at the address, a wrong code, then a good one: each has its sentence and only the address is remembered', async ({ page }) => {
  const errors = watch(page);
  await openSetup(page, TYPED);
  await chip(page, 'desktop').click();

  await typeAndBuild(page, '192.168.1.99', CODE);
  await expect(problem(page)).toContainText('No desktop answered at that address. Check that it is running with --lan and --allow-app, and that this device is on the same network.');
  await expect(addressBox(page)).toBeFocused();
  await expect(codeBox(page)).toHaveValue(CODE);
  expect(await calls(page, 'connect')).toEqual([]);
  expect(await calls(page, 'detect')).toEqual(['detect http://192.168.1.99:4300 4000']);
  expect(await calls(page, 'reach')).toEqual(['reach http://192.168.1.99:4300']);
  await expect(page.getByTestId('continue-here-setup')).toBeVisible();

  await addressBox(page).fill(ADDRESS);
  await codeBox(page).fill('wrong 000');
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The desktop did not accept that code.');
  await expect(codeBox(page)).toBeFocused();
  await expect(codeBox(page)).toHaveValue('');
  await expect(addressBox(page)).toHaveValue(ADDRESS);
  await expect(page.getByTestId('continue-here-setup')).toHaveCount(0);
  await expect(chip(page, 'desktop')).toHaveText('Desktop (another computer)');

  await codeBox(page).fill(CODE);
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible();
  expect(await calls(page, 'connect')).toEqual([`connect ${BASE} rightCode=False`, `connect ${BASE} rightCode=True`]);
  await expect.poll(async () => (await calls(page, 'init')).length).toBe(1);
  expect(await page.evaluate(() => localStorage.getItem('firesim.desktopAddress'))).toBe(JSON.stringify(ADDRESS));
  expect(await whereIsTheCode(page, CODE)).toEqual([]);
  expect(await whereIsTheCode(page, 'WRONG000')).toEqual([]);

  // a new load keeps the address and forgets the rest
  await openSetup(page, TYPED);
  await expect(chip(page, 'device').locator('input')).toBeChecked();
  await chip(page, 'desktop').click();
  await expect(addressBox(page)).toHaveValue(ADDRESS);
  await expect(codeBox(page)).toHaveValue('');
  expect(errors).toEqual([]);
});

test('a desktop that does not let the app in says so, and this device is offered', async ({ page }) => {
  await openSetup(page, `${TYPED}&notallowed=1`);
  await typeAndBuild(page, ADDRESS, CODE);
  await expect(problem(page)).toContainText('The desktop is there but did not let this app connect. Start it with --allow-app (or with --allow-origin for this page), then try again.');
  await expect(problem(page)).not.toContainText('No desktop answered');
  expect(await calls(page, 'reach')).toEqual([`reach ${BASE}`]);
  expect(await calls(page, 'connect')).toEqual([]);
  await page.getByTestId('continue-here-setup').click();
  await expect(page.getByTestId('sim')).toBeVisible();
  expect(await calls(page, 'init')).toEqual([]);
});

test('another version of the link says both numbers', async ({ page }) => {
  await openSetup(page, `${TYPED}&version=3`);
  await typeAndBuild(page, ADDRESS, CODE);
  await expect(problem(page)).toContainText('This app and the desktop do not speak the same version of the link (this app speaks version 2, the desktop version 3). Update the app or the desktop host.');
  expect(await calls(page, 'init')).toEqual([]);
  await expect(page.getByTestId('continue-here-setup')).toBeVisible();
});

test('a full desktop says so', async ({ page }) => {
  await openSetup(page, `${TYPED}&nosession=1`);
  await typeAndBuild(page, ADDRESS, CODE);
  await expect(problem(page)).toContainText('The desktop has no free session. Close a run on it, or start it with more --max-sessions, then try again.');
  await expect(problem(page)).not.toContainText('Could not reach');
});

for (const [w, h] of SIZES) {
  test(`the Engine row with its address box at ${w} x ${h}: inside the screen, 44 px hit areas, text of 14 px or more, in light, dark and high contrast`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: h });
    for (const look of LOOKS) {
      await openSetup(page, `${TYPED}&${look}`);
      await chip(page, 'desktop').click();
      await expect(addressBox(page)).toBeVisible();
      await page.getByTestId('build').click();
      await expect(problem(page)).toBeVisible();
      await row(page).scrollIntoViewIfNeeded();
      const m = await rowLayout(page, 'engine-row');
      expect(m.bad, look).toEqual([]);
      expect(m.small, look).toEqual([]);
      expect(m.scrollW, look).toBeLessThanOrEqual(m.clientW);
      expect(await missedProbes(addressBox(page)), `${look}: address box`).toBe(0);
      expect(await missedProbes(codeBox(page)), `${look}: code box`).toBe(0);
      expect((await addressBox(page).boundingBox())!.height).toBeGreaterThanOrEqual(44);
      await shot(page, `address-row-${w}x${h}-${look.replace(/[^a-z]+/g, '-')}`);
    }
  });
}
