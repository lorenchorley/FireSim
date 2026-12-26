/**
 * Tools to build the mesh of one plant: round wood, pieces with a picture of leaves, small round flowers. Pure: no drawing, no random
 * numbers of the machine. The small vector functions and `numbers` are copied from ../treeMaker.ts (they are not exported there).
 *
 * A plant is built at its true proportions (one unit = its height). `finish` then brings it to the unit space of PlantMesh.
 */
import { PlantPart, type PlantMesh } from '../treeMaker';
import { SHEET_SIDE, type SpeciesTile } from './leafSheet';

export type V3 = [number, number, number];
export const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
export const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
export const mul = (a: V3, s: number): V3 => [a[0] * s, a[1] * s, a[2] * s];
export const cross = (a: V3, b: V3): V3 => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
export const mix = (a: V3, b: V3, t: number): V3 => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
export const length = (a: V3): number => Math.hypot(a[0], a[1], a[2]);
export const unit = (a: V3): V3 => mul(a, 1 / (length(a) || 1));
export const clamp = (v: number, lo = 0, hi = 1): number => Math.min(hi, Math.max(lo, v));
export const lerp = (a: number, b: number, t: number): number => a + (b - a) * t;
export const TURN = Math.PI * 2;
export const GOLDEN = 2.39996;

