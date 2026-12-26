// The third page: as the second, with a second scene (land.glsl). The first lines of a sketch say what it needs:
//   // scene: kept | land     // view: wide near ground rock sky (kept), far above gully (land)     // still: 5     // before: 0.62 (night of the picture to compare with)
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { VIEWS } from './compose.mjs';
import { BEFORE, BEFORE_AT, shake } from './compose-2.mjs';

export const VIEWS3 = { ...VIEWS, far: 5, above: 6, gully: 7 };
const land = (s) => s.replace('kept(p)', 'land(p)');
export function everything3(here) {
  const L = ['land.glsl'], list = Object.keys(VIEWS3).map((v) => ({ id: `before-${v}`, view: v, scene: VIEWS3[v] > 4 ? 'land' : 'kept', src: VIEWS3[v] > 4 ? shake(here, land(BEFORE), L) : shake(here, BEFORE) }));
  for (const f of readdirSync(join(here, 'sketches')).sort()) {
    if (!/^j\d\d\.glsl$/.test(f)) continue;
    const src = readFileSync(join(here, 'sketches', f), 'utf8').replace(/\r/g, ''), tag = (n, or) => new RegExp(`^// ${n}:\\s*([\\w.]+)`, 'm').exec(src)?.[1] ?? or;
    const id = f.slice(0, 3), scene = tag('scene', 'kept'), view = tag('view', scene === 'land' ? 'far' : 'wide'), at = Number(tag('still', 5)), night = tag('before', '');
    list.push({ id, view, scene, at, before: night ? `before-${id}` : '', src: shake(here, src, L) });
    if (night) list.push({ id: `before-${id}`, view, scene, at, src: shake(here, scene === 'land' ? land(BEFORE_AT(night)) : BEFORE_AT(night), L) });
  }
  return list;
}
