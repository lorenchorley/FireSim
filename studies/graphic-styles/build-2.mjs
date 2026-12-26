// The second page: graphic-styles-2.html. Called by "node build.mjs 2". Prints the size of each sketch with all that it uses.
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { HEAD, VIEWS, fill, still } from './compose.mjs';
import { LIMIT, TAIL2, everything2 } from './compose-2.mjs';
import { makeNoise, noiseTexture } from './noise.mjs';

export function build(here) {
  const read = (f) => readFileSync(join(here, f), 'utf8'), list = JSON.parse(read('list-2.json')), first = JSON.parse(read('list.json')).sketches, all = everything2(here), shaders = {}, stills = {};
  for (const s of all) {
    stills[s.id] = still(here, s.id); if (!stills[s.id]) console.warn(`no still picture for ${s.id}`);
    if (s.id === 'before-wide') shaders.before = { src: s.src }; // one program for all views
    else if (s.id === 'before-night' || s.id[0] === 'h') shaders[s.id] = { view: s.view, src: s.src };
  }
  for (const s of list.sketches) {
    s.key = `h${s.id.slice(1).padStart(2, '0')}`; const k = all.find((x) => x.id === s.key); if (!k) { console.error(`NO SKETCH for ${s.id}`); process.exitCode = 1; continue; }
    s.today = k.before === 'night' ? 'before-night' : `before-${k.view}`;
  }
  list.sketches = list.sketches.filter((s) => shaders[s.key]);
  list.open = list.open.map((id) => { const { name, text } = first.find((s) => s.id === id), key = `g${id.slice(1).padStart(2, '0')}`; stills[key] = still(here, key); return { id, name, text, key }; });
  const data = JSON.stringify({
    ...list, base: 'before', noise: true, store: 'graphic-styles-2-choices', copyTitle: 'My choices for the look of the fire, second page', compare: 'Before', compareLong: 'The look you kept',
    picks: { key: 'before-near', name: 'Your picks so far', text: 'What you kept on the first page, together in one picture: the flames, the light, the smoke, the embers, the burnt ground, the rock, the sky and the camera. Every sketch below starts from this look.' },
    views: VIEWS, head: HEAD, scene: '', tail: TAIL2, shaders, stills,
  }).replace(/</g, '\\u003c');
  const html = fill(read('page.html'), {
    TITLE: 'Twenty more looks for the fire', NOISE: `${makeNoise}\n${noiseTexture}\n`, COMPARE: 'The look you kept', KEYS: 'Keys: T the look you kept', DATA: data,
    INTRO: 'Mark each one Keep, Maybe or No. Only what you keep will be built. Press a picture to make it large. “Before” shows the look you already kept, in the same view.',
    SOFT: 'Every sketch adds one thing to your picks. Realism goes from 1 (cartoon) to 5 (as real as possible). The cost is a first estimate, not a measurement. Each card also says whether the simulation computes this today: the application may show only what the simulation has.',
  });
  writeFileSync(join(here, 'graphic-styles-2.html'), html);
  const base = shaders.before.src.length;
  for (const [k, s] of Object.entries(shaders)) console.log(`${k.padEnd(13)}${(s.src.length / 1024).toFixed(1).padStart(6)} KB${s.src.length > LIMIT ? `  over 12 KB${k[0] === 'h' && s.src.length > base ? `, ${((s.src.length - base) / 1024).toFixed(1)} more than the kept look` : ''}` : ''}`);
  console.log(`graphic-styles-2.html: ${Math.round(html.length / 1024)} KB, ${list.sketches.length} sketches`);
}