export function numbers(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = Math.imul(a ^ (a >>> 15), a | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** A line of wood that was drawn, kept so that leaves can grow from it after a fire. */
export interface Limb {
  line: V3[];
  radii: number[];
  /** 0 trunk to 1 twig. */
  thin: number;
}

export interface Card {
  at: V3;
  right: V3;
  up: V3;
  half: [number, number];
  tile: SpeciesTile;
  /** Middle of the clump: the piece takes light as a part of a round clump. */
  from: V3;
  clump: number;
  /** When it burns, 0 first to 1 last. */
  order: number;
  part?: number;
  /** 0: light of the round clump, 1: light of the flat piece itself. */
  flat?: number;
  /** Folds the piece along a diagonal by this part of its size: leaves in depth for the same triangles. */
  fold?: number;
}

export class PlantBuilder {
  readonly limbs: Limb[] = [];
  private readonly m: PlantMesh = { pos: [], nor: [], uv: [], mat: [], idx: [] };
  private readonly cards: { from: number; area: number }[] = [];

  /** `metres`: height of a usual plant, so that bark has the right grain. */
  constructor(private readonly metres: number) {}

  get triangles(): number {
    return this.m.idx.length / 3;
  }

  private point(p: V3, n: V3, u: number, v: number, part: number, light: number, order: number, clump: number): number {
    const m = this.m;
    m.pos.push(p[0], p[1], p[2]);
    m.nor.push(n[0], n[1], n[2]);
    m.uv.push(u, v);
    m.mat.push(part, light, order, clump);
    return m.pos.length / 3 - 1;
  }

  /**
   * Round wood along a line. `foot` makes it wider at some places of a ring (roots); `root` is how thin it counts at its first two rings,
   * so that the bark of the trunk goes on over the beginning of a limb. u goes round (whole numbers, one for about a metre), v along (one for two metres): the scale of the bark pictures. */
  wood(line: V3[], radii: number[], sides: number, thin: number, o: { foot?: (y: number, a: number) => number; root?: number } = {}): Limb {
    const round = Math.max(1, Math.round(TURN * (radii[0]! * 0.6 + radii[radii.length - 1]! * 0.4) * this.metres));
    let side: V3 | null = null;
    let v = (line[0]![1] * this.metres) / 2;
    let before: number[] | null = null;
    line.forEach((c, i) => {
      if (i > 0) v += (length(sub(c, line[i - 1]!)) * this.metres) / 2;
      const along = unit(sub(line[Math.min(line.length - 1, i + 1)]!, line[Math.max(0, i - 1)]!));
      let s: V3 = side ?? (Math.abs(along[0]) < 0.9 ? [1, 0, 0] : [0, 0, 1]);
      s = unit(sub(s, mul(along, s[0] * along[0] + s[1] * along[1] + s[2] * along[2])));
      side = s;
      const t = cross(along, s);
      const ring: number[] = [];
      const here = o.root !== undefined && i < 2 ? o.root : thin;
      for (let k = 0; k <= sides; k++) {
        const a = (k / sides) * TURN;
        const n = add(mul(s, Math.cos(a)), mul(t, Math.sin(a)));
        ring.push(this.point(add(c, mul(n, radii[i]! * (o.foot ? o.foot(c[1], a) : 1))), n, (k / sides) * round, v, PlantPart.Wood, 1, here, 0));
      }
      if (before) for (let k = 0; k < sides; k++) this.m.idx.push(before[k]!, ring[k]!, before[k + 1]!, before[k + 1]!, ring[k]!, ring[k + 1]!);
      before = ring;
    });
    const limb = { line, radii, thin };
    this.limbs.push(limb);
    return limb;
  }

  /** A flat piece with one tile of the leaf sheet. */
  card(c: Card): void {
    const part = c.part ?? PlantPart.Leaf;
    const face = unit(cross(c.right, c.up));
    const start = this.m.idx.length;
    const bent = (c.fold ?? 0) * Math.min(c.half[0], c.half[1]);
    const ids = [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([x, y]) => {
      const p = add(add(add(c.at, mul(c.right, x! * c.half[0])), mul(c.up, y! * c.half[1])), mul(face, x! * y! * bent));
      const o = unit(sub(p, c.from));
      const s = face[0] * o[0] + face[1] * o[1] + face[2] * o[2] < 0 ? -1 : 1;
      const n = unit(add(mix(unit(add(o, [0, 0.35, 0])), mul(face, s), c.flat ?? 0.35), [0, 0.05, 0]));
      const [u, v] = tileUv(c.tile, x! * 0.5 + 0.5, y! * 0.5 + 0.5);
      return this.point(p, n, u, v, part, 1, c.order, c.clump);
    }); // prettier-ignore
    this.m.idx.push(ids[0]!, ids[1]!, ids[2]!, ids[0]!, ids[2]!, ids[3]!);
    this.cards.push({ from: start, area: c.half[0] * c.half[1] * 4 });
  }

  /** A long leaf or frond that bends: a strip along a line, with a fold in the middle when `fold` is not 0. `mirror`: the tile holds one side only. */
  strip(line: V3[], wide: (t: number) => number, tile: SpeciesTile, o: { clump: number; order: number; part?: number; fold?: number; across?: V3 | ((t: number) => V3); mirror?: boolean }): void {
    const fold = o.fold ?? 0;
    const start = this.m.idx.length;
    let before: number[] | null = null;
    line.forEach((c, i) => {
      const t = i / (line.length - 1);
      const along = unit(sub(line[Math.min(line.length - 1, i + 1)]!, line[Math.max(0, i - 1)]!));
      const given = typeof o.across === 'function' ? o.across(t) : o.across;
      const across = unit(given ?? (Math.abs(along[1]) > 0.995 ? [1, 0, 0] : cross(along, [0, 1, 0])));
      const over = unit(cross(across, along));
      const w = wide(t);
      const xs = fold ? [-1, 0, 1] : [-1, 1];
      const row = xs.map((x) => {
        const p = add(add(c, mul(across, x * w)), mul(over, -Math.abs(x) * fold * w));
        const [u, v] = tileUv(tile, o.mirror ? Math.abs(x) : x * 0.5 + 0.5, t);
        return this.point(p, unit(add(over, mul(across, x * fold))), u, v, o.part ?? PlantPart.Leaf, 1, o.order, o.clump);
      });
      if (before) for (let k = 0; k + 1 < row.length; k++) this.m.idx.push(before[k]!, before[k + 1]!, row[k + 1]!, before[k]!, row[k + 1]!, row[k]!);
      before = row;
    });
    this.cards.push({ from: start, area: wide(0.5) * 2 * length(sub(line[line.length - 1]!, line[0]!)) });
  }

  /** A round flower, candle or spike along a line, with a tile wrapped round it. It burns as a leaf does. */
  spike(line: V3[], radii: number[], sides: number, tile: SpeciesTile, clump: number, order: number, part: number = PlantPart.Leaf): void {
    let before: number[] | null = null;
    line.forEach((c, i) => {
      const along = unit(sub(line[Math.min(line.length - 1, i + 1)]!, line[Math.max(0, i - 1)]!));
      const s = unit(cross(along, Math.abs(along[0]) < 0.9 ? [1, 0, 0] : [0, 0, 1]));
      const t = cross(along, s);
      const slope = i + 1 < radii.length ? radii[i]! - radii[i + 1]! : radii[i - 1]! - radii[i]!;
      const step = Math.max(1e-6, length(sub(line[Math.max(1, i)]!, line[Math.max(1, i) - 1]!)));
      const ring: number[] = [];
      for (let k = 0; k <= sides; k++) {
        const a = (k / sides) * TURN;
        const n = add(mul(s, Math.cos(a)), mul(t, Math.sin(a)));
        const [u, v] = tileUv(tile, k / sides, i / (line.length - 1));
        ring.push(this.point(add(c, mul(n, radii[i]!)), unit(add(n, mul(along, slope / step))), u, v, part, 1, order, clump));
      }
      if (before) for (let k = 0; k < sides; k++) this.m.idx.push(before[k]!, ring[k]!, before[k + 1]!, before[k + 1]!, ring[k]!, ring[k + 1]!);
      before = ring;
    });
  }

  /**
   * Light inside the crown from how many leaves stand above and outside, then the unit box: foot at 0, one high, one wide.
   * `box`: size of the plant with its leaves (true proportions), so that a burnt plant keeps the size of its wood. Without it: from this mesh.
   */
  finish(box?: Box): { mesh: PlantMesh; box: Box } {
    const { pos, nor, mat } = this.m;
    const b = box ?? this.box();
    const N = 14;
    const grid = new Float32Array(N * N * N);
    const cell = (x: number, y: number, z: number): number => {
      const i = Math.floor((x / (2 * b.wide) + 0.5) * N);
      const j = Math.floor((y / b.high) * N);
      const k = Math.floor((z / (2 * b.wide) + 0.5) * N);
      return i < 0 || j < 0 || k < 0 || i >= N || j >= N || k >= N ? -1 : i + N * (j + N * k);
    };
    const size = (b.wide * 2 * b.wide * 2 * b.high) / (N * N * N);
    for (const c of this.cards) {
      const v = this.m.idx[c.from]! * 3;
      const w = this.m.idx[c.from + 2]! * 3;
      const at = cell((pos[v]! + pos[w]!) / 2, (pos[v + 1]! + pos[w + 1]!) / 2, (pos[v + 2]! + pos[w + 2]!) / 2);
      if (at >= 0) grid[at]! += c.area / size;
    }
    const step = Math.cbrt(size);
    for (let i = 0; i < pos.length / 3; i++) {
      const p: V3 = [pos[i * 3]!, pos[i * 3 + 1]!, pos[i * 3 + 2]!];
      const o = unit([p[0], 0, p[2]]);
      let open = 0;
      for (const [d, share] of [[[0, 1, 0], 0.5], [unit([o[0], 0.7, o[2]]), 0.5]] as [V3, number][]) {
        let sum = 0;
        for (let q = 0.8; q < 7; q++) {
          const at = cell(p[0] + d[0] * q * step, p[1] + d[1] * q * step, p[2] + d[2] * q * step);
          if (at < 0) break;
          sum += grid[at]!;
        }
        open += share * Math.exp(-sum * step * 0.16);
      }
      mat[i * 4 + 1] = clamp((0.3 + 0.7 * open) * (mat[i * 4] === PlantPart.Wood ? 0.95 : 1));
    }
    // A plant that is wide for its height is pressed into the box: the look stretches it back.
    const sx = 0.5 / b.wide;
    const sy = 1 / b.high;
    for (let i = 0; i < pos.length / 3; i++) {
      pos[i * 3] = clamp(pos[i * 3]! * sx, -0.5, 0.5);
      pos[i * 3 + 1] = clamp(pos[i * 3 + 1]! * sy, 0, 1);
      pos[i * 3 + 2] = clamp(pos[i * 3 + 2]! * sx, -0.5, 0.5);
      const n = unit([nor[i * 3]! / sx, nor[i * 3 + 1]! / sy, nor[i * 3 + 2]! / sx]);
      [nor[i * 3], nor[i * 3 + 1], nor[i * 3 + 2]] = n;
    }
    return { mesh: this.m, box: b };
  }

  private box(): Box {
    const { pos } = this.m;
    let high = 0;
    const far: number[] = [];
    for (let i = 0; i < pos.length; i += 3) {
      high = Math.max(high, pos[i + 1]!);
      far.push(Math.hypot(pos[i]!, pos[i + 2]!));
    }
    // The few points that reach farthest are pressed in: they would make the whole plant narrow.
    far.sort((x, y) => x - y);
    return { high, wide: far[Math.floor(far.length * 0.995)]! };
  }
}

export interface Box {
  high: number;
  /** Half width. */
  wide: number;
}

/** Place on the leaf sheet of a point inside a tile. A small border keeps the neighbours out. */
export function tileUv(tile: number, u: number, v: number): [number, number] {
  const b = 0.012;
  return [((tile % SHEET_SIDE) + b + u * (1 - 2 * b)) / SHEET_SIDE, (Math.floor(tile / SHEET_SIDE) + b + v * (1 - 2 * b)) / SHEET_SIDE];
}
