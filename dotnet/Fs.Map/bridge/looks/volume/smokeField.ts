/**
 * The simulated smoke as a small 3-D picture for the smoke shader: how much smoke, how warm the air is, and how much sunlight
 * reaches each place through the smoke. Columns follow the ground of the air model; heights are closer together near the ground.
 * Without a smoke field (the fast air has none) the same estimated column as today is used (src/render/smokeLayer.ts, plumeColumn).
 * Pure: no drawing, no write to the air.
 */
import type { AtmosphereView } from '../../../../../src/core/types';
import { airHas, airLayout } from '../../../../../src/core/airView';
import { agedTone, AGED } from './smokeKinds';
import type { Puff } from '../../../../../src/render/smokeLayer';

/** Levels of the picture. */
export const LEVELS = 40;
/** Amounts are stored up to this many times the reference. */
export const MOST = 4;
/** Part of the light that is lost per metre at the reference amount. The shader uses the same value. */
export const DARKNESS = 0.011;
/**
 * Part of the light that is lost per metre in one model unit of smoke. The model makes 1e-7 units per joule of fire heat
 * (src/atmosphere/params.ts, smokePerJ). With 18.6 MJ and about 15 g of fine particles for one kilogram of fuel that is about
 * 8 g/m3 for one unit, and smoke takes about 4.6 m2 of light per gram: the value that later papers take from the review of
 * Reid et al. 2005 (doi:10.5194/acp-5-827-2005), read in their summaries and not checked in the review. The 15 g is an assumption. Today's puffs count one whole unit as thick smoke: real runs reach a few thousandths, so they hardly show.
 */
export const LOSS_PER_UNIT = 36;
/** The amount of smoke that counts as thick (model units). */
export const REFERENCE = DARKNESS / LOSS_PER_UNIT;
/** Air this much warmer than its surroundings (K) carries smoke as dark as it was made. */
const WARM = 25;
/** Less than this part of the reference is no smoke (the model spreads traces everywhere). */
export const TRACE = 0.012;

export interface SmokeField {
  /** Cells; 0 in nx when there is no smoke at all. */
  nx: number;
  ny: number;
  /** West edge, south edge, width, height (m). */
  place: [number, number, number, number];
  /** Height of the picture above the ground of the model (m). Level k stands at top * ((k + 0.5) / LEVELS)^2. */
  top: number;
  /** Ground of the model at each column (m above sea level). */
  ground: Float32Array<ArrayBuffer>;
  /** How still the air is that carries the smoke of each column (`calmColumns`): 0 moving, 1 still. */
  calm: Float32Array<ArrayBuffer>;
  /** Four bytes per place: smoke before, smoke now, colour (0 black, 0.5 grey, 1 white), sunlight. Smoke is the square root of amount / (MOST * reference). */
  data: Uint8Array<ArrayBuffer>;
  /** The box that holds all smoke: lowest and highest east, north, height above the ground of the model. */
  box: [number, number, number, number, number, number];
  /** The amount that counts as thick smoke. */
  reference: number;
  /** True for the estimated column. */
  estimated: boolean;
}

const levelHeight = (top: number, k: number): number => top * ((k + 0.5) / LEVELS) ** 2;

/** An empty picture on the grid of the air. */
function blank(nx: number, ny: number, place: SmokeField['place'], top: number, ground: Float32Array<ArrayBuffer>, reference: number, estimated: boolean): SmokeField {
  return { nx, ny, place, top, ground, calm: new Float32Array(nx * ny), data: new Uint8Array(nx * ny * LEVELS * 4), box: [0, 0, 0, 0, 0, 0], reference, estimated };
}

