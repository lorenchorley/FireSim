/** What a test sets in the host (Fs.Web/TestDoors.cs): there the screens run in the host, not in the page. */
import type { Page } from '@playwright/test';
import { expect } from '../../e2e/fixtures';

/**
 * How a test opens the application: the real builder and engine, on the 2-D map (without a graphics card the 3-D map takes a
 * minute to draw). FS_MOCK=1: the demo engine, to see which of the two a failure is about.
 */
export const APP = process.env.FS_MOCK ? 'mock=1' : 'debug=1&scene=2d';

export const AREA_ID = 'e2e-area';

/** An answer for the addresses that start with `match`: a redirect to `location`, else a page. */
export interface ShortLinkAnswer {
  match: string;
  location?: string;
  status?: number;
  body?: string;
  delayMs?: number;
}

let made = 0;

/** Gives the answers of Google for one page. Returns the query to open the application with. */
export async function answerShortLinks(page: Page, answers: ShortLinkAnswer[], query = `${APP}&theme=light`): Promise<string> {
  const id = `${process.pid}-${++made}`;
  expect((await page.request.post(`/test/links/${id}`, { data: answers })).ok()).toBe(true);
  return `${query}&links=${id}`;
}

/** The addresses that the application asked for. */
export async function shortLinkCalls(page: Page, query: string): Promise<string[]> {
  const res = await page.request.get(`/test/links/${new URLSearchParams(query).get('links')}`);
  return (await res.json()) as string[];
}

export async function saveArea(page: Page): Promise<void> {
  expect((await page.request.post('/test/area')).ok()).toBe(true);
}

export async function removeArea(page: Page): Promise<void> {
  expect((await page.request.delete('/test/area')).ok()).toBe(true);
}

export async function areaStored(page: Page): Promise<{ meta: boolean; items: number }> {
  return (await (await page.request.get('/test/area')).json()) as { meta: boolean; items: number };
}

/** The names of everything the application stored in the host. */
export async function storedKeys(page: Page): Promise<string[]> {
  return (await (await page.request.get('/test/keys')).json()) as string[];
}

/** From now on the store refuses every delete (true), or deletes again (false). */
export async function refuseDeletes(page: Page, on: boolean): Promise<void> {
  expect((await page.request.post(`/test/refuse/${on}`)).ok()).toBe(true);
}
