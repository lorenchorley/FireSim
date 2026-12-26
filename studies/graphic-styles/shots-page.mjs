// Pictures of the page, and a check of its buttons. Called by shots.mjs --page.
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

export async function shoot(browser, here, page = 1) {
  const second = page > 1, third = page === 3;
  const L = ['G', 'H', 'J'][page - 1], file = `graphic-styles${second ? `-${page}` : ''}.html`, four = ['Flames with volume', 'Flames behind dark smoke', 'Two fronts meet'][page - 1], pre = second ? `page${page}` : 'page';
  const dir = join(here, 'shots'), url = pathToFileURL(join(here, file)).href; mkdirSync(dir, { recursive: true });
  const ok = (what, yes) => { console.log(yes ? 'ok  ' : 'BAD ', what); if (!yes) process.exitCode = 1; };
  for (const [name, o] of Object.entries({
    [`${pre}-light`]: { viewport: { width: 1280, height: 900 }, colorScheme: 'light', reducedMotion: 'reduce' },
    [`${pre}-dark`]: { viewport: { width: 1280, height: 900 }, colorScheme: 'dark', reducedMotion: 'reduce' },
    [`${pre}-phone`]: { viewport: { width: 390, height: 844 }, colorScheme: 'light', reducedMotion: 'reduce' },
  })) {
    const c = await browser.newContext(o), p = await c.newPage(); const errors = []; p.on('pageerror', (e) => errors.push(e.message)); p.on('console', (m) => m.type() === 'error' && errors.push(m.text())); p.on('request', (r) => { if (!/^(file|data|blob):/.test(r.url())) errors.push(`network: ${r.url()}`); });
    await p.goto(url); await p.waitForTimeout(500);
    await p.screenshot({ path: join(dir, `${name}.png`) });
    if (!name.endsWith('phone')) await p.screenshot({ path: join(dir, `${name}-full.png`), fullPage: true });
    ok(`${name}: no sideways scrolling`, await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    ok(`${name}: 20 cards, still pictures`, await p.evaluate(() => document.querySelectorAll('.card[data-id]').length === 20 && !document.querySelector('.live')));
    const card = p.locator(`.card[data-id=${L}4]`); await card.scrollIntoViewIfNeeded(); await card.getByRole('radio', { name: 'Keep' }).check({ force: true });
    await card.getByRole('button', { name: second ? /you kept/i : /today/i }).click(); ok(`${name}: the look to compare with on the card`, await card.locator('.tag').isVisible());
    await card.locator('.view').click(); await p.keyboard.press('m'); await p.keyboard.press('ArrowRight'); await p.keyboard.press('n'); await p.waitForTimeout(200);
    await p.screenshot({ path: join(dir, `${name}-large.png`) }); await p.keyboard.press('Escape');
    await p.reload(); ok(`${name}: choices are kept`, (await p.locator('#tally').textContent()).startsWith('0 keep, 1 maybe, 1 no'));
    await p.locator('#copy').click(); const t = await p.locator('#text').inputValue(); ok(`${name}: the text`, t.includes(`Maybe:\n- ${L}4 ${four}`) && t.includes(`No:\n- ${L}5`));
    if (second) {
      const line = p.locator('.lines li').nth(3); await line.scrollIntoViewIfNeeded(); await line.getByRole('radio', { name: 'Keep' }).check({ force: true }); await p.reload(); await p.locator('#copy').click();
      ok(`${name}: the open ones are in the text`, (third ? /Still open:\n- G2 .*not chosen yet\n- G3 .*\n- G8 .*\n- G18 .*: Keep\n- H2 .*\n- H4 .*\n- H5 .*\n- H10 .*not chosen yet/ : /Still open from the first page:\n- G2 .*not chosen yet\n- G3 .*\n- G8 .*\n- G18 .*: Keep/).test(await p.locator('#text').inputValue()));
      ok(`${name}: picks at the top, no styles, all pictures there`, await p.evaluate(() => !!document.querySelector('.picks img') && !document.body.innerText.includes('Start from this style') && [...document.querySelectorAll('.picks img, .card img, .lines img')].every((i) => i.src.startsWith('data:image/jpeg;base64,/9j/'))));
      ok(`${name}: 20 answers on the simulation`, await p.evaluate(() => [...document.querySelectorAll('.card')].filter((c) => /The simulation has this today: (yes|no|partly)/.test(c.textContent)).length === 20));
    } else {
    await p.getByRole('button', { name: 'Start from this style' }).first().click(); ok(`${name}: a style`, (await p.locator('#tally').textContent()).startsWith('5 keep'));
    await p.getByRole('button', { name: 'Undo' }).click(); ok(`${name}: undo`, (await p.locator('#tally').textContent()).startsWith('0 keep, 1 maybe'));
    }
    ok(`${name}: no errors ${errors.join(' | ')}`, !errors.length); await c.close();
  }
  // With motion: do the cards come alive?
  const c = await browser.newContext({ viewport: { width: 700, height: 500 } }), p = await c.newPage(); const errors = []; p.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  await p.goto(url); await p.locator(`.card[data-id=${L}1]`).scrollIntoViewIfNeeded(); await p.waitForFunction((L) => document.querySelector(`.card[data-id=${L}1] .live`), L, { timeout: 90000 }).catch(() => {});
  ok(`motion: a card moves ${errors.join(' | ')}`, await p.evaluate(() => !!document.querySelector('.live'))); await p.screenshot({ path: join(dir, `${pre}-moving.png`) });
  await p.locator(`.card[data-id=${L}1] .view`).click(); await p.waitForFunction(() => document.querySelector('#bigView.live'), null, { timeout: 60000 }).catch(() => {});
  ok('motion: the large view moves', await p.evaluate(() => !!document.querySelector('#bigView.live'))); await p.screenshot({ path: join(dir, `${pre}-moving-large.png`) }); await c.close();
}
