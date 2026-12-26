/**
 * Specs of the TypeScript application (../../e2e) that run unchanged against the .NET one, with the real engine. The others are
 * carried over in this folder, because they need something that the .NET page does not have (a web worker, a lazy chunk, `pause`,
 * `controller` or `app` on the test hook).
 *   dotnet build ../Fs.Web -c Release && node <repo>/node_modules/@playwright/test/cli.js test -c originals.config.ts
 */
import { defineConfig } from '@playwright/test';
import base from './playwright.config';

const port = Number(process.env.FS_WEB_PORT ?? 4180);

export default defineConfig(base, {
  testDir: '../../e2e',
  testMatch: ['datasets.spec.ts', 'debug-stats.spec.ts', 'model-card.spec.ts', 'pace.spec.ts', 'speed-test.spec.ts', 'validity-engines.spec.ts'],
  grep: [
    /data sets before a run/,
    /before any run: opens from Setup and from Settings/,
    /model card from Setup/,
    /model card, lazy chunk: two taps at once/,
    /the debug hook does nothing without/,
    /closing the screen mid-test stops it/,
    /the validation card shows the figures/,
  ],
  use: { baseURL: `http://localhost:${port}` }, // the originals tell the application's own requests from others by this name
});
