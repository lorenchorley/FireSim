// Puts shader text together: one sketch alone, or several sketches in one picture (the ready-made styles).
import { readFileSync, readdirSync, existsSync } from 'node:fs';
import { join } from 'node:path';

export const VIEWS = { wide: 0, near: 1, ground: 2, rock: 3, sky: 4 };
export const HEAD = '#version 300 es\nprecision highp float;precision highp int;\nuniform vec2 uRes;uniform float uTime;uniform int uView;out vec4 outColour;\n#line 1\n';
const MAIN = '\nvoid main(){vec4 c=vec4(0,0,0,1);mainImage(c,gl_FragCoord.xy);outColour=vec4(c.rgb,1.0);}';
export const TODAY = 'void mainImage(out vec4 c, in vec2 p) { c = vec4(toneMap(today(p)), 1.0); }';

const DUSK = 'void mainImage(out vec4 c, in vec2 p) { gNight = 0.88; c = vec4(toneMap(today(p)), 1.0); }'; // to compare with G5

export function readSketches(here) {
  const out = {};
  for (const f of readdirSync(join(here, 'sketches')).sort()) {
    if (!/^g\d\d\.glsl$/.test(f)) continue;
    const src = readFileSync(join(here, 'sketches', f), 'utf8').replace(/\r/g, '');
    out[`G${Number(f.slice(1, 3))}`] = { id: f.slice(0, 3), src, view: /^\/\/ view:\s*(\w+)/.exec(src)?.[1] ?? 'wide', at: Number(/^\/\/ still:\s*([\d.]+)/m.exec(src)?.[1] ?? 5) };
  }
  return out;
}
export const readScene = (here) => readFileSync(join(here, 'scene.glsl'), 'utf8').replace(/\r/g, '');
export const full = (scene, src) => `${HEAD}${scene}\n#line 1\n${src}${MAIN}`;

// Which sketches one picture can hold, in drawing order. The rest of a style shows another place, another time of day,
// or draws the whole picture itself: the page says so.
export const COMBINED = {
  S1: { view: 'wide', ids: ['G14', 'G1', 'G7', 'G11', 'G18'] },
  S2: { view: 'wide', ids: ['G14', 'G2', 'G7', 'G12', 'G18'] },
  S3: { view: 'wide', ids: ['G16', 'G3', 'G8', 'G12', 'G18'] },
  S4: { view: 'near', ids: ['G16', 'G15', 'G3', 'G8', 'G12'] },
  S5: { view: 'near', ids: ['G16', 'G15', 'G4', 'G9'] },
};

// Each sketch draws on the picture of the one before it: its calls for the ground and for today's fire, smoke and embers
// are answered by the functions below, and its own names get a prefix so that they do not clash.
export function combine(ids, sketches) {
  const toy = ids.includes('G14');
  let s = `vec3 cRo, cRd, cC; float cDepth;
void cCamera(in vec2 pixel, out vec3 ro, out vec3 rd) { ro = cRo; rd = cRd; }
vec3 cBase(vec3 ro, vec3 rd, out float depth) { depth = cDepth; return cC; }
vec3 cPass(vec3 c, vec3 ro, vec3 rd, float depth) { cDepth = depth; return c; }
vec3 cSame(vec3 c) { return c; }
#define camera cCamera
#define baseScene cBase
#define todayFire cPass
#define todaySmoke cPass
#define todayEmbers cPass
#define toneMap cSame
`;
  for (const id of ids) {
    let src = sketches[id].src.replace(/\/\/[^\n]*/g, '');
    const names = new Set(['mainImage']);
    let depth = 0;
    for (const line of src.split('\n')) {
      if (depth === 0) {
        const m = /^(?:const\s+)?(?:float|int|bool|void|vec[234]|mat[234])\s+(\w+)/.exec(line);
        if (m) { names.add(m[1]); for (const x of line.matchAll(/,\s*(\w+)\s*=/g)) if (!line.includes('(')) names.add(x[1]); }
        const d = /^#define\s+(\w+)/.exec(line); if (d) names.add(d[1]);
      }
      for (const ch of line) depth += ch === '{' ? 1 : ch === '}' ? -1 : 0;
    }
    for (const n of names) src = src.replace(new RegExp(`(?<![\\w.])${n}\\b`, 'g'), `${id}_${n}`);
    s += `${src}\n`;
  }
  s += `#undef camera
#undef baseScene
#undef todayFire
#undef todaySmoke
#undef todayEmbers
#undef toneMap
void mainImage(out vec4 colour, in vec2 pixel) {
  vec4 q; ${ids.includes('G18') ? 'gTreeLean = vec2(0.20 + 0.05 * sin(uTime * 1.05), 0.0); gSway = 0.03;' : ''}
  camera(pixel, cRo, cRd); ${toy ? '' : 'cC = baseScene(cRo, cRd, cDepth);'}
${ids.map((id) => `  ${id}_mainImage(q, pixel); cC = q.rgb; gNight = 0.0; gLeaf = 1.0;`).join('\n')}
${ids.some((id) => ['G11', 'G12', 'G13'].includes(id)) ? '' : '  cC = todayEmbers(cC, cRo, cRd, cDepth);'}
  colour = vec4(toneMap(cC), 1.0);
}`;
  return s;
}

export function everything(here) {
  const sketches = readSketches(here), scene = readScene(here), list = [];
  for (const v of Object.keys(VIEWS)) list.push({ id: `today-${v}`, view: v, src: TODAY });
  list.push({ id: 'today-dusk', view: 'wide', src: DUSK });
  for (const k of Object.keys(sketches)) list.push({ id: sketches[k].id, view: sketches[k].view, at: sketches[k].at, src: sketches[k].src });
  for (const [k, c] of Object.entries(COMBINED)) if (c.ids.every((i) => sketches[i])) list.push({ id: k.toLowerCase(), view: c.view, src: combine(c.ids, sketches) });
  return { scene, list };
}
export const still = (here, id) => { const f = join(here, 'stills', `${id}.jpg`); return existsSync(f) ? readFileSync(f).toString('base64') : ''; };
// Puts texts at the marks of page.html.
export const fill = (page, texts) => page.replace(/\r/g, '').replace(/\/\*([A-Z]+)\*\//g, (m, k) => texts[k] ?? m);
