/**
 * The screens against the REAL C# desktop host on 127.0.0.1 (e2e/desktop-real.spec.ts), as a page that host serves would be: the
 * code came with the address (?served= and ?hash= of the test page). Ordinary use only.
 *
 * Not carried over: the lock after five wrong codes (case 3, second part) and a page or client that tries to get in (case 6):
 * attack cases. --lan (case 5): this run stays on 127.0.0.1. A dead host with nothing fetched since the link opened (case 4b):
 * a program has its screens and its engine already. The Capacitor app that asks nothing (case 7): desktop-address.spec.ts.
 * What the browser asks of the host, the address bar, and the web workers: here the program opens the link, not the page.
 */
import { expect, test } from '@playwright/test';
import { pickTool } from '../../e2e/helpers';
import { chip, codeBox, problem, row, watch } from './desktopKit';
import { ask, CODE, NAME, startHost, stopHosts, type Host } from './realHost';
import { chooseAndBuild, firstPicture, head, leaveToSetup, openApp, runStatistics, state } from './realKit';

const served = (host: Host, code = CODE, extra = ''): string => `served=${encodeURIComponent(host.origin)}&hash=${encodeURIComponent(`code=${code}`)}${extra}`;
const connects = (host: Host): number => (host.log().match(/ connect \S+ session [0-9a-f]+/g) ?? []).length;
const RESTART = { timeout: 95_000 };

test.afterAll(stopHosts);
// The picture is not what is judged here: at the phone's pixel ratio the software-drawn 3-D view starves the page in the container.
test.use({ deviceScaleFactor: 1 });

test('a served page with a code: Desktop is preselected, the host computes the run and the screens say so, one session, freed on leaving', async ({ page }) => {
  test.setTimeout(300_000);
  const errors = watch(page);
  const host = await startHost();
  await openApp(page, served(host));
  await expect(row(page)).toBeVisible();
  await expect(chip(page, 'device')).toContainText('This device');
  await expect(chip(page, 'desktop')).toHaveText('Desktop');
  await expect(chip(page, 'desktop').locator('input')).toBeChecked();
  await expect(codeBox(page)).toBeHidden();
  await expect(page.getByTestId('engine-hint')).toHaveText('The simulation runs on the desktop computer. The code came with the link you opened.');
  expect(JSON.parse((await ask(host)).body)).toEqual({ app: 'firesim-desktop-host', protocol: 2, requiresCode: true });

  await chooseAndBuild(page);
  await firstPicture(page);
  await page.getByTestId('play').click();
  await expect.poll(() => head(page), { message: 'the time advances on Play (the host computes)', timeout: 150_000 }).toBeGreaterThan(200);
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  const stats = await runStatistics(page);
  console.log(`statistics: ${stats.split('\n').filter((l) => l.includes('Desktop')).join(' | ')}`);
  expect(stats).toContain('Engine runs on');
  expect(stats).toMatch(new RegExp(`Desktop ${NAME}, \\d+ cores, Node \\.NET [\\d.]+, link [\\d.]+ ms`));
  expect(connects(host)).toBe(1);

  await leaveToSetup(page);
  await expect(chip(page, 'desktop')).toHaveText(new RegExp(`Desktop \\(${NAME}, \\d+ cores\\)`));
  await expect.poll(() => / close \S+ session [0-9a-f]+/.test(host.log()), { message: 'the host frees the session', timeout: 20_000 }).toBe(true);
  expect(errors).toEqual([]);
});

test('This device on a served page: the engine in the program computes and the host never has a session', async ({ page }) => {
  test.setTimeout(150_000);
  const errors = watch(page);
  const host = await startHost();
  await openApp(page, served(host, CODE, '&mock=1'));
  await expect(chip(page, 'desktop').locator('input')).toBeChecked();
  await chip(page, 'device').click();
  await expect(page.getByTestId('engine-hint')).toHaveText('The simulation runs on this device.');
  await page.getByTestId('build').click();
  await firstPicture(page);
  await page.getByTestId('play').click();
  await expect.poll(() => head(page), { timeout: 60_000 }).toBeGreaterThan(30);
  await expect(page.getByTestId('engine-banner')).toHaveCount(0);
  await expect(page.locator('.mock-banner')).toHaveText('Demo engine');
  expect(connects(host)).toBe(0);
  expect(errors).toEqual([]);
});

