// The second page: scene.glsl + kept.glsl + one sketch, and of these only the functions that the sketch really uses,
// because the time that Windows needs to prepare a sketch grows with its text.
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { HEAD, VIEWS, readScene } from './compose.mjs';

export const LIMIT = 12 * 1024;
export const bare = (s) => s.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\/\/[^\n]*/g, '').replace(/[ \t]+/g, ' ').replace(/ ?([{}();,=+*/<>?:&|-]) ?/g, '$1').replace(/\n\s*/g, '\n').replace(/([;{},])\n/g, '$1').replace(/(\d\.)0(?!\d)/g, '$1').replace(/(^|[^\w.])0\.(?=\d)/g, '$1.').trim();
export const BEFORE = 'void mainImage(out vec4 c, in vec2 p) { c = vec4(toneMap(kept(p)), 1.0); }';
// The same at another time of day: 0 afternoon, 1 night. For a sketch with a line "// before: 0.62".
export const BEFORE_AT = (night) => BEFORE.replace('{', `{ gNight = ${night};`);

// Cuts a text into its top-level parts. #define and #if stay with every sketch that has them.
function parts(text) {
  const out = []; let depth = 0, start = 0;
  const src = text.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\/\/[^\n]*/g, '');
  for (let i = 0; i < src.length; i++) {
    const c = src[i];
    if (c === '#' && depth === 0 && !src.slice(start, i).trim()) { const e = src.indexOf('\n', i); out.push(src.slice(i, e < 0 ? src.length : e)); i = e < 0 ? src.length : e; start = i + 1; continue; }
    if (c === '{') depth++; else if (c === '}') { depth--; if (depth === 0 && !/^\s*(,|;)/.test(src.slice(i + 1)) && /\)\s*\{/.test(src.slice(start, i))) { out.push(src.slice(start, i + 1)); start = i + 1; } } else if (c === ';' && depth === 0) { out.push(src.slice(start, i + 1)); start = i + 1; }
  }
  return out.map((t) => t.trim()).filter(Boolean).map((t) => {
    if (t[0] === '#') return { text: t, names: [/^#define\s+(\w+)/.exec(t)?.[1]].filter(Boolean), always: !/^#define/.test(t) };
    const f = /^(?:highp\s+|mediump\s+)?\w+\s+(\w+)\s*\([^)]*\)\s*\{/.exec(t); if (f) return { text: t, names: [f[1]] };
    const s = /^struct\s+(\w+)/.exec(t); if (s) return { text: t, names: [s[1]] };
    return { text: t, names: [...t.replace(/\([^()]*(\([^()]*\)[^()]*)*\)/g, '').replace(/^(const|uniform)\s+/, '').replace(/^(highp|lowp|mediump)\s+/, '').replace(/^\w+\s*(\[[^\]]*\])?/, '').matchAll(/(?:^|,)\s*(\w+)/g)].map((m) => m[1]) };
  });
}
const cheap = { noise: 'float noise(vec3 p) { return n1(p); }', fbm: 'float fbm(vec3 p, int octaves) { return n4(p); }' };
export function shake(here, sketch, more = []) { // more: other files of functions. A function of the sketch replaces one with the same name in them.
  const own = parts(sketch), mine = new Set(more.length ? own.flatMap((p) => p.names) : []), replaced = new Set();
  const all = [...parts(readScene(here)).map((p) => (cheap[p.names[0]] ? { ...p, text: cheap[p.names[0]] } : p)), ...parts(readFileSync(join(here, 'kept.glsl'), 'utf8').replace(/\r/g, '')), ...more.flatMap((f) => parts(readFileSync(join(here, f), 'utf8').replace(/\r/g, '')))].filter((p) => { const hit = p.names.find((n) => mine.has(n)); if (hit) replaced.add(hit); return !hit; }).concat(own);
  // n1 and n4 are used before their place in kept.glsl
  const first = all.filter((p) => ['uNoise', 'n1', 'n4'].includes(p.names[0])), list = [...first, ...all.filter((p) => !first.includes(p))];
  const used = new Set(list.filter((p) => p.always || p.names.includes('mainImage'))), queue = [...used];
  while (queue.length) for (const w of new Set(queue.pop().text.match(/\b[A-Za-z_]\w*/g))) for (const p of list) if (!used.has(p) && p.names.includes(w)) { used.add(p); queue.push(p); }
  // the replaced functions are announced first, because functions before the sketch use them
  const early = own.filter((p) => used.has(p) && replaced.has(p.names[0]) && /^\w+\s+\w+\s*\(/.test(p.text)).map((p) => `${bare(p.text.slice(0, p.text.indexOf('{')))};\n`).join('');
  return early + list.filter((p) => used.has(p)).map((p) => (p.text[0] === '#' ? p.text : bare(p.text))).join('\n');
}
export const TAIL2 = '\nvoid main(){vec4 c=vec4(0,0,0,1);mainImage(c,gl_FragCoord.xy);outColour=vec4(c.rgb,1.0);}';
export function everything2(here) {
  const list = Object.keys(VIEWS).map((v) => ({ id: `before-${v}`, view: v, src: shake(here, BEFORE) }));
  for (const f of readdirSync(join(here, 'sketches')).sort()) {
    if (!/^h\d\d\.glsl$/.test(f)) continue;
    const src = readFileSync(join(here, 'sketches', f), 'utf8').replace(/\r/g, ''), tag = (n, or) => new RegExp(`^// ${n}:\\s*([\\w.]+)`, 'm').exec(src)?.[1] ?? or;
    list.push({ id: f.slice(0, 3), view: tag('view', 'wide'), at: Number(tag('still', 5)), before: tag('before', '') ? `before-${f.slice(0, 3)}` : '', src: shake(here, src) });
    const k = list.at(-1); if (k.before) list.push({ id: k.before, view: k.view, at: k.at, src: shake(here, BEFORE_AT(tag('before'))) });
  }
  return list;
}
export const full2 = (src) => `${HEAD}${src}${TAIL2}`;
