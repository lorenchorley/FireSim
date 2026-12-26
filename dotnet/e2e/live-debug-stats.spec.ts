/** "Simulation debug statistics" over a real run: the second test of e2e/debug-stats.spec.ts. The Play button pauses, where the original calls the page's session. */
import type { Page } from '@playwright/test';
import { expect, test } from '../../e2e/fixtures';
import { armPopupWatch, popups, session, watchPopups } from '../../e2e/helpers';
import { buildKatoomba, markFire } from './liveKit';

const BAD = /\b(undefined|NaN|Infinity|null)\b|\[object/;
const GROUPS = [
  'Summary',
  'Run',
  'Choices',
  'Grids',
  'Speed',
  'Speed history',
  'Step',
  'Worker duty',
  'Where the time goes',
  'Step quality',
  'Embers',
  'Re-runs',
  'Memory',
  'Display (main thread)',
  'Phone: hardware',
  'Phone: software and graphics',
  'What this phone can do',
  'Recent events',
];

const screen = (page: Page) => page.getByTestId('debug-stats');
const norm = (s: string): string => s.replace(/[   ]/g, ' ').replace(/\s+/g, ' ').trim();

/** Open every collapsed group. */
async function openAllGroups(page: Page): Promise<void> {
  const toggles = screen(page).locator('.mc-toggle');
  const n = await toggles.count();
  expect(n).toBe(GROUPS.length);
  for (let i = 0; i < n; i++) {
    const t = toggles.nth(i);
    if ((await t.getAttribute('aria-expanded')) !== 'true') await t.click();
    await expect(t).toHaveAttribute('aria-expanded', 'true');
  }
}

// The software-drawn 3-D view starves the page in the container at the phone's pixel ratio: the connection to the host then times out.
test.use({ deviceScaleFactor: 1 });

test('on the real engine: the menu row under Settings, live in-place values, Copy as text, the clipboard fallback, Escape and Back', async ({ page }) => {
  test.setTimeout(420_000);
  const external: string[] = [];
  page.on('request', (r) => {
    if (!r.url().startsWith('http://127.0.0.1') && !r.url().startsWith('data:') && !r.url().startsWith('blob:')) external.push(r.url());
  });
  await watchPopups(page);
  await buildKatoomba(page, 'debug=1'); // the 3-D map: its frame statistics and its detailed wind streaks are read below
  await armPopupWatch(page);

  // Mark a fire and play.
  await markFire(page);
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).playing).toBe(true);
  await expect.poll(async () => (await session(page)).headTime, { timeout: 120_000 }).toBeGreaterThan(300);
  // The closest zoom, with the default Wind streaks on (the arrows switch is off): the wind glyphs' row then has the detailed streaks to describe (0.7.0, F5).
  await page.evaluate(() => {
    const v = (window as unknown as { __firesim: { view: { lookAt(x: number, y: number, d: number, az: number, tilt: number, animate?: boolean): void; renderNow(): void } } }).__firesim.view;
    v.lookAt(0, 0, 300, 200, 55, false);
    v.renderNow();
    v.renderNow();
  });

  // The row sits directly under Settings in the main menu.
  const menu = page.getByTestId('menu');
  await menu.click();
  const ids = await page.locator('ul[aria-label="App"] [role=menuitem]').evaluateAll((els) => els.map((e) => e.getAttribute('data-testid')));
  expect(ids).toEqual(['menu-settings', 'menu-debug-stats', 'menu-new']);
  await expect(page.getByTestId('menu-debug-stats')).toContainText('Simulation debug statistics');
  await expect(page.getByTestId('menu-debug-stats')).toContainText('Speed, memory and what this phone can do');

  // Open it while the run plays: it never pauses it.
  const t0 = (await session(page)).viewTime;
  await page.getByTestId('menu-debug-stats').click();
  await expect(screen(page)).toBeVisible({ timeout: 30_000 });
  await expect(page.getByTestId('debug-stats-header')).toContainText('run ');
  await expect(page.getByTestId('debug-stats-header')).toContainText(/seed \d+/);
  await expect(page.getByTestId('debug-stats-headline')).toContainText(/Fast \(surface wind\)|Standard \(3-D air\)|High \(finer 3-D air\)/);
  await expect(page.getByTestId('debug-stats-headline')).toContainText('this phone:');
  await expect(page.getByTestId('debug-stats-header')).not.toContainText('paused');
  await expect(page.getByTestId('debug-stats-state')).toHaveText('Live');
  await openAllGroups(page);
  // The place is a bundled site, named; nothing else identifies it.
  await expect(page.getByTestId('debug-group-run-body')).toContainText('Katoomba');
  expect(norm(await screen(page).innerText())).not.toMatch(BAD);

  // Live: the run clock moves, in the same DOM node (patched in place, no rebuild).
  const clock = page.locator('[data-testid=debug-group-run-body] [data-row=clock] .mc-fact-value');
  await clock.evaluate((el) => ((el as HTMLElement).dataset.mark = 'same'));
  const c0 = norm(await clock.innerText());
  await expect.poll(async () => norm(await clock.innerText()), { timeout: 30_000 }).not.toBe(c0);
  await expect(clock).toHaveAttribute('data-mark', 'same');
  const s1 = await session(page);
  expect(s1.playing).toBe(true);
  expect(s1.viewTime).toBeGreaterThan(t0);
  // Steps taken keep growing too.
  const steps = page.locator('[data-testid=debug-group-step-body] [data-row=steps] .mc-fact-value');
  const n0 = Number(norm(await steps.innerText()));
  await expect.poll(async () => Number(norm(await steps.innerText())), { timeout: 60_000 }).toBeGreaterThan(n0);

  // The phone groups finish reading; the graphics probe works in the test browser (SwiftShader).
  await expect.poll(async () => norm(await page.getByTestId('debug-group-software-body').innerText()), { timeout: 20_000 }).not.toContain('Reading...');
  await expect(page.getByTestId('debug-group-software-body').locator('[data-row=webgl2] .mc-fact-value')).toHaveText('Yes');
  await expect(page.getByTestId('debug-group-hardware-body').locator('[data-row=cores] .mc-fact-value')).toHaveText(/^\d+$/);
  // The frame statistics: the view drew before the screen opened, so there are numbers.
  await expect(page.getByTestId('debug-group-display-body').locator('[data-row=draw-calls] .mc-fact-value')).toHaveText(/^\d+ and \d+$/);
  // The picture tier comes from the view's `qualityInfo` (workstream G): until that exists the row says it is not reported.
  await expect(page.getByTestId('debug-group-display-body').locator('[data-row=picture-quality] .mc-fact-value')).toHaveText(/^(Low|Medium|High) \(|^Not available \(/);
  // The wind glyphs' own row (0.5.0): Off until the switch is on, why nothing is drawn, or the level and what was built; "Not available" where the view has no such layer.
  await expect(page.getByTestId('debug-group-display-body').locator('[data-row=wind-glyphs] .mc-fact-value')).toHaveText(/^(Off|On, |Level \d|Not available \()/);
  // At the closest zoom with only the Wind streaks on the row says what is drawn (the detailed streaks, not "glyphs") and which switch feeds it (0.7.0, F5).
  const glyphRow = page.getByTestId('debug-group-display-body').locator('[data-row=wind-glyphs]');
  await expect(glyphRow.locator('.mc-fact-value')).toHaveText(/^Level 4, detailed streaks (moving|standing still), [\d,]+ lines, [\d,]+ segments, rebuild /, { timeout: 30_000 });
  await expect(glyphRow.locator('.mc-fact-note')).toContainText('Drawn for the Wind streaks switch.');
  await expect(glyphRow.locator('.mc-fact-value')).not.toContainText('glyphs'); // (the lines of the detailed streaks are not glyphs)

  // Copy as text.
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.getByTestId('debug-stats-copy').click();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Copied: these statistics as text, ready to paste.');
  await expect(page.getByTestId('debug-stats-fallback')).toBeHidden();
  const clip = await page.evaluate(() => navigator.clipboard.readText());
  const lines = clip.split('\n');
  expect(lines[0]).toBe('FireSim: Simulation debug statistics');
  expect(lines[1]).toMatch(/^Copied \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \(UTC([+-]\d+(:\d+)?)?\) \| app \S+ \(build \S+, \w+\) \| run \d{2}:\d{2}:\d{2} \| seed \d+$/);
  for (const g of GROUPS) expect(lines, g).toContain(`== ${g} ==`);
  expect(lines[lines.length - 1]).toBe('-- end --');
  expect(clip).toContain('Katoomba');
  expect(clip).toMatch(/\n {2}Wind glyphs: (Off|On, |Level \d|Not available \()/);
  expect(clip).toMatch(/\n {2}Wind glyphs: Level 4, detailed streaks (moving|standing still), [\d,]+ lines, /);
  expect(clip).toContain(await page.evaluate(() => navigator.userAgent));
  expect(clip).not.toMatch(BAD);
  // No coordinates (the user agent's version numbers are the only long decimals), no links.
  expect(clip.split('\n').filter((l) => !l.includes('User agent')).join('\n').replace(/\d+(\.\d+){3}/g, 'version')).not.toMatch(/-?\d{1,3}\.\d{3,}/);
  expect(clip).not.toMatch(/https?:\/\/|-33\.7\d{2}|150\.2\d{2}/);
  // Copying changed nothing: the run still plays.
  expect((await session(page)).playing).toBe(true);

  // The icon in the app bar does the same.
  await page.getByTestId('debug-stats-copy-icon').click();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Copied');

  // A phone that refuses the clipboard: the text appears in a box to touch and hold.
  await page.evaluate(() => {
    Object.defineProperty(navigator.clipboard, 'writeText', { value: () => Promise.reject(new Error('denied')), configurable: true });
    document.execCommand = () => false;
  });
  await page.getByTestId('debug-stats-copy').click();
  const box = page.getByTestId('debug-stats-fallback');
  await expect(box).toBeVisible();
  await expect(page.getByTestId('debug-stats-status')).toContainText('Touch and hold to select, then Copy.');
  const boxText = await box.inputValue();
  expect(boxText.startsWith('FireSim: Simulation debug statistics')).toBe(true);
  expect(boxText.endsWith('-- end --')).toBe(true);

  // The three looks: text of at least 14 px and group headers of at least 44 px (the colours are checked by check:contrast).
  for (const look of ['light', 'dark', 'high-contrast'] as const) {
    await page.evaluate((l) => {
      const r = document.documentElement;
      r.dataset.theme = l === 'dark' ? 'dark' : 'light';
      if (l === 'high-contrast') r.dataset.contrast = 'high';
      else delete r.dataset.contrast;
    }, look);
    const small = await screen(page).evaluate((root) => {
      const bad: string[] = [];
      for (const el of root.querySelectorAll<HTMLElement>('*')) {
        if (el.closest('svg') || el.closest('[hidden]')) continue;
        const own = [...el.childNodes].some((n) => n.nodeType === Node.TEXT_NODE && (n.textContent ?? '').trim());
        if (own && parseFloat(getComputedStyle(el).fontSize) < 14 - 0.01) bad.push(`${el.className || el.tagName}: ${getComputedStyle(el).fontSize}`);
      }
      return bad;
    });
    expect(small, look).toEqual([]);
    const heights = await screen(page).locator('.mc-toggle').evaluateAll((els) => els.map((e) => e.getBoundingClientRect().height));
    for (const hgt of heights) expect(hgt, look).toBeGreaterThanOrEqual(44);
    expect(await page.getByTestId('debug-stats-copy').evaluate((el) => el.getBoundingClientRect().height), `${look} Copy button`).toBeGreaterThanOrEqual(44);
    // An icon button is drawn 40 px and grows its hit area to the tap size with its ::after (components.css), so measure both.
    for (const id of ['debug-stats-close', 'debug-stats-copy-icon', 'debug-stats-copy']) {
      const hit = await page.getByTestId(id).evaluate((el) => {
        const r = el.getBoundingClientRect();
        const a = getComputedStyle(el, '::after');
        return { w: Math.max(r.width, parseFloat(a.width) || 0), h: Math.max(r.height, parseFloat(a.height) || 0) };
      });
      expect(hit.w, `${look} ${id}`).toBeGreaterThanOrEqual(44);
      expect(hit.h, `${look} ${id}`).toBeGreaterThanOrEqual(44);
    }
  }
  await page.evaluate(() => {
    const r = document.documentElement;
    r.dataset.theme = 'light';
    delete r.dataset.contrast;
  });

  // At twice the text size (Android's font scale doubles the type tokens, not the tap size) the Copy button is still 44 px tall:
  // it was 42 px, a small button that only grew with its text.
  await page.evaluate(() => {
    const cs = getComputedStyle(document.documentElement);
    const decl = [
      ...['xs', 'sm', 'md', 'lg', 'xl', '2xl'].map((n) => `--fs-${n}: ${parseFloat(cs.getPropertyValue(`--fs-${n}`)) * 2}px !important`),
      ...['xs', 'sm', 'md', 'lg', 'xl'].map((n) => `--lh-${n}: ${parseFloat(cs.getPropertyValue(`--lh-${n}`)) * 2}px !important`),
    ];
    const st = document.createElement('style');
    st.id = 'e2e-text-200';
    st.textContent = `:root { ${decl.join('; ')} }`;
    document.head.append(st);
  });
  expect(await page.getByTestId('debug-stats-copy').evaluate((el) => el.getBoundingClientRect().height), 'Copy button at 200 % text').toBeGreaterThanOrEqual(44);
  await page.evaluate(() => document.getElementById('e2e-text-200')?.remove());

  // Escape closes it; the run is still playing and focus is back on the menu button.
  await page.keyboard.press('Escape');
  await expect(screen(page)).toHaveCount(0);
  await expect(page.getByTestId('sim')).toBeVisible();
  await expect(menu).toBeFocused();
  expect((await session(page)).playing).toBe(true);

  // Opened again, the hardware Back (history back) closes it, then nothing else of the simulation was touched.
  await menu.click();
  await page.getByTestId('menu-debug-stats').click();
  await expect(screen(page)).toBeVisible();
  await page.goBack();
  await expect(screen(page)).toHaveCount(0);
  await expect(page.getByTestId('sim')).toBeVisible();
  await expect(menu).toBeFocused();

  // From Settings (opened from the menu) while the run plays.
  await menu.click();
  await page.getByTestId('menu-settings').click();
  await expect(page.getByTestId('settings')).toBeVisible();
  const sRow = page.getByTestId('settings-debug-stats');
  await sRow.scrollIntoViewIfNeeded();
  await sRow.click();
  await expect(screen(page)).toBeVisible();
  await expect(page.getByTestId('debug-stats-header')).toContainText('run ');
  await page.keyboard.press('Escape');
  await expect(screen(page)).toHaveCount(0);
  await expect(page.getByTestId('settings')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('settings')).toHaveCount(0);

  // Paused: the header says so.
  await page.getByTestId('play').click();
  await expect.poll(async () => (await session(page)).playing).toBe(false);
  await menu.click();
  await page.getByTestId('menu-debug-stats').click();
  await expect(screen(page)).toBeVisible();
  await expect(page.getByTestId('debug-stats-header')).toContainText('(paused)');
  await expect(page.getByTestId('debug-stats-state')).toHaveText('Paused');
  await page.getByTestId('debug-stats-close').click();
  await expect(screen(page)).toHaveCount(0);

  expect(await popups(page)).toEqual([]);
  expect(external).toEqual([]);
});