test('a wrong code is said next to the box, nothing is built and the host has no session', async ({ page }) => {
  test.setTimeout(120_000);
  const errors = watch(page);
  const host = await startHost();
  await openApp(page, served(host, 'WRONGWRO', '&mock=1'));
  await expect(chip(page, 'desktop').locator('input')).toBeChecked();
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The desktop did not accept that code.', { timeout: 15_000 });
  await expect(problem(page)).toContainText('After several wrong tries it waits about a minute.');
  await expect(page.getByTestId('setup')).toBeVisible();
  await expect(page.getByTestId('building')).toHaveCount(0);
  await expect(chip(page, 'desktop')).toHaveText('Desktop');
  await expect(codeBox(page)).toBeVisible();
  await expect(codeBox(page)).toHaveValue('');
  const box = (await codeBox(page).boundingBox())!;
  const words = (await problem(page).boundingBox())!;
  expect(words.y).toBeGreaterThanOrEqual(box.y + box.height - 1);
  expect(words.y - (box.y + box.height)).toBeLessThan(40);
  expect(connects(host)).toBe(0);
  expect(errors).toEqual([]);
});

/**
 * What:  a run on the desktop whose host is killed, then Continue on this device.
 * Why:   a person whose desktop stops would lose the scenario, or get a run that changed computers without a word.
 * ELI18: The desktop stops. The app says so. You press a button, and the same run starts again on your device.
 */
test('the host is killed mid-run: the chip says so, the picture stays, and "Continue on this device" restarts the same scenario here with what was marked', async ({ page }) => {
  test.setTimeout(400_000);
  const errors = watch(page);
  const host = await startHost();
  await openApp(page, served(host));
  await chooseAndBuild(page);
  await firstPicture(page);
  await page.getByTestId('play').click();
  await expect.poll(() => head(page), { timeout: 150_000 }).toBeGreaterThan(150);

  // one fire and one fuel change (the wind change of the TypeScript spec: the wind panel is not on this screen yet)
  await pickTool(page, 'fire');
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('confirm-fire').click();
  await page.getByTestId('fire-panel').getByRole('button', { name: 'Close tool' }).click();
  await pickTool(page, 'fuel');
  await page.getByTestId('fuel-nofuel').click();
  await page.getByTestId('use-crosshair').click();
  await page.getByTestId('apply-fuel').click();
  await page.getByTestId('fuel-panel').getByRole('button', { name: 'Close tool' }).click();
  await expect.poll(async () => (await state(page)).ignitions.length).toBeGreaterThan(0);
  await expect.poll(async () => (await state(page)).edits.length).toBe(1);
  const marked = await state(page);
  await expect.poll(() => head(page), { message: 'the host computes on after the marks', timeout: 150_000 }).toBeGreaterThan(100);

  await host.kill();
  const chipStrip = page.getByTestId('error-chip');
  await expect(chipStrip).toContainText('The desktop connection closed.', { timeout: 30_000 });
  const go = page.getByTestId('continue-here');
  await expect(go).toBeVisible();
  const frozen = await state(page);
  expect(frozen.hasSnapshot, 'the last picture stays').toBe(true);
  await page.waitForTimeout(3000);
  const later = await state(page);
  expect(later.headTime, 'nothing computes after the link is lost').toBe(frozen.headTime);
  expect(later.hasSnapshot).toBe(true);
  await expect(page.getByTestId('engine-banner')).toContainText('Running on the desktop');
  const meanwhile = await runStatistics(page);
  expect(meanwhile).toContain(`Desktop ${NAME}`);
  expect(meanwhile).toContain('(the connection closed)');

  await go.click();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on this device again, from the start.', RESTART);
  await expect(chipStrip).toBeHidden();
  await expect.poll(async () => (await state(page)).viewTime).toBe(0);
  const restarted = await state(page);
  expect(restarted).toMatchObject({ viewTime: 0, playing: false, error: null });
  expect(restarted.ignitions).toEqual(marked.ignitions);
  expect(restarted.edits).toEqual(marked.edits);
  await page.getByTestId('play').click();
  await expect.poll(() => head(page), { message: 'Play computes on this device', timeout: 150_000 }).toBeGreaterThan(60);
  const after = await runStatistics(page);
  expect(after).toContain('This device (the run was started again here, from the start, after the desktop connection closed)');
  expect(after).not.toContain(`Desktop ${NAME}`);
  expect((await state(page)).error).toBeNull();
  expect(errors).toEqual([]);
});
