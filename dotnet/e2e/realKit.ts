/**
 * What the specs against the real C# host share on the screens' side: the whole application on /dev/desktop?real=1 (no stand-in;
 * the link is opened by the program that holds the screens), the real builder on the bundled Katoomba ground, and the debug hook.
 */
import { expect, type Page } from '@playwright/test';
import { chooseKatoombaOffline } from '../../e2e/desktopStub';

export async function openApp(page: Page, query: string): Promise<void> {
  await page.goto(`/dev/desktop?app=1&real=1&debug=1&${query}`);
  await expect(page.getByTestId('setup')).toBeVisible();
  await page.waitForTimeout(500);
  if (await page.getByTestId('notice').isVisible()) await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
}

/** The Katoomba demo at 6 km, the fast tier, preset weather, offline: the model is built in seconds. Then Build. */
export async function chooseAndBuild(page: Page): Promise<void> {
  await chooseKatoombaOffline(page);
  await page.getByTestId('extent').getByRole('radio', { name: '6 km' }).check({ force: true });
  await page.getByTestId('detail').getByRole('radio', { name: /^Fast/ }).check({ force: true });
  await page.getByTestId('build').click();
}

export interface Run {
  hasSnapshot: boolean;
  headTime: number;
  viewTime: number;
  playing: boolean;
  error: string | null;
  ignitions: { id: string; time: number }[];
  edits: { id: string; time: number }[];
}

export const state = (page: Page): Promise<Run> =>
  page.evaluate(() => {
    type S = Omit<Run, 'hasSnapshot' | 'edits'> & { snapshot: unknown; edits: { edit: { id: string }; time: number }[] };
    const s = (window as unknown as { __firesim?: { session?: { state: { get(): S } } } }).__firesim?.session?.state.get();
    return {
      hasSnapshot: !!s?.snapshot,
      headTime: s?.headTime ?? 0,
      viewTime: s?.viewTime ?? 0,
      playing: s?.playing ?? false,
      error: s?.error ?? null,
      ignitions: (s?.ignitions ?? []).map((i) => ({ id: i.id, time: i.time })),
      edits: (s?.edits ?? []).map((e) => ({ id: e.edit.id, time: e.time })),
    };
  });

export const head = async (page: Page): Promise<number> => (await state(page)).headTime;

export async function firstPicture(page: Page): Promise<void> {
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 120_000 });
  await expect.poll(async () => (await state(page)).hasSnapshot, { message: 'the first picture', timeout: 90_000 }).toBe(true);
}

/**
 * Opens the Simulation debug statistics, reads its "Run" group and closes it again. The run is paused first, as the TypeScript
 * spec does: a software-drawn 3-D view that plays can hold the page for longer than a click waits.
 */
export async function runStatistics(page: Page): Promise<string> {
  const run = await state(page);
  if (run.playing && !run.error) await page.getByTestId('play').click();
  await page.getByTestId('menu').click();
  await page.getByTestId('menu-debug-stats').click();
  await expect(page.getByTestId('debug-stats')).toBeVisible({ timeout: 30_000 });
  await page.getByTestId('debug-group-run').click();
  await expect(page.getByTestId('debug-group-run-body')).toContainText('Platform');
  const text = await page.getByTestId('debug-group-run-body').innerText();
  await page.getByTestId('debug-stats-close').click();
  await expect(page.getByTestId('debug-stats')).toHaveCount(0);
  return text;
}

export async function leaveToSetup(page: Page): Promise<void> {
  await page.getByTestId('menu').click();
  await page.getByTestId('menu-new').click();
  await expect(page.getByTestId('setup')).toBeVisible();
}
