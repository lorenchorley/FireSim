/** The memory of the program that holds the screens and the engine, over simulations one after the other. Linux only: it reads /proc. */
import { readdirSync, readFileSync, readlinkSync } from 'node:fs';
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { session, setSpeed } from '../../e2e/helpers';
import { APP } from './doors';
import { buildKatoomba, hookReady, markFire } from './liveKit';

/** The process that answers on the port of these specs. */
function server(): string {
  const port = process.env.FS_WEB_PORT ?? '4180';
  for (const pid of readdirSync('/proc').filter((name) => /^\d+$/.test(name))) {
    try {
      if (readlinkSync(`/proc/${pid}/exe`).endsWith('/Fs.Web') && readFileSync(`/proc/${pid}/cmdline`, 'utf8').includes(`--port=${port}`)) return pid;
    } catch {
      // It ended, or it belongs to another user.
    }
  }
  throw new Error(`no Fs.Web on port ${port}`);
}

const residentMib = (pid: string): number => Number(/^VmRSS:\s+(\d+) kB/m.exec(readFileSync(`/proc/${pid}/status`, 'utf8'))![1]) / 1024;

/** Burn half an hour of the scenario that is on the screen, then leave through the menu. */
async function burnAndLeave(page: Page): Promise<void> {
  await markFire(page);
  await setSpeed(page, 300);
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).viewTime, { timeout: 60_000 }).toBeGreaterThan(1800);
  await page.getByTestId('menu').click();
  await page.getByTestId('menu-new').click();
  await page.getByTestId('setup').waitFor();
}

/**
 * What:  the memory that the program gives back after each of three simulations that were run and left.
 * Why:   each simulation would come on top of the last one, and a phone closes an application that grows.
 * ELI18: Run three simulations. Leave each one. The program must give their memory back.
 */
test('the application gives the memory back when a simulation is left, three times in a row (host memory)', async ({ page }) => {
  // Arrange
  test.skip(process.platform !== 'linux', 'reads /proc');
  test.setTimeout(300_000);
  const pid = server();
  const running: number[] = [];
  const left: number[] = [];

  // Act
  for (let i = 0; i < 3; i++) {
    if (i === 0) await buildKatoomba(page, APP);
    else {
      await page.getByTestId('build').click();
      await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
      await hookReady(page);
    }
    const watch = setInterval(() => (running[i] = Math.max(running[i] ?? 0, residentMib(pid))), 100);
    await burnAndLeave(page);
    clearInterval(watch);
    await page.waitForTimeout(5000);
    left[i] = residentMib(pid);
  }

  // Assert
  console.log(`running ${running.map(Math.round).join(', ')} MiB; left ${left.map(Math.round).join(', ')} MiB`);
  // Measured: 181 to 233 MiB given back each time; 10 MiB at most before the memory was given back (PictureMemory.cs).
  expect(Math.min(...running.map((mib, i) => mib - left[i]!))).toBeGreaterThan(100);
});
