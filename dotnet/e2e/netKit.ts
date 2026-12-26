/**
 * What the carried-over specs need and the TypeScript application does not: the .NET screen shows at once and its map
 * and run come a moment later, and a click is answered by the server, so a state is waited for and not read at once.
 */
import type { Page } from '@playwright/test';

/** The specs' handle is complete: the map is there and the run has published its state. */
export async function simReady(page: Page, timeout = 180_000): Promise<void> {
  await page.waitForFunction(() => {
    const f = (window as unknown as { __firesim?: { session?: unknown; view?: unknown; scenario?: unknown } }).__firesim;
    return !!f?.session && !!f.view && !!f.scenario;
  }, undefined, { timeout });
}
