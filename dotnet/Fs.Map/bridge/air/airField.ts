/**
 * The simulated air between two snapshots, for the particles. Pure: no Three.js, no DOM.
 *
 * In space it reads the model's own cells the way the engine and src/render/atmosphereSampler.ts do: the four columns
 * around the point, each searched in its own height coordinate, then blended (airField.test.ts compares the two).
 *
 * INTERPOLATION IN TIME, which is not simulated: the engine publishes the air once per snapshot. Between two snapshots
 * every value goes in a straight line from the first to the second. A gust or an eddy that came and went between two
 * snapshots is therefore not there. Outside the two snapshots the nearest one is held.
 */
import type { AtmosphereView } from '../../../../src/core/types';
import { airHas, airLayout } from '../../../../src/core/airView';

/** What `at` writes: wind east, north and up (m/s), smoke (model units), height above the model's ground (m). */
export const AIR_VALUES = 5;

/** The air of one snapshot with the four values of a cell side by side, so one lookup stays in one place of the memory. */
function packed(a: AtmosphereView): Float32Array {
  const n = a.grid.nx * a.grid.ny * a.nz;
  const out = new Float32Array(n * 4);
  const smoke = airHas(a, 'smoke');
  for (let k = 0; k < n; k++) {
    out[k * 4] = a.u[k]!;
    out[k * 4 + 1] = a.v[k]!;
    out[k * 4 + 2] = a.w[k]!;
    out[k * 4 + 3] = smoke ? a.smoke[k]! : 0;
  }
  return out;
}

const packs = new WeakMap<AtmosphereView, Float32Array>();
const packOf = (a: AtmosphereView): Float32Array => {
  let p = packs.get(a);
  if (!p) packs.set(a, (p = packed(a)));
  return p;
};

/** The two snapshots can be blended cell by cell only when they were made on the same cells. */
export function sameCells(a: AtmosphereView, b: AtmosphereView): boolean {
  const g = a.grid;
  const h = b.grid;
  return g.nx === h.nx && g.ny === h.ny && g.cellSize === h.cellSize && g.x0 === h.x0 && g.y0 === h.y0 && a.nz === b.nz && airLayout(a) === airLayout(b) && a.topM === b.topM;
}

export class AirPair {
  readonly nx: number;
  readonly ny: number;
  readonly nz: number;
  readonly cell: number;
  readonly xMin: number;
  readonly xMax: number;
  readonly yMin: number;
  readonly yMax: number;
  readonly t0: number;
  readonly t1: number;
  /** Height above sea level of the model's lowest ground and of its top (m). */
  readonly base: number;
  readonly top: number;
  readonly hasSmoke: boolean;
  private readonly a: Float32Array;
  private readonly b: Float32Array;
  private readonly h0: Float32Array;
  private readonly levels: Float32Array;
  private readonly tf: boolean;
  private readonly invTop: number;

  private constructor(first: AtmosphereView, readonly last: AtmosphereView, t0: number, t1: number, base: number) {
    const g = last.grid;
    this.nx = g.nx;
    this.ny = g.ny;
    this.nz = last.nz;
    this.cell = g.cellSize;
    this.xMin = g.x0;
    this.yMin = g.y0;
    this.xMax = g.x0 + (g.nx - 1) * g.cellSize;
    this.yMax = g.y0 + (g.ny - 1) * g.cellSize;
    this.t0 = t0;
    this.t1 = t1;
    this.base = last.baseM ?? base;
    this.a = packOf(first);
    this.b = packOf(last);
    this.h0 = last.terrainHeight;
    this.levels = last.levels;
    this.tf = airLayout(last) === 'terrain-following';
    const topM = last.topM ?? 0;
    this.invTop = this.tf && topM > 0 ? 1 / topM : 0;
    this.top = this.base + (this.invTop > 0 ? topM : last.levels[last.nz - 1]!);
    this.hasSmoke = airHas(last, 'smoke');
  }

  /**
   * The air from `before` (time t0) to `after` (time t1), or null when `after` holds no three-dimensional wind. A `before`
   * that is missing, later, or on other cells is left out: the air of `after` is then used alone.
   */
  static of(before: AtmosphereView | null | undefined, t0: number, after: AtmosphereView | null | undefined, t1: number, base: number): AirPair | null {
    if (!after || !airHas(after, 'wind') || after.grid.nx < 2 || after.grid.ny < 2 || after.nz < 2) return null;
    if (after.terrainHeight.length < after.grid.nx * after.grid.ny) return null;
    if (before && t0 < t1 && airHas(before, 'wind') && sameCells(before, after)) return new AirPair(before, after, t0, t1, base);
    return new AirPair(after, after, t1, t1, base);
  }

  /** The two snapshots carry different air, so the time inside the pair matters. */
  get moves(): boolean {
    return this.t1 > this.t0;
  }

