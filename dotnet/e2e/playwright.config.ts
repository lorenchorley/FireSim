/**
 * The .NET screens in the container: starts Fs.Web (already built) and runs the specs of this folder against it.
 *   dotnet build ../Fs.Web -c Release && node <repo>/node_modules/@playwright/test/cli.js test -c playwright.config.ts
 */
import { defineConfig, devices } from '@playwright/test';

const port = Number(process.env.FS_WEB_PORT ?? 4180);

export default defineConfig({
  testDir: '.',
  outputDir: process.env.FS_E2E_RESULTS ?? 'test-results',
  timeout: 90_000,
  expect: { timeout: 30_000 },
  workers: 1, // one browser at a time: the machine is small and shared
  retries: 0,
  reporter: [['list']],
  use: {
    ...devices['Pixel 7'],
    baseURL: `http://127.0.0.1:${port}`,
    launchOptions: { args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] },
  },
  webServer: {
    command: `dotnet run --project ../Fs.Web -c Release --no-build -- --port=${port}${process.env.FS_RUNS ? ` --runs=${process.env.FS_RUNS}` : ''}`,
    url: `http://127.0.0.1:${port}/`,
    reuseExistingServer: false,
    timeout: 60_000,
  },
});
