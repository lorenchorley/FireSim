// Pictures of the page, and a check of its buttons. Called by shots.mjs --page.
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

export async function shoot(browser, here) {
  const dir = join(here, 'shots'), url = pathToFileURL(join(here, 'graphic-styles.html')).href; mkdirSync(dir, { recursive: true });
  const ok = (what, yes) => { console.log(yes ? 'ok  ' : 'BAD ', what); if (!yes) process.exitCode = 1; };
  for (const [name, o] of Object.entries({
    'page-light': { viewport: { width: 1280, height: 900 }, colorScheme: 'light', reducedMotion: 'reduce' },
    'page-dark': { viewport: { width: 1280, height: 900 }, colorScheme: 'dark', reducedMotion: 'reduce' },
    'page-phone': { viewport: { width: 390, height: 844 }, colorScheme: 'light', reducedMotion: 'reduce' },
  })) {
    const c = await browser.newContext(o), p = await c.newPage(); const errors = []; p.on('pageerror', (e) => errors.push(e.message)); p.on('console', (m) => m.type() === 'error' && errors.push(m.text())); p.on('request', (r) => { if (!/^(file|data|blob):/.test(r.url())) errors.push(`network: ${r.url()}`); });
    await p.goto(url); await p.waitForTimeout(500);
    await p.screenshot({ path: join(dir, `${name}.png`) });
    if (name !== 'page-phone') await p.screenshot({ path: join(dir, `${name}-full.png`), fullPage: true });
    ok(`${name}: no sideways scrolling`, await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    ok(`${name}: 20 cards, still pictures`, await p.evaluate(() => document.querySelectorAll('.card[data-id]').length === 20 && !document.querySelector('.live')));
    const card = p.locator('.card[data-id=G4]'); await card.scrollIntoViewIfNeeded(); await card.getByRole('radio', { name: 'Keep' }).check({ force: true });
    await card.getByRole('button', { name: /today/i }).click(); ok(`${name}: today's look on the card`, await card.locator('.tag').isVisible());
    await card.locator('.view').click(); await p.keyboard.press('m'); await p.keyboard.press('ArrowRight'); await p.keyboard.press('n'); await p.waitForTimeout(200);
    await p.screenshot({ path: join(dir, `${name}-large.png`) }); await p.keyboard.press('Escape');
    await p.reload(); ok(`${name}: choices are kept`, (await p.locator('#tally').textContent()).startsWith('0 keep, 1 maybe, 1 no'));
    await p.locator('#copy').click(); const t = await p.locator('#text').inputValue(); ok(`${name}: the text`, t.includes('Maybe:\n- G4 Flames with volume') && t.includes('No:\n- G5'));
    await p.getByRole('button', { name: 'Start from this style' }).first().click(); ok(`${name}: a style`, (await p.locator('#tally').textContent()).startsWith('5 keep'));
    await p.getByRole('button', { name: 'Undo' }).click(); ok(`${name}: undo`, (await p.locator('#tally').textContent()).startsWith('0 keep, 1 maybe'));
    ok(`${name}: no errors ${errors.join(' | ')}`, !errors.length); await c.close();
  }
  // With motion: do the cards come alive?
  const c = await browser.newContext({ viewport: { width: 700, height: 500 } }), p = await c.newPage(); const errors = []; p.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  await p.goto(url); await p.locator('.card[data-id=G1]').scrollIntoViewIfNeeded(); await p.waitForFunction(() => document.querySelector('.card[data-id=G1] .live'), null, { timeout: 90000 }).catch(() => {});
  ok(`motion: a card moves ${errors.join(' | ')}`, await p.evaluate(() => !!document.querySelector('.live'))); await p.screenshot({ path: join(dir, 'page-moving.png') });
  await p.locator('.card[data-id=G1] .view').click(); await p.waitForFunction(() => document.querySelector('#bigView.live'), null, { timeout: 60000 }).catch(() => {});
  ok('motion: the large view moves', await p.evaluate(() => !!document.querySelector('#bigView.live'))); await p.screenshot({ path: join(dir, 'page-moving-large.png') }); await c.close();
}