/** `tones`: the colour of the smoke at each cell of the air (smokeKinds.ts); without it dark where the air is hot, pale where it has cooled. */
export function smokeFromAir(atm: AtmosphereView, base: number, tones: Float32Array | null = null): SmokeField | null {
  if (!airHas(atm, 'smoke')) return null;
  const { nx, ny, x0, y0, cellSize: h } = atm.grid;
  const plane = nx * ny;
  if (!atm.smoke.some((v) => v > 0)) return null;
  const flat = airLayout(atm) === 'flat';
  const warm = airHas(atm, 'theta');
  const datum = atm.baseM ?? base;
  const top = atm.topM ?? atm.levels[atm.nz - 1]!;
  const ground = new Float32Array(plane);
  for (let c = 0; c < plane; c++) ground[c] = datum + atm.terrainHeight[c]!;
  const f = blank(nx, ny, [x0 - h / 2, y0 - h / 2, nx * h, ny * h], top, ground, REFERENCE, false);
  const amount = new Float32Array(plane * LEVELS);
  const above = new Float32Array(atm.nz);
  for (let c = 0; c < plane; c++) {
    const g = atm.terrainHeight[c]!;
    const J = flat || !atm.topM ? 1 : 1 - g / atm.topM;
    for (let l = 0; l < atm.nz; l++) above[l] = flat ? atm.levels[l]! - g : atm.levels[l]! * J;
    let l = 0;
    while (l < atm.nz - 1 && above[l]! < 0) l++;
    // At the sides of the model the smoke ends: let it thin out there instead of being cut.
    const i = c % nx;
    const j = (c / nx) | 0;
    const side = Math.min(1, Math.min(i, j, nx - 1 - i, ny - 1 - j) / 2);
    for (let k = 0; k < LEVELS; k++) {
      const z = levelHeight(top, k);
      while (l < atm.nz - 1 && above[l + 1]! < z) l++;
      const m = Math.min(l + 1, atm.nz - 1);
      const t = m === l ? 0 : Math.max(0, Math.min(1, (z - above[l]!) / (above[m]! - above[l]!)));
      const a = l * plane + c;
      const b = m * plane + c;
      amount[k * plane + c] = (atm.smoke[a]! * (1 - t) + atm.smoke[b]! * t) * side;
      const hot = warm ? Math.min(1, Math.max(0, (atm.thetaAnomaly[a]! * (1 - t) + atm.thetaAnomaly[b]! * t) / WARM)) : 0;
      f.data[(k * plane + c) * 4 + 2] = 255 * (tones ? agedTone(tones[a]! * (1 - t) + tones[b]! * t, hot) : AGED * (1 - hot));
    }
  }
  store(f, amount);
  if (airHas(atm, 'wind')) f.calm = calmColumns(atm);
  return f;
}

/** Air faster than this (m/s, level and upright) carries smoke in billows; slower than the first number it lies in sheets. */
const STILL = { level: [2, 5], upright: [0.3, 1.2], warm: [1, 5] } as const;

/**
 * Smoke in the valley and under a lid (H7, J7): how still the simulated air is around the smoke of each column, weighted with the
 * smoke. A column where the fire breaks through has warm air that rises: it stays a column. Without smoke: the mean of all columns.
 */
export function calmColumns(atm: AtmosphereView): Float32Array<ArrayBuffer> {
  const plane = atm.grid.nx * atm.grid.ny;
  const warm = airHas(atm, 'theta');
  const out = new Float32Array(plane);
  const fall = (v: number, [a, b]: readonly [number, number]): number => 1 - Math.min(1, Math.max(0, (v - a) / (b - a)));
  let sum = 0;
  let all = 0;
  for (let c = 0; c < plane; c++) {
    let s = 0;
    let w = 0;
    for (let l = 0; l < atm.nz; l++) {
      const o = l * plane + c;
      const a = atm.smoke[o]!;
      if (!(a > 0)) continue;
      s += a * fall(Math.hypot(atm.u[o]!, atm.v[o]!), STILL.level) * fall(Math.abs(atm.w[o]!), STILL.upright) * (warm ? fall(atm.thetaAnomaly[o]!, STILL.warm) : 1);
      w += a;
    }
    out[c] = w > TRACE * REFERENCE ? s / w : -1;
    if (out[c]! < 0) continue;
    sum += s;
    all += w;
  }
  const mean = all > 0 ? sum / all : 0;
  for (let c = 0; c < plane; c++) if (out[c]! < 0) out[c] = mean;
  return out;
}

