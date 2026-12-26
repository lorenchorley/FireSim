/**
 * A phone application against the REAL C# desktop host on 127.0.0.1 (e2e/desktop-cross-origin.spec.ts): the person types the
 * host's address and the code. The program opens the link, not a page, so it sends no Origin and the host needs no
 * --allow-origin and no --allow-app for it. What those flags do for a page is checked at the host itself.
 *
 * Not carried over: the words a browser page gets when the host does not list its origin (case 3, the page's part): a program
 * has no such refusal. One line of case 5 that tries a stranger's origin.
 */
import { expect, test } from '@playwright/test';
import { addressBox, chip, codeBox, problem, row, watch, whereIsTheCode } from './desktopKit';
import { ask, CODE, freePort, handshake, NAME, startHost, stopHosts } from './realHost';
import { chooseAndBuild, firstPicture, head, leaveToSetup, openApp, runStatistics, state } from './realKit';

test.afterAll(stopHosts);
// The picture is not what is judged here: at the phone's pixel ratio the software-drawn 3-D view starves the page in the container.
test.use({ deviceScaleFactor: 1 });

test('the typed address and code open the link, the host computes, and only the address is remembered', async ({ page }) => {
  test.setTimeout(300_000);
  const errors = watch(page);
  const host = await startHost(); // no flag at all
  const address = `127.0.0.1:${host.port}`;
  await openApp(page, 'typed=1');
  await expect(row(page)).toBeVisible();
  await expect(chip(page, 'desktop')).toHaveText('Desktop (another computer)');
  await chip(page, 'desktop').click();
  await addressBox(page).fill(address);
  await codeBox(page).fill(CODE);
  await chooseAndBuild(page);
  await firstPicture(page);
  await page.getByTestId('play').click();
  await expect.poll(() => head(page), { message: 'the time advances on Play (the host computes)', timeout: 150_000 }).toBeGreaterThan(200);
  expect((await state(page)).error).toBeNull();
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  const stats = await runStatistics(page);
  expect(stats).toContain('Engine runs on');
  expect(stats).toMatch(new RegExp(`Desktop ${NAME}, \\d+ cores, Node \\.NET [\\d.]+, link [\\d.]+ ms`));

  expect(await page.evaluate(() => localStorage.getItem('firesim.desktopAddress'))).toBe(JSON.stringify(address));
  expect(await whereIsTheCode(page, CODE)).toEqual([]);
  await leaveToSetup(page);
  await expect(chip(page, 'desktop')).toHaveText(new RegExp(`Desktop \\(${NAME}, \\d+ cores\\)`));
  await expect(addressBox(page)).toHaveValue(address);
  expect(errors).toEqual([]);
});

test('a wrong code is said next to the box and tells nothing of the host; the right code then works', async ({ page }) => {
  test.setTimeout(240_000);
  const errors = watch(page);
  const host = await startHost();
  await openApp(page, 'typed=1');
  await chip(page, 'desktop').click();
  await addressBox(page).fill(`127.0.0.1:${host.port}`);
  await codeBox(page).fill('WRONG000');
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('The desktop did not accept that code.', { timeout: 15_000 });
  await expect(page.getByTestId('setup')).toBeVisible();
  await expect(page.getByTestId('building')).toHaveCount(0);
  await expect(codeBox(page)).toHaveValue('');
  await expect(addressBox(page)).toHaveValue(`127.0.0.1:${host.port}`);
  await expect(chip(page, 'desktop')).toHaveText('Desktop (another computer)');
  await expect(page.getByTestId('continue-here-setup')).toHaveCount(0);
  await codeBox(page).fill(CODE);
  await chooseAndBuild(page);
  await firstPicture(page);
  await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
  expect(errors).toEqual([]);
});

test('an origin the host does not list is refused at the handshake and gets no CORS header; a listed one gets its own origin back, never *', async () => {
  const origin = 'http://localhost:4173';
  const listed = await startHost(['--allow-origin', origin]);
  const unlisted = await startHost(['--allow-origin', 'http://localhost:9']);
  const none = await startHost();
  const fromListed = await ask(listed, origin);
  expect(fromListed.status).toBe(200);
  expect(fromListed.acao).toBe(origin);
  for (const [host, what] of [[unlisted, 'a host with another origin listed'], [none, 'a host that lists none']] as const) {
    const r = await ask(host, origin);
    expect(r.status, what).toBe(200);
    expect(r.acao, what).toBeUndefined();
    expect(JSON.parse(r.body), what).toEqual({ app: 'firesim-desktop-host', protocol: 2, requiresCode: true });
  }
  expect(await handshake(listed, origin)).toBe('message welcome');
  expect(await handshake(unlisted, origin)).toBe('http 403');
  expect(await handshake(none, origin)).toBe('http 403');
});

test('a host that is not there: no desktop answered, with the flags to check, and the code is kept', async ({ page }) => {
  const errors = watch(page);
  const free = await freePort();
  await openApp(page, 'typed=1&mock=1');
  await chip(page, 'desktop').click();
  await addressBox(page).fill(`127.0.0.1:${free}`);
  await codeBox(page).fill(CODE);
  await page.getByTestId('build').click();
  await expect(problem(page)).toContainText('No desktop answered at that address. Check that it is running with --lan and --allow-app, and that this device is on the same network.', { timeout: 20_000 });
  await expect(problem(page)).not.toContainText('did not let this app connect');
  await expect(page.getByTestId('continue-here-setup')).toBeVisible();
  await expect(codeBox(page)).toHaveValue(CODE);
  expect(errors).toEqual([]);
});

test('--allow-app lets the app origins in (https://localhost and capacitor://localhost) and a host without it does not', async () => {
  const withApp = await startHost(['--allow-app']);
  const without = await startHost();
  for (const origin of ['https://localhost', 'capacitor://localhost']) {
    expect(await handshake(withApp, origin), `--allow-app, ${origin}`).toBe('message welcome');
    expect(await handshake(without, origin), `no --allow-app, ${origin}`).toBe('http 403');
  }
  expect(await handshake(withApp, 'http://localhost'), 'http://localhost is not the app (the app is https://localhost)').toBe('http 403');
});
