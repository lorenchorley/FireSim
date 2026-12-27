/**
 * Specs of the TypeScript application (../../e2e) that run unchanged against the .NET one, with the real engine. The others are
 * carried over in this folder, because they need something that .NET does not have (a web worker, a lazy chunk, `openDatasets` on
 * the test hook, data sets in the demo engine).
 * Left out of the originals named here, with the reason:
 *   model card "on the real engine": it reads the dock in the instant of the click on the tab Stats; here the screen is drawn a
 *     moment later (model-card-live.spec.ts has the same steps and waits).
 *   "the validation card shows the figures" (validity-engines.spec.ts): validity-engines.spec.ts of this folder replaces it.
 *   dotnet build ../Fs.Web -c Release && node <repo>/node_modules/@playwright/test/cli.js test -c originals.config.ts
 */
import { defineConfig } from '@playwright/test';
import base from './playwright.config';

const port = Number(process.env.FS_WEB_PORT ?? 4180);

export default defineConfig(base, {
  testDir: '../../e2e',
  testMatch: ['datasets.spec.ts', 'debug-stats.spec.ts', 'model-card.spec.ts', 'pace.spec.ts', 'speed-test.spec.ts'],
  grep: [
    /data sets before a run/,
    /before any run: opens from Setup and from Settings/,
    /on the real engine: the menu row under Settings/,
    /model card from Setup/,
    /model card, lazy chunk: two taps at once/,
    /the debug hook does nothing without/,
    /closing the screen mid-test stops it/,
  ],
  use: {
    baseURL: `http://localhost:${port}`, // the originals tell the application's own requests from others by this name
    deviceScaleFactor: 1, // the software-drawn 3-D view starves the page in the container at the phone's pixel ratio
  },
});