/** The estimated column of today's look, for air without smoke. */
export function smokeFromPuffs(puffs: readonly Puff[], groundAt: (x: number, y: number) => number, cells = 56): SmokeField | null {
  if (puffs.length === 0) return null;
  let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity, top = 0; // prettier-ignore
  for (const p of puffs) {
    x0 = Math.min(x0, p.x - p.radius);
    x1 = Math.max(x1, p.x + p.radius);
    y0 = Math.min(y0, p.y - p.radius);
    y1 = Math.max(y1, p.y + p.radius);
  }
  const h = Math.max(x1 - x0, y1 - y0) / cells;
  const nx = Math.max(2, Math.ceil((x1 - x0) / h));
  const ny = Math.max(2, Math.ceil((y1 - y0) / h));
  const plane = nx * ny;
  const ground = new Float32Array(plane);
  for (let c = 0; c < plane; c++) ground[c] = groundAt(x0 + ((c % nx) + 0.5) * h, y0 + (((c / nx) | 0) + 0.5) * h);
  for (const p of puffs) top = Math.max(top, p.z + p.radius - groundAt(p.x, p.y));
  const f = blank(nx, ny, [x0, y0, nx * h, ny * h], top, ground, 1, true);
  const amount = new Float32Array(plane * LEVELS);
  for (let o = 2; o < f.data.length; o += 4) f.data[o] = 255 * AGED;
  for (const p of puffs) {
    const r = Math.max(p.radius, h);
    const a = Math.max(0, Math.floor((p.x - r - x0) / h));
    const b = Math.min(nx - 1, Math.floor((p.x + r - x0) / h));
    const c = Math.max(0, Math.floor((p.y - r - y0) / h));
    const d = Math.min(ny - 1, Math.floor((p.y + r - y0) / h));
    for (let j = c; j <= d; j++) {
      for (let i = a; i <= b; i++) {
        const col = j * nx + i;
        const dx = x0 + (i + 0.5) * h - p.x;
        const dy = y0 + (j + 0.5) * h - p.y;
        for (let k = 0; k < LEVELS; k++) {
          const dz = ground[col]! + levelHeight(top, k) - p.z;
          const q = 1 - (dx * dx + dy * dy + dz * dz) / (r * r);
          if (q <= 0) continue;
          const o = k * plane + col;
          amount[o] = amount[o]! + p.alpha * q * q * 0.9;
          f.data[o * 4 + 2] = Math.min(f.data[o * 4 + 2]!, 255 * AGED * (1 - p.heat * q));
        }
      }
    }
  }
  store(f, amount);
  return f;
}

function store(f: SmokeField, amount: Float32Array): void {
  const { nx, ny, place } = f;
  const plane = nx * ny;
  const h = place[2] / nx;
  let i0 = nx, i1 = -1, j0 = ny, j1 = -1, k1 = -1; // prettier-ignore
  for (let o = 0; o < amount.length; o++) {
    const s = amount[o]! / f.reference;
    if (s < TRACE) continue;
    f.data[o * 4 + 1] = Math.max(1, Math.min(255, Math.round(255 * Math.sqrt((s - TRACE) / MOST))));
    const i = o % nx;
    const j = ((o / nx) | 0) % ny;
    const k = (o / plane) | 0;
    if (i < i0) i0 = i;
    if (i > i1) i1 = i;
    if (j < j0) j0 = j;
    if (j > j1) j1 = j;
    if (k > k1) k1 = k;
  }
  if (k1 < 0) {
    f.nx = 0;
    return;
  }
  // One cell around, where the card blends the last smoke with nothing.
  f.box = [
    place[0] + Math.max(0, i0 - 1) * h, place[0] + Math.min(nx, i1 + 2) * h, place[1] + Math.max(0, j0 - 1) * h, place[1] + Math.min(ny, j1 + 2) * h, 0,
    levelHeight(f.top, Math.min(LEVELS - 1, k1 + 1)),
  ]; // prettier-ignore
}

