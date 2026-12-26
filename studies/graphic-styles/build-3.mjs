// The third page: graphic-styles-3.html. Called by "node build.mjs 3". Prints the size of each sketch with all that it uses.
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { HEAD, fill, still } from './compose.mjs';
import { LIMIT, TAIL2 } from './compose-2.mjs';
import { VIEWS3, everything3 } from './compose-3.mjs';
import { landTextures, makeLand } from './land.mjs';
import { makeNoise, noiseTexture } from './noise.mjs';

export function build(here) {
  const read = (f) => readFileSync(join(here, f), 'utf8'), list = JSON.parse(read('list-3.json')), old = [...JSON.parse(read('list.json')).sketches, ...JSON.parse(read('list-2.json')).sketches], all = everything3(here), shaders = {}, stills = {};
  const key = (id) => id[0].toLowerCase() + id.slice(1).padStart(2, '0');
  // "Before" is one program for the kept look and one for the land; a view of the land has its own key, and the page finds its program by "same"
  for (const s of all) {
    stills[s.id] = still(here, s.id); if (!stills[s.id]) console.warn(`no still picture for ${s.id}`);
    if (s.id === 'before-wide') shaders.before = { src: s.src }; else if (s.id === 'before-far') shaders.land = { src: s.src }; else if (/j\d\d$/.test(s.id)) shaders[s.id] = { view: s.view, src: s.src };
  }
  for (const v of ['far', 'above', 'gully']) { stills[`land-${v}`] = stills[`before-${v}`]; delete stills[`before-${v}`]; }
  for (const s of list.sketches) {
    s.key = key(s.id); const k = all.find((x) => x.id === s.key); if (!k) { console.error(`NO SKETCH for ${s.id}`); process.exitCode = 1; continue; }
    s.today = k.before || `${k.scene === 'land' ? 'land' : 'before'}-${k.view}`;
  }
  list.sketches = list.sketches.filter((s) => shaders[s.key]);
  list.open = list.open.map((id) => { const { name, text } = old.find((s) => s.id === id), k = key(id); stills[k] = still(here, k); if (!stills[k]) console.warn(`no still picture for ${id}`); return { id, name, text, key: k }; });
  const data = JSON.stringify({
    ...list, base: 'before', noise: true, land: true, store: 'graphic-styles-3-choices', copyTitle: 'My choices for the look of the fire, third page', compare: 'Before', compareLong: 'The look you kept',
    openTitle: 'Still open', openText: 'You marked these Maybe, or did not mark them, on the first two pages. Keep or No? The pictures are the old ones.',
    picks: [
      { key: 'before-near', name: 'Your picks so far, near the fire', text: 'Flames, light, smoke, embers, burnt ground, rock, sky and camera as you kept them.' },
      { key: 'land-far', name: 'Your picks so far, the whole land', text: 'The same choices seen from far away. This land of cliffs and valleys is new, and many sketches below use it.' },
    ],
    views: VIEWS3, head: HEAD, scene: '', tail: TAIL2, shaders, stills,
  }).replace(/</g, '\\u003c');
  const html = fill(read('page.html'), {
    TITLE: 'A third twenty looks for the fire', NOISE: `${makeNoise}\n${noiseTexture}\n${makeLand}\n${landTextures}\n`, COMPARE: 'The look you kept', KEYS: 'Keys: T the look you kept', DATA: data,
    INTRO: 'Mark each one Keep, Maybe or No. Only what you keep will be built. Press a picture to make it large. “Before” shows the look you already kept, in the same view.',
    SOFT: 'Every sketch adds one thing to your picks. Realism goes from 1 (cartoon) to 5 (as real as possible). The cost is a first estimate, not a measurement. Each card also says whether the simulation computes this today: the application may show only what the simulation has.',
  });
  writeFileSync(join(here, 'graphic-styles-3.html'), html); let sum = 0;
  for (const [k, s] of Object.entries(shaders)) { sum += s.src.length; console.log(`${k.padEnd(13)}${(s.src.length / 1024).toFixed(1).padStart(6)} KB  ${all.find((x) => x.id === k)?.scene ?? ''}${s.src.length > LIMIT ? '  over 12 KB' : ''}`); }
  console.log(`graphic-styles-3.html: ${Math.round(html.length / 1024)} KB, ${list.sketches.length} sketches, ${Object.keys(shaders).length} programs, ${Math.round(sum / 1024)} KB of text to prepare`);
}