  /** Height of the model's ground at a point (m above sea level): smoother than the ground that is drawn. */
  groundAt(x: number, y: number): number {
    const nx = this.nx;
    const fx = Math.max(0, Math.min(nx - 1, (x - this.xMin) / this.cell));
    const fy = Math.max(0, Math.min(this.ny - 1, (y - this.yMin) / this.cell));
    const i = Math.min(fx | 0, nx - 2);
    const j = Math.min(fy | 0, this.ny - 2);
    const tx = fx - i;
    const ty = fy - j;
    const c = j * nx + i;
    const h = this.h0;
    return this.base + (1 - ty) * ((1 - tx) * h[c]! + tx * h[c + 1]!) + ty * ((1 - tx) * h[c + nx]! + tx * h[c + nx + 1]!);
  }

  /** Height above sea level of the middle of level `l` in column `c` (m). */
  levelHeight(c: number, l: number): number {
    const h = this.h0[c]!;
    return this.tf ? this.base + h + this.levels[l]! * (1 - h * this.invTop) : this.base + this.levels[l]!;
  }

  /**
   * The largest smoke value of the later snapshot, a list of its cells above `share` of it as [column, level, ...], and for
   * each of them the part (0 to 1) of all that smoke that lies in the list up to and with it.
   */
  smokyCells(share: number): { peak: number; cells: Int32Array; upTo: Float64Array } {
    const n = this.nx * this.ny * this.nz;
    let peak = 0;
    for (let k = 0; k < n; k++) peak = Math.max(peak, this.b[k * 4 + 3]!);
    const found: number[] = [];
    const plane = this.nx * this.ny;
    if (peak > 0) for (let k = 0; k < n; k++) if (this.b[k * 4 + 3]! >= share * peak) found.push(k % plane, (k / plane) | 0);
    const upTo = new Float64Array(found.length / 2);
    let sum = 0;
    for (let i = 0; i < upTo.length; i++) {
      const [c, l] = [found[i * 2]!, found[i * 2 + 1]!];
      const deep = (this.levels[Math.min(this.nz - 1, l + 1)]! - this.levels[Math.max(0, l - 1)]!) / 2;
      upTo[i] = sum += this.b[(l * plane + c) * 4 + 3]! * deep;
    }
    for (let i = 0; i < upTo.length; i++) upTo[i]! /= sum;
    return { peak, cells: Int32Array.from(found), upTo };
  }

  /** The air at (x, y, z above sea level) and time t, into `out` (see AIR_VALUES). Allocates nothing. */
  at(x: number, y: number, z: number, t: number, out: Float64Array): void {
    const nx = this.nx;
    const nz = this.nz;
    const lv = this.levels;
    const h0 = this.h0;
    const a = this.a;
    const b = this.b;
    let fx = (x - this.xMin) / this.cell;
    let fy = (y - this.yMin) / this.cell;
    fx = fx < 0 ? 0 : fx > nx - 1 ? nx - 1 : fx;
    fy = fy < 0 ? 0 : fy > this.ny - 1 ? this.ny - 1 : fy;
    const i = Math.min(fx | 0, nx - 2);
    const j = Math.min(fy | 0, this.ny - 2);
    const tx = fx - i;
    const ty = fy - j;
    const c0 = j * nx + i;
    const m = this.t1 > this.t0 ? Math.max(0, Math.min(1, (t - this.t0) / (this.t1 - this.t0))) : 1;
    const zr = z - this.base;
    const plane = nx * this.ny * 4;
    let u = 0;
    let v = 0;
    let w = 0;
    let s = 0;
    let ground = 0;
    let k = 0;
    for (let q = 0; q < 4; q++) {
      const c = c0 + (q & 1) + (q >> 1) * nx;
      const qw = (q & 1 ? tx : 1 - tx) * (q >> 1 ? ty : 1 - ty);
      const h = h0[c]!;
      ground += qw * h;
      const zeta = this.tf ? (zr - h) / (1 - h * this.invTop) : zr;
      // The level below the point: found by stepping from the one of the column before, which is nearly always the same.
      while (k > 0 && lv[k]! > zeta) k--;
      while (k < nz - 2 && lv[k + 1]! <= zeta) k++;
      let f = (zeta - lv[k]!) / (lv[k + 1]! - lv[k]!);
      f = f < 0 ? 0 : f > 1 ? 1 : f;
      const lo = k * plane + c * 4;
      const hi = lo + plane;
      const wLo = qw * (1 - f);
      const wHi = qw * f;
      const aLo = wLo * (1 - m);
      const aHi = wHi * (1 - m);
      const bLo = wLo * m;
      const bHi = wHi * m;
      u += aLo * a[lo]! + aHi * a[hi]! + bLo * b[lo]! + bHi * b[hi]!;
      v += aLo * a[lo + 1]! + aHi * a[hi + 1]! + bLo * b[lo + 1]! + bHi * b[hi + 1]!;
      w += aLo * a[lo + 2]! + aHi * a[hi + 2]! + bLo * b[lo + 2]! + bHi * b[hi + 2]!;
      s += aLo * a[lo + 3]! + aHi * a[hi + 3]! + bLo * b[lo + 3]! + bHi * b[hi + 3]!;
    }
    out[0] = u;
    out[1] = v;
    out[2] = w;
    out[3] = s;
    out[4] = zr - ground;
  }
}