/** Amount of smoke at a byte of the picture, in parts of the reference. */
export const amountOf = (byte: number): number => (byte / 255) ** 2 * MOST;

/**
 * Sunlight through the smoke, from the top down: each place takes the light of the level above it, in the direction of the
 * sun, less what the smoke between them holds back. `toSun` is a unit vector: east, north, up.
 */
export function lightSmoke(f: SmokeField, toSun: readonly [number, number, number]): void {
  const { nx, ny, data, place, top } = f;
  const plane = nx * ny;
  const h = place[2] / nx;
  if (toSun[2] <= 0) {
    for (let o = 3; o < data.length; o += 4) data[o] = 255;
    return;
  }
  // A sun just above the ground would reach across the whole picture in one level.
  const up = Math.max(0.12, toSun[2]);
  const flat = Math.hypot(toSun[0], toSun[1]) || 1;
  const across = Math.sqrt(1 - up * up) / up;
  const ex = (toSun[0] / flat) * across;
  const ey = (toSun[1] / flat) * across;
  let above = new Float32Array(plane);
  let here = new Float32Array(plane);
  for (let k = LEVELS - 1; k >= 0; k--) {
    const rise = k === LEVELS - 1 ? 0 : levelHeight(top, k + 1) - levelHeight(top, k);
    const di = (ex * rise) / h;
    const dj = (ey * rise) / h;
    const way = rise / up;
    for (let j = 0; j < ny; j++) {
      for (let i = 0; i < nx; i++) {
        const c = j * nx + i;
        const o = (k * plane + c) * 4;
        let depth = 0;
        if (rise > 0) {
          const x = i + di;
          const y = j + dj;
          if (x >= 0 && y >= 0 && x <= nx - 1 && y <= ny - 1) {
            const a = Math.min(nx - 2, x | 0);
            const b = Math.min(ny - 2, y | 0);
            const u = x - a;
            const v = y - b;
            const m = b * nx + a;
            depth = (above[m]! * (1 - u) + above[m + 1]! * u) * (1 - v) + (above[m + nx]! * (1 - u) + above[m + nx + 1]! * u) * v;
            const s = data[((k + 1) * plane + Math.round(y) * nx + Math.round(x)) * 4 + 1]!;
            depth += (amountOf(s) + amountOf(data[o + 1]!)) * 0.5 * DARKNESS * way;
          } else depth = amountOf(data[o + 1]!) * 0.5 * DARKNESS * way;
        }
        here[c] = depth;
        data[o + 3] = Math.round(255 * Math.exp(-depth));
      }
    }
    [above, here] = [here, above];
  }
}

/** The new picture starts from the old one: its smoke of now becomes the smoke of before (with `mix` 0 to 1 between its own two). */
export function carryOver(next: SmokeField, old: SmokeField | null, mix: number): boolean {
  if (!old || old.nx !== next.nx || old.ny !== next.ny || old.top !== next.top || old.place.some((v, i) => v !== next.place[i])) {
    for (let o = 0; o < next.data.length; o += 4) next.data[o] = next.data[o + 1]!;
    return false;
  }
  const scale = Math.sqrt(old.reference / next.reference);
  for (let o = 0; o < next.data.length; o += 4) next.data[o] = Math.min(255, Math.round((old.data[o]! * (1 - mix) + old.data[o + 1]! * mix) * scale));
  for (const i of [0, 2, 4] as const) next.box[i] = Math.min(next.box[i], old.box[i]);
  for (const i of [1, 3, 5] as const) next.box[i] = Math.max(next.box[i], old.box[i]);
  return true;
}
