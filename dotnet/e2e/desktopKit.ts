/**
 * What the desktop specs share. The stand-in for the desktop host is in the test page /dev/desktop of Fs.Web (the calls of
 * e2e/desktop-stub.init.js of the TypeScript app, made in C#). `?app=1` gives the whole application with that stand-in; without
 * it the page shows the Engine row and a small stand-in for a run, until the simulation screen shows the desktop's labels.
 */
import { expect, type Locator, type Page } from '@playwright/test';

export const CODE = 'ABCD2345';
export const SIZES: [number, number][] = [
  [360, 640],
  [390, 844],
  [412, 915],
  [844, 390],
];
export const LOOKS = ['theme=light', 'theme=dark', 'theme=light&contrast=high'];

const shots = process.env.FS_SHOTS;
export const shot = async (page: Page, name: string): Promise<void> => {
  if (shots) await page.screenshot({ path: `${shots}/u6-${name}.png`, scale: 'css' });
};

/** Errors of the page fail the test that saw them. */
export function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  return errors;
}

/** A query for the test page; `code` puts the desktop's code in the fragment the stand-in shell reports. */
export const devPage = (query = ''): string => `/dev/desktop?mock=1${query ? `&${query}` : ''}`;
export const withCode = `hash=${encodeURIComponent(`code=${CODE}`)}`;

/** Setup of the whole application, past the safety notice. */
export async function openSetup(page: Page, query = ''): Promise<void> {
  await page.goto(devPage(`app=1${query ? `&${query}` : ''}`));
  await expect(page.getByTestId('setup')).toBeVisible();
  await page.waitForTimeout(500);
  if (await page.getByTestId('notice').isVisible()) await page.getByTestId('accept-notice').click();
  await expect(page.getByTestId('notice')).toHaveCount(0);
}

export async function openStandIn(page: Page, query = ''): Promise<void> {
  await page.goto(devPage(query));
  await expect(page.getByTestId('setup')).toBeVisible();
}

export const row = (page: Page): Locator => page.getByTestId('engine-row');
export const codeBox = (page: Page): Locator => page.getByTestId('engine-code');
export const addressBox = (page: Page): Locator => page.getByTestId('engine-address');
export const problem = (page: Page): Locator => page.getByTestId('engine-problem');
export const chip = (page: Page, value: 'device' | 'desktop'): Locator => page.getByTestId('engine').locator(`label.chip[data-value=${value}]`);
export const levelChip = (page: Page, value: 'standard' | 'finer' | 'finest'): Locator => page.getByTestId('desktop-detail').locator(`label.chip[data-value=${value}]`);

/** What the page asked of the stand-in so far, one line a call. */
export const calls = async (page: Page, kind: string): Promise<string[]> =>
  ((await page.getByTestId('dev-calls').textContent()) ?? '').split('\n').filter((l) => l === kind || l.startsWith(`${kind} `));

/** The eight probes of the repo's tap audit: a point around the centre that lands on something else is a hit area under 44 x 44 px. */
export async function missedProbes(loc: Locator): Promise<number> {
  return loc.evaluate((el) => {
    el.scrollIntoView({ block: 'center' });
    const r = el.getBoundingClientRect();
    const cx = r.left + r.width / 2;
    const cy = r.top + r.height / 2;
    const label = el.closest('label');
    return [[-21, 0], [21, 0], [0, -21], [0, 21], [-15, -15], [15, 15], [-15, 15], [15, -15]].filter(([dx, dy]) => {
      const hit = document.elementFromPoint(cx + dx!, cy + dy!);
      return !(hit && (el === hit || el.contains(hit) || (label && label.contains(hit))));
    }).length;
  });
}

/** The row inside the screen, its text of 14 px or more. */
export async function rowLayout(page: Page, testid: string): Promise<{ bad: string[]; small: string[]; scrollW: number; clientW: number }> {
  return page.evaluate((id) => {
    const r = document.querySelector(`[data-testid=${id}]`)!;
    const bad: string[] = [];
    for (const el of r.querySelectorAll('*')) {
      const b = el.getBoundingClientRect();
      if (b.width && (b.right > innerWidth + 1 || b.left < -1)) bad.push(`${el.tagName.toLowerCase()}.${String((el as HTMLElement).className)} ${Math.round(b.left)}..${Math.round(b.right)}`);
    }
    const small: string[] = [];
    for (const el of r.querySelectorAll('.chip-text, .field-label, input, .hint, .callout div, legend')) {
      const fs = parseFloat(getComputedStyle(el).fontSize);
      if (fs < 14) small.push(`${el.tagName.toLowerCase()} ${fs}px`);
    }
    return { bad, small, scrollW: document.documentElement.scrollWidth, clientW: document.documentElement.clientWidth };
  }, testid);
}

/** Every place of the page the code could be: storage, the history entry, a cookie, the names of IndexedDB databases. */
export async function whereIsTheCode(page: Page, code: string): Promise<string[]> {
  return page.evaluate(async (c) => {
    const found: string[] = [];
    for (const [name, s] of [['localStorage', localStorage], ['sessionStorage', sessionStorage]] as const) for (let i = 0; i < s.length; i++) if (`${s.key(i)}=${s.getItem(s.key(i)!)}`.includes(c)) found.push(name);
    if (JSON.stringify(history.state ?? null).includes(c)) found.push('history state');
    if (document.cookie.includes(c)) found.push('cookie');
    for (const d of (await indexedDB.databases?.()) ?? []) if ((d.name ?? '').includes(c)) found.push('indexedDB name');
    return found;
  }, code);
}
