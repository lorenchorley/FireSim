/**
 * A jump far beyond the computed range that is cancelled, then an exact jump.
 * The steps of the end of app.spec.ts (which says why they are apart), on the same fire. The 3-D picture is not drawn (app-kit.ts).
 */
import { expect, test } from '../../e2e/fixtures';
import { jumpWithPopover, pickViewMode, session, tapTimeline, viewMenuAction, waitForSeekEnd } from '../../e2e/helpers';
import { escarpmentRun } from './app-kit';

test('real engine end to end: a far jump cancelled, then an exact jump', async ({ page }) => {
  test.setTimeout(400_000);
  const { D, done } = await escarpmentRun(page);
  await jumpWithPopover(page, 7200);
  await expect.poll(async () => (await session(page)).viewTime, { timeout: 200_000 }).toBe(7200); // (computed, then shown)
  const after = await session(page);

  // ── A jump far beyond the computed range: one tap on the timeline; its progress shows on the track (for the README) ──
  const head0 = (await session(page)).headTime;
  await pickViewMode(page, 'top');
  await viewMenuAction(page, 'fly-fire');
  await tapTimeline(page, D * 0.92);
  await expect(page.getByTestId('seek-status')).toBeVisible();
  await expect.poll(async () => (await session(page)).seekProgress, { timeout: 90_000 }).toBeGreaterThan(0.3);
  expect((await session(page)).seekTarget).not.toBeNull();
  expect((await session(page)).playing).toBe(false); // the clock waits while the jump computes
  // Cancel it part-way: the view stays where the computation had got to, and the session is still fully usable.
  await page.getByTestId('seek-cancel').click();
  await expect.poll(async () => (await session(page)).seekTarget).toBeNull();
  const stopped = await session(page);
  expect(stopped.seekTarget).toBeNull();
  expect(stopped.playing).toBe(false);
  expect(stopped.viewTime).toBeGreaterThan(head0);
  expect(stopped.viewTime).toBeLessThan(D * 0.92);
  // Then an exact jump: 16:00 (4 h), typed. It lands precisely there.
  await jumpWithPopover(page, 4 * 3600);
  await expect.poll(async () => (await session(page)).seekTarget !== null || (await session(page)).viewTime === 4 * 3600, { timeout: 10_000 }).toBe(true);
  const exact = await waitForSeekEnd(page, 150_000);
  expect(exact.viewTime).toBe(4 * 3600);
  expect(exact.playing).toBe(false);
  expect(exact.area).toBeGreaterThan(after.area);
  await expect(page.getByTestId('clock')).toHaveText(/16:00/);
  await done();
});
