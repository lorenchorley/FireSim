/**
 * The pictures of release 0.9.0 (the Desktop detail) for docs/screenshots/ (54 to 56; 0.8.0 used 51 to 53). Unlike the 0.8.0 pictures, which used the
 * stand-in host, these are taken against a REAL desktop host (`node desktop/run.mjs`, serving the built app), so the run has a fire the host computed. The
 * host is given a neutral name, so that the computer's own name never gets into a picture. A Pixel 7 profile at a device scale of 2, Katoomba at 6 km,
 * offline, software rendering. Run alone with `-g "gallery 0.9.0"`; it writes only these three pictures, light.
 *
 *   54  Setup: the Engine row with Desktop chosen, and the Desktop detail row at Finest (10 m) with its label
 *   55  the run at Finest, 20 minutes of fire computed by the host, with "Running on the desktop" and the finer-grid label
 *   56  the same run after the host was stopped: "The desktop connection closed." with "Continue on this device", both labels unchanged
 */
import { spawn, type ChildProcess } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import type { Page } from '@playwright/test';
import { expect, test } from './fixtures';
import { acceptNotice, animationsDone, session } from './helpers';

test.use({ deviceScaleFactor: 2, actionTimeout: 45_000 });

const SHOTS = 'docs/screenshots';
const CODE = 'ABCD2345';
const NAME = 'Studio PC';
const PORT = Number(process.env.GALLERY_090_HOST_PORT ?? 4502);
const ROOT = fileURLToPath(new URL('..', import.meta.url));
const LABEL = 'Finer grid, results differ, not validated';

async function shot(page: Page, name: string): Promise<void> {
  await animationsDone(page);
  await page.screenshot({ path: `${SHOTS}/${name}.png`, scale: 'css' });
}

/** The real host as a child process; resolves when its banner has been printed. */
async function startHost(): Promise<{ origin: string; stop(): Promise<void> }> {
  const child: ChildProcess = spawn(process.execPath, ['desktop/run.mjs', '--port', String(PORT), '--code', CODE, '--name', NAME], { cwd: ROOT, stdio: ['ignore', 'pipe', 'pipe'] });
  let text = '';
  const exited = new Promise<void>((resolve) => child.once('exit', () => resolve()));
  child.stderr!.on('data', (d: Buffer) => (text += d));
  const stop = async (): Promise<void> => {
    child.kill();
    await exited;
  };
  await new Promise<void>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`The host printed no address within 60 s:\n${text}`)), 60_000);
    child.stdout!.on('data', (d: Buffer) => {
      text += d;
      if (!/Pairing code: /.test(text)) return;
      clearTimeout(timer);
      resolve();
    });
    void exited.then(() => {
      clearTimeout(timer);
      reject(new Error(`The host ended while starting:\n${text}`));
    });
  });
  return { origin: `http://localhost:${PORT}`, stop };
}

/**
 * What:  takes pictures 54 to 56 from a run that a real desktop host computes at the Finest level.
 * Why:   without it the 0.9.0 pictures cannot be made again, and no picture shows a real host.
 * ELI18: A real desktop program runs the fire. The test takes three pictures: the choice, the fire, and the lost connection.
 */
test('gallery 0.9.0: the Desktop detail on Setup, the run on a real host, and the host stopped', { annotation: { type: 'network-failures' } }, async ({ page }) => {
  test.setTimeout(900_000);
  // Arrange
  const host = await startHost();
  try {
    await page.goto(`${host.origin}/?debug=1&theme=light#code=${CODE}`);
    await acceptNotice(page);
    await expect(page.getByTestId('engine').locator('label.chip[data-value=desktop] input')).toBeChecked();
    await page.getByTestId('site-katoomba').click();
    await page.getByTestId('extent').getByRole('radio', { name: '6 km' }).check({ force: true });
    await page.getByTestId('detail').getByRole('radio', { name: /^Fast/ }).check({ force: true });
    await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
    await page.getByTestId('preset-hot-nw-sw-change').click();
    const online = page.getByTestId('online').getByRole('switch');
    if (await online.isChecked()) await page.getByTestId('online').click();

    // Act, Assert: picture 54, the choice on Setup
    await page.getByTestId('desktop-detail').locator('label.chip[data-value=finest]').click();
    await expect(page.getByTestId('desktop-detail-label')).toHaveText(LABEL);
    await page.evaluate(() => document.querySelector('[data-testid=desktop-detail-row]')!.scrollIntoView({ block: 'center' }));
    await shot(page, '54-desktop-detail-setup');

    // picture 55: 20 minutes of fire on the escarpment, computed by the host
    await page.getByTestId('build').click();
    await expect(page.getByTestId('sim')).toBeVisible({ timeout: 240_000 });
    await expect(page.getByTestId('engine-banner')).toHaveText('Running on the desktop');
    await expect(page.getByTestId('detail-banner')).toContainText(LABEL);
    await page.evaluate(() => {
      const fs = (window as unknown as { __firesim: { session: { ignite(i: unknown): void; setSpeed(s: number): void; play(): void } } }).__firesim;
      fs.session.ignite({ id: 'fire-a', kind: 'point', points: [[-2170, 900]], radius: 60, origin: 'observed' });
      fs.session.setSpeed(Infinity);
      fs.session.play();
    });
    await expect.poll(async () => (await session(page)).headTime, { timeout: 480_000, intervals: [1000] }).toBeGreaterThanOrEqual(1200);
    await page.evaluate(() => {
      const fs = (window as unknown as { __firesim: { session: { pause(): void }; view: { flyTo(x: number, y: number, d: number): void } } }).__firesim;
      fs.session.pause();
      fs.view.flyTo(-2170, 900, 2500);
    });
    await page.waitForTimeout(8000); // the software GL draws the flight and the smoke slowly
    await shot(page, '55-desktop-finest-run');

    // picture 56: the host is stopped, the page says so and offers the way out
    await host.stop();
    await expect(page.getByTestId('error-chip')).toContainText('The desktop connection closed.', { timeout: 60_000 });
    await expect(page.getByTestId('continue-here')).toHaveText('Continue on this device');
    await expect(page.getByTestId('detail-banner')).toContainText(LABEL);
    await page.waitForTimeout(3000);
    await shot(page, '56-desktop-finest-closed-link');
  } finally {
    await host.stop();
  }
});
