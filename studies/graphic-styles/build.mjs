// Puts the scene, the sketches, the still pictures and the page into one file: graphic-styles.html. Node, no packages.
//   node shots.mjs --stills && node build.mjs
//   node shots.mjs 2 --stills && node build.mjs 2      the second page, graphic-styles-2.html
//   node shots.mjs 3 --stills && node build.mjs 3      the third page, graphic-styles-3.html
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { COMBINED, HEAD, TODAY, VIEWS, everything, fill, full, readSketches, still } from './compose.mjs';

const here = dirname(fileURLToPath(import.meta.url));
if (process.argv[2] === '3') { (await import('./build-3.mjs')).build(here); process.exit(process.exitCode); }
if (process.argv[2] === '2') { (await import('./build-2.mjs')).build(here); process.exit(process.exitCode); }
const list = JSON.parse(readFileSync(join(here, 'list.json'), 'utf8')), sketches = readSketches(here), { scene, list: all } = everything(here);
const tail = full('', '').slice(HEAD.length).replace('\n#line 1\n', '');
const bare = (s) => s.replace(/\/\/[^\n]*/g, '').replace(/[ \t]+$/gm, '').replace(/\n{2,}/g, '\n');
const shaders = { today: { src: TODAY } }, stills = {};
for (const s of all) { if (s.id === 'today-dusk' || !s.id.startsWith('today-')) shaders[s.id] = { view: s.view, src: bare(s.src) }; stills[s.id] = still(here, s.id); }
for (const s of list.sketches) {
  const k = sketches[s.id]; if (!k) throw new Error(`no sketch for ${s.id}`);
  s.key = k.id; s.view = k.view; s.today = s.id === 'G5' ? 'today-dusk' : `today-${k.view}`; if (!stills[s.key]) console.warn(`no still picture for ${s.id}`);
}
const words = { store: 'graphic-styles-choices', copyTitle: 'My choices for the look of the fire', compare: 'Today', compareLong: 'Today’s look' };
const name = (id) => list.sketches.find((s) => s.id === id).name;
for (const s of list.styles) {
  s.key = s.id.toLowerCase(); const c = COMBINED[s.id];
  if (!shaders[s.key]) { s.how = 'Shown as the set of its sketches, not as one picture.'; continue; }
  s.view = c.view; s.today = `today-${c.view}`; const out = s.of.filter((i) => !c.ids.includes(i));
  s.how = out.length ? `One picture with ${c.ids.length} of its ${s.of.length} sketches. Not in this picture: ${out.map(name).join(', ')}. See their own cards.` : 'One picture with all of its sketches together.';
}
const data = JSON.stringify({ ...list, ...words, base: 'today', views: VIEWS, head: HEAD, scene: bare(scene), tail, shaders, stills }).replace(/</g, '\\u003c');
const html = fill(readFileSync(join(here, 'page.html'), 'utf8'), {
  TITLE: 'Twenty looks for the fire', NOISE: '', COMPARE: 'Today’s look', KEYS: 'Keys: T today’s look', DATA: data,
  INTRO: 'Mark each one Keep, Maybe or No. Only what you keep will be built. Press a picture to make it large. “Today” shows the present look in the same view.',
  SOFT: 'Every sketch changes one thing and leaves the rest as it looks today. Realism goes from 1 (cartoon) to 5 (as real as possible). The cost is a first estimate, not a measurement.',
});
writeFileSync(join(here, 'graphic-styles.html'), html);
console.log(`graphic-styles.html: ${Math.round(html.length / 1024)} KB, ${list.sketches.length} sketches, ${Object.keys(shaders).filter((k) => k[0] === 's').length} styles in one picture`);
