/** The tests of e2e/ui.spec.ts about Setup, Settings and the first screen, on the .NET screens. */
import { expect, test } from '../../e2e/fixtures';
import { acceptNotice } from '../../e2e/helpers';

test('settings switch to the night theme; belt kit computes RH live', async ({ page }) => {
  await page.goto('/?mock=1&theme=light');
  await acceptNotice(page);
  await page.getByTestId('open-settings').click();
  await expect(page.getByTestId('settings')).toBeVisible();
  await page.getByTestId('theme').getByRole('radio', { name: 'Night' }).check();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  // The step options: a finer picture interval and the solver step are settings too.
  await expect(page.getByTestId('time-step').getByRole('radio')).toHaveCount(6);
  await expect(page.getByTestId('solver-step').getByRole('radio')).toHaveCount(4);
  await page.getByTestId('time-step').getByRole('radio', { name: '10 s' }).check({ force: true });
  await expect(page.getByTestId('time-step').getByRole('radio', { name: '10 s' })).toBeChecked();
  await page.getByTestId('close-settings').click();
  await expect(page.getByTestId('settings')).toHaveCount(0);

  await page.getByTestId('weather-source').getByRole('radio', { name: 'Belt kit' }).check();
  await page.getByTestId('belt-dry').fill('30');
  await page.getByTestId('belt-wet').fill('20');
  // 30 °C dry / 20 °C wet bulb at ~950 m → about 41 % (≈ 39 % at sea level).
  await expect(page.getByTestId('belt-rh')).toHaveText(/RH 4[01]%/);
  await page.getByTestId('belt-wet').fill('31');
  await expect(page.getByTestId('belt-rh')).toHaveText('RH –');
});

test('the TRAINING strip keeps its full wording wherever it fits (360 px phones too), never clips, and shortens only when it must', async ({ page }) => {
  const strip = async (vw: number, vh: number, query: string, scale = 1) => {
    await page.setViewportSize({ width: vw, height: vh });
    await page.goto(`/?mock=1&${query}`);
    await expect(page.getByTestId('training-badge')).toBeVisible();
    if (scale !== 1) {
      await page.evaluate((k) => {
        const cs = getComputedStyle(document.documentElement);
        const decl = ['xs', 'sm', 'md', 'lg', 'xl', '2xl'].map((n) => `--fs-${n}: ${parseFloat(cs.getPropertyValue(`--fs-${n}`)) * k}px !important`);
        const st = document.createElement('style');
        st.textContent = `:root { ${decl.join('; ')} }`;
        document.head.append(st);
      }, scale);
      await page.waitForTimeout(150);
    }
    return page.getByTestId('training-badge').evaluate((s) => {
      const shown = (sel: string): boolean => getComputedStyle(s.querySelector(sel)!).display !== 'none';
      const r = s.getBoundingClientRect();
      return { full: shown('.badge-full'), short: shown('.badge-short'), clipped: s.scrollWidth > s.clientWidth + 1, onScreen: r.left >= 0 && r.right <= window.innerWidth + 1 };
    });
  };
  const expectWording = (s: { full: boolean; short: boolean; clipped: boolean; onScreen: boolean }, wording: 'full' | 'short', what: string): void => {
    expect(s.full, `${what}: full wording`).toBe(wording === 'full');
    expect(s.short, `${what}: short wording`).toBe(wording === 'short');
    expect(s.clipped, `${what}: not clipped`).toBe(false);
    expect(s.onScreen, `${what}: inside the screen`).toBe(true);
  };
  expectWording(await strip(360, 740, 'theme=light'), 'full', '360 x 740, light'); // 28 em used to put these phones on the short wording
  expectWording(await strip(360, 640, 'theme=dark'), 'full', '360 x 640, night');
  expectWording(await strip(390, 844, 'theme=light'), 'full', '390 x 844, light');
  expectWording(await strip(844, 390, 'theme=light'), 'full', '844 x 390, light');
  expectWording(await strip(412, 915, 'theme=light&contrast=high'), 'full', '412 x 915, high contrast');
  expectWording(await strip(390, 844, 'theme=light&contrast=high'), 'short', '390 x 844, high contrast (bold caps are wider)');
  expectWording(await strip(320, 640, 'theme=light'), 'short', '320 x 640, light');
  expectWording(await strip(412, 915, 'theme=light', 2), 'short', '412 x 915 at 200 % text');
  expectWording(await strip(844, 390, 'theme=light', 2), 'full', '844 x 390 at 200 % text (the wide screen still has the room)');
});

test('the safety notice opens at its top on a short screen (title and first lines in sight), and its button is reachable by scrolling', async ({ page }) => {
  for (const [vw, vh] of [
    [844, 390],
    [360, 640],
  ] as const) {
    await page.setViewportSize({ width: vw, height: vh });
    await page.goto('/?mock=1&theme=light');
    await expect(page.getByTestId('notice')).toBeVisible();
    await page.waitForTimeout(400); // the focus lands one frame after the dialog opens
    const open = await page.evaluate(() => {
      const modal = document.querySelector('.modal.notice') as HTMLElement;
      const title = document.getElementById('notice-title') as HTMLElement;
      const t = title.getBoundingClientRect();
      const m = modal.getBoundingClientRect();
      return { scrollTop: modal.scrollTop, titleInSight: t.top >= m.top - 1 && t.bottom <= innerHeight, focused: document.activeElement?.getAttribute('data-testid') };
    });
    expect(open.scrollTop, `${vw}x${vh}: the dialog starts at its top`).toBe(0);
    expect(open.titleInSight, `${vw}x${vh}: the title is in sight`).toBe(true);
    expect(open.focused, 'the accept button still has the focus (keyboard users)').toBe('accept-notice');
    await acceptNotice(page); // scrolls the button into view and taps it
    await page.evaluate(() => localStorage.clear()); // the notice is shown once per device: show it again for the next size
  }
});
