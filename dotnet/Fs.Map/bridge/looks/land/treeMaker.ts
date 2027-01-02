/**
 * The plants of the look G15, as meshes made by a program: a trunk that forks into limbs, branches and twigs, and clumps of leaves at
 * their ends. When the leaves have burnt, the wood that stays is a real bare tree. Pure: no drawing, no random numbers of the machine.
 *
 * Unit space, as in src/render/treeModels.ts: one high (y), one wide (x, z), foot at 0. Kinds are those of today's placement.
 */
import { LEAF_TILES, LeafTile } from '../../../../../src/render/treeTextures';
import { VegGroup } from '../../../../../src/render/vegetationPlacement';

export const PlantPart = { Wood: 0, Leaf: 1, Bark: 2 } as const;

export interface PlantMesh {
  pos: number[];
  nor: number[];
  uv: number[];
  /**
   * part; light inside the crown 0 to 1; leaves: when they burn, 0 first to 1 last, wood: how thin it is, 0 trunk to 1 twig;
   * number of the clump (leaves), so that one mesh can be varied from tree to tree.
   */
  mat: number[];
  idx: number[];
}

/** 0 close, 1 at some distance. From far away the look draws pictures of the close mesh (plantPictures.ts). */
export type PlantDetail = 0 | 1;

export type V3 = [number, number, number];
export const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
export const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
export const mul = (a: V3, s: number): V3 => [a[0] * s, a[1] * s, a[2] * s];
export const cross = (a: V3, b: V3): V3 => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
export const mix = (a: V3, b: V3, t: number): V3 => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const length = (a: V3): number => Math.hypot(a[0], a[1], a[2]);
export const unit = (a: V3): V3 => mul(a, 1 / (length(a) || 1));
export const clamp = (v: number, lo = 0, hi = 1): number => Math.min(hi, Math.max(lo, v));

export function numbers(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = Math.imul(a ^ (a >>> 15), a | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Shape of a tree with a forking trunk. Lengths in unit space. */
export interface Shape {
  seed: number;
  /** Trunk: radius at the foot, height of the first and the last fork. */
  thick: number;
  forkLow: number;
  forkHigh: number;
  limbs: number;
  /** The crown: middle height, half height, and the clumps of leaves in it. */
  crownY: number;
  crownR: number;
  clumps: number;
  clumpR: number;
  /** Half height of a clump by its half width. */
  flat: number;
  leaves: number;
  tile: LeafTile;
  /** Stems from the foot; 1 for a tree. */
  stems: number;
  /** Strips of bark that hang from the trunk. */
  strips: number;
  crooked: number;
}

const TREE: Shape = { seed: 1, thick: 0.045, forkLow: 0.36, forkHigh: 0.62, limbs: 5, crownY: 0.7, crownR: 0.29, clumps: 17, clumpR: 0.155, flat: 0.62, leaves: 9, tile: LeafTile.Eucalypt, stems: 1, strips: 0, crooked: 0.03 };

export const SHAPES: Partial<Record<VegGroup, Shape>> = {
  [VegGroup.Stringybark]: { ...TREE, seed: 11, thick: 0.055, clumps: 19 },
  [VegGroup.Ribbonbark]: { ...TREE, seed: 23, thick: 0.04, forkLow: 0.44, forkHigh: 0.66, crownY: 0.74, crownR: 0.25, clumps: 15, strips: 16 },
  [VegGroup.SmoothGum]: { ...TREE, seed: 37, thick: 0.038, forkLow: 0.3, forkHigh: 0.6, clumps: 15, clumpR: 0.165, crooked: 0.05 },
  [VegGroup.TallWetGum]: { ...TREE, seed: 41, thick: 0.04, forkLow: 0.62, forkHigh: 0.82, limbs: 5, crownY: 0.84, crownR: 0.15, clumps: 15, clumpR: 0.19, flat: 0.42, crooked: 0.012 },
  [VegGroup.Rainforest]: { ...TREE, seed: 53, thick: 0.055, forkLow: 0.26, forkHigh: 0.5, limbs: 6, crownY: 0.63, crownR: 0.34, clumps: 24, clumpR: 0.2, flat: 0.72, leaves: 8, tile: LeafTile.Dense },
  [VegGroup.SnowGum]: { ...TREE, seed: 67, thick: 0.034, forkLow: 0.34, forkHigh: 0.6, limbs: 6, crownY: 0.7, crownR: 0.26, clumps: 17, stems: 3, crooked: 0.07 },
  [VegGroup.Heath]: { ...TREE, seed: 71, thick: 0.02, forkLow: 0.05, forkHigh: 0.34, limbs: 8, crownY: 0.42, crownR: 0.5, clumps: 15, clumpR: 0.2, flat: 0.95, leaves: 5, tile: LeafTile.Heath, stems: 8, crooked: 0.05 },
  [VegGroup.Understorey]: { ...TREE, seed: 83, thick: 0.018, forkLow: 0.08, forkHigh: 0.42, limbs: 6, crownY: 0.48, crownR: 0.45, clumps: 13, clumpR: 0.2, flat: 0.8, leaves: 5, tile: LeafTile.Heath, stems: 6, crooked: 0.06 },
};

export function plantMesh(group: VegGroup, detail: PlantDetail): PlantMesh {
  if (group === VegGroup.Conifer) return pine(detail);
  if (group === VegGroup.Grass) return tuft(detail);
  return forking(SHAPES[group]!, detail);
}

export const empty = (): PlantMesh => ({ pos: [], nor: [], uv: [], mat: [], idx: [] });

export function point(m: PlantMesh, p: V3, n: V3, u: number, v: number, part: number, light: number, order: number, clump: number): number {
  m.pos.push(...p);
  m.nor.push(...n);
  m.uv.push(u, v);
  m.mat.push(part, light, order, clump);
  return m.pos.length / 3 - 1;
}

/** A round piece of wood along a line of points. */
export function wood(m: PlantMesh, line: V3[], radii: number[], sides: number, light: (p: V3) => number, thin: number): void {
  let side: V3 | null = null;
  const rings: number[][] = [];
  line.forEach((c, i) => {
    const along = unit(sub(line[Math.min(line.length - 1, i + 1)]!, line[Math.max(0, i - 1)]!));
    // Carry the direction of the ring on from the point before, so that the bark does not twist.
    let s: V3 = side ?? (Math.abs(along[0]) < 0.9 ? [1, 0, 0] : [0, 0, 1]);
    s = unit(sub(s, mul(along, s[0] * along[0] + s[1] * along[1] + s[2] * along[2])));
    side = s;
    const t = cross(along, s);
    const ring: number[] = [];
    for (let k = 0; k <= sides; k++) {
      const a = (k / sides) * Math.PI * 2;
      const n = add(mul(s, Math.cos(a)), mul(t, Math.sin(a)));
      const p = add(c, mul(n, radii[i]!));
      ring.push(point(m, p, n, k / sides, c[1], PlantPart.Wood, light(p), thin, 0));
    }
    rings.push(ring);
  });
  for (let i = 0; i + 1 < rings.length; i++) {
    const [a, b] = [rings[i]!, rings[i + 1]!];
    for (let k = 0; k < sides; k++) m.idx.push(a[k]!, b[k]!, a[k + 1]!, a[k + 1]!, b[k]!, b[k + 1]!);
  }
}

/** A flat piece with a picture of leaves on it. */
function leaf(m: PlantMesh, c: V3, right: V3, up: V3, half: [number, number], tile: LeafTile, normal: (p: V3) => V3, light: (p: V3) => number, order: number, clump: number, flip: boolean, part: number = PlantPart.Leaf): void {
  const ids = [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([x, y]) => {
    const p = add(add(c, mul(right, x! * half[0])), mul(up, y! * half[1]));
    const u = 0.004 + ((flip ? -x! : x!) * 0.5 + 0.5) * 0.992;
    return point(m, p, normal(p), (tile + u) / LEAF_TILES, y! * 0.5 + 0.5, part, light(p), order, clump);
  }); // prettier-ignore
  m.idx.push(ids[0]!, ids[1]!, ids[2]!, ids[0]!, ids[2]!, ids[3]!);
}

/** A line with bends between two points; it rises before it goes out, as limbs do. */
function bent(from: V3, to: V3, steps: number, crooked: number, rise: number, r: () => number): V3[] {
  const out: V3[] = [];
  for (let i = 0; i <= steps; i++) {
    const t = i / steps;
    const p = mix(from, to, t);
    const mid = Math.sin(t * Math.PI);
    out.push([p[0] + (r() - 0.5) * crooked * mid, p[1] + rise * mid, p[2] + (r() - 0.5) * crooked * mid]);
  }
  return out;
}

const taper = (from: number, to: number, n: number): number[] => Array.from({ length: n }, (_, i) => from + (to - from) * Math.pow(i / Math.max(1, n - 1), 0.8));

export function forking(s: Shape, detail: PlantDetail): PlantMesh {
  const m = empty();
  const r = numbers(s.seed);
  const close = detail === 0;
  const crown: V3 = [0, s.crownY, 0];
  /** Leaves outside and on top get more light than those inside and below. */
  const inCrown = (p: V3): number => {
    const d: V3 = [(p[0] - crown[0]) / 0.5, (p[1] - crown[1]) / s.crownR, (p[2] - crown[2]) / 0.5];
    const l = length(d);
    return clamp(0.34 + 0.34 * clamp(l) + 0.32 * (0.5 + 0.5 * (d[1] / Math.max(l, 0.2))));
  };
  const onWood = (p: V3): number => 1 - 0.5 * clamp((p[1] - s.crownY + s.crownR * 1.1) / (s.crownR * 0.9));

  // Where the clumps of leaves are: in the outer part of the crown, more of them above than below.
  const clumps: { at: V3; r: number }[] = [];
  const turn = r() * 6.28;
  for (let i = 0; i < s.clumps; i++) {
    const y = 0.98 - (i / (s.clumps - 1)) * 1.55;
    const ring = Math.sqrt(Math.max(0.05, 1 - y * y));
    const a = turn + i * 2.39996 + (r() - 0.5) * 0.7;
    const reach = 0.62 + 0.26 * r();
    const size = s.clumpR * (0.78 + 0.42 * r());
    const out = Math.max(0, Math.min(reach, (0.52 - size * 0.8) / 0.5 / Math.max(ring, 0.3) + 0.06));
    clumps.push({ at: [Math.cos(a) * ring * out * 0.5, s.crownY + (y * reach + 0.05 * (r() - 0.5)) * s.crownR, Math.sin(a) * ring * out * 0.5], r: size });
  }

  // Stems from the foot, limbs from the stems, one limb for the clumps on its side; then a branch to each clump and twigs in it.
  const stems: { line: V3[]; rad: number[] }[] = [];
  for (let k = 0; k < s.stems; k++) {
    const a = turn + (k / s.stems) * 6.28 + r() * 0.5;
    const lean = s.stems > 1 ? 0.1 + 0.1 * r() : 0.03 * r();
    const top: V3 = [Math.cos(a) * lean * 1.4, s.forkHigh + (s.stems > 1 ? 0.12 * (r() - 0.5) : 0), Math.sin(a) * lean * 1.4];
    const foot: V3 = s.stems > 1 ? [Math.cos(a) * 0.02, 0, Math.sin(a) * 0.02] : [0, 0, 0];
    const line = bent(foot, top, close ? (s.stems > 3 ? 3 : 7) : 2, s.crooked, 0, r);
    const rad = line.map((_, i) => {
      const t = i / (line.length - 1);
      return s.thick * (1 - 0.5 * t) * (1 + (s.stems > 3 ? 0 : 0.55) * Math.pow(1 - t, 9));
    });
    stems.push({ line, rad });
    wood(m, line, rad, close ? (s.stems > 3 ? 4 : 9) : s.stems > 3 ? 3 : 5, onWood, 0);
  }
  const groups: number[][] = Array.from({ length: s.limbs }, () => []);
  clumps.forEach((c, i) => {
    const a = (Math.atan2(c.at[2], c.at[0]) - turn + 12.566) % 6.28319;
    groups[length([c.at[0], 0, c.at[2]]) < 0.13 ? 0 : Math.floor((a / 6.28319) * s.limbs) % s.limbs]!.push(i);
  });
  groups.forEach((list, k) => {
    if (list.length === 0) return;
    const stem = stems[k % s.stems]!;
    const n = stem.line.length - 1;
    const from = clamp((s.forkLow + ((k * 0.618) % 1) * (s.forkHigh - s.forkLow)) / s.forkHigh) * n;
    const i0 = Math.min(n - 1, Math.floor(from));
    const start = mix(stem.line[i0]!, stem.line[i0 + 1]!, from - i0);
    const thick = (stem.rad[i0]! + (stem.rad[i0 + 1]! - stem.rad[i0]!) * (from - i0)) * 0.72;
    const middle = mul(list.reduce<V3>((sum, i) => add(sum, clumps[i]!.at), [0, 0, 0]), 1 / list.length);
    const end = add(mix(start, middle, 0.86), [0, -0.01, 0]);
    const limb = bent(start, end, close ? 5 : 2, s.crooked * 1.7, 0.03, r);
    const radii = taper(thick, thick * 0.42, limb.length);
    wood(m, limb, radii, close ? 6 : 3, onWood, 0.2);
    for (const i of list) {
      const c = clumps[i]!;
      const j = Math.min(limb.length - 2, 1 + Math.floor(r() * (limb.length - 2)));
      const branch = bent(limb[j]!, add(c.at, [0, -c.r * 0.3, 0]), close ? 3 : 1, s.crooked * 1.8, 0.02, r);
      wood(m, branch, taper(radii[j]! * 0.62, thick * 0.12, branch.length), close ? 4 : 3, onWood, 0.55);
      if (!close) continue;
      for (let q = 0; q < 5; q++) {
        const a = r() * 6.28;
        const tip: V3 = [c.at[0] + Math.cos(a) * c.r * (0.5 + 0.5 * r()), c.at[1] + (r() - 0.25) * c.r * s.flat * 1.2, c.at[2] + Math.sin(a) * c.r * (0.5 + 0.5 * r())];
        const b0 = mix(branch[2]!, branch[3]!, r());
        wood(m, bent(b0, tip, 2, s.crooked, 0.012, r), [thick * 0.12, thick * 0.08, thick * 0.03], 3, onWood, 1);
      }
    }
  });

  // The leaves. Those below burn first.
  clumps.forEach((c, i) => {
    const normal = (p: V3): V3 => {
      const a = unit(sub(p, c.at));
      const b = unit(sub(p, crown));
      return unit([a[0] * 0.6 + b[0] * 0.4, a[1] * 0.6 + b[1] * 0.4 + 0.3, a[2] * 0.6 + b[2] * 0.4]);
    };
    const light = (p: V3): number => inCrown(p) * (0.72 + 0.28 * clamp(0.5 + (p[1] - c.at[1]) / (c.r * s.flat * 1.6)));
    const low = clamp((c.at[1] - (s.crownY - s.crownR)) / (2 * s.crownR));
    const n = close ? s.leaves : 3;
    for (let q = 0; q < n; q++) {
      const y = close ? 0.85 - (q / Math.max(1, n - 1)) * 1.35 : [0.25, 0.1, -0.05][q]!;
      const ring = Math.sqrt(Math.max(0.04, 1 - y * y));
      const a = i + q * 2.39996 + r() * 0.8;
      const out: V3 = [Math.cos(a) * ring, y, Math.sin(a) * ring];
      const depth = close ? 0.55 + 0.3 * r() : 0.15;
      const at = add(c.at, [out[0] * c.r * depth, out[1] * c.r * s.flat * depth, out[2] * c.r * depth]);
      // A piece faces outwards and hangs a little: leaves of these trees hang.
      const face = close ? unit([out[0] + (r() - 0.5) * 0.6, out[1] * 0.75 + 0.2, out[2] + (r() - 0.5) * 0.6]) : unit([Math.cos(a), q === 0 ? 0.9 : 0.25, Math.sin(a)]);
      const right = unit(cross([0, 1, 0], face));
      const up = cross(face, right);
      const half = c.r * (close ? 0.66 + 0.24 * r() : 1.08);
      leaf(m, at, right, up, [half, half * (close ? 0.86 : s.flat * 1.15)], s.tile, normal, light, clamp(0.55 * low + 0.45 * r()), i + 1, r() < 0.5);
    }
  });

  for (let k = 0; k < (close ? s.strips : 0); k++) {
    const a = k * 2.39996;
    const long = 0.08 + 0.12 * r();
    const y = 0.12 + (s.forkHigh - 0.12) * r();
    const line = stems[0]!;
    const at = clamp(y / s.forkHigh) * (line.line.length - 1);
    const i0 = Math.min(line.line.length - 2, Math.floor(at));
    const c = mix(line.line[i0]!, line.line[i0 + 1]!, at - i0);
    const out: V3 = [Math.cos(a), 0, Math.sin(a)];
    const p = add(add(c, mul(out, line.rad[i0]! * 1.25)), [0, -long / 2, 0]);
    leaf(m, p, [-out[2], 0, out[0]], unit([out[0] * -0.12, 1, out[2] * -0.12]), [0.022 + 0.014 * r(), long / 2], LeafTile.Streamer, () => unit([out[0], 0.2, out[2]]), () => 0.85, r() * 0.3, 0, r() < 0.5, PlantPart.Bark);
  }
  return m;
}

function pine(detail: PlantDetail): PlantMesh {
  const m = empty();
  const r = numbers(97);
  const close = detail === 0;
  const light = (p: V3): number => clamp(0.35 + 0.75 * Math.hypot(p[0], p[2]) / Math.max(0.12, 0.5 * (1.05 - p[1])) + 0.12 * p[1]);
  const line: V3[] = close ? [[0, 0, 0], [0.004, 0.3, 0], [-0.004, 0.62, 0.003], [0, 0.99, 0]] : [[0, 0, 0], [0, 0.98, 0]];
  wood(m, line, close ? [0.04, 0.03, 0.017, 0.003] : [0.038, 0.004], close ? 8 : 4, (p) => 1 - 0.45 * clamp((p[1] - 0.1) * 5), 0);
  const rows = close ? 13 : 6;
  for (let k = 0; k < rows; k++) {
    const t = (k + 0.3) / rows;
    const y = 0.13 + 0.83 * t;
    const reach = 0.52 * Math.pow(1 - t, 0.75) + 0.035;
    const n = close ? (t > 0.75 ? 5 : 7) : 5;
    for (let q = 0; q < n; q++) {
      const a = ((q + 0.5 * (k % 2) + 0.35 * r()) / n) * 6.28319;
      const long = reach * (0.82 + 0.25 * r());
      const out: V3 = [Math.cos(a), 0, Math.sin(a)];
      const root: V3 = [0, y + 0.02, 0];
      const tip = add(mul(out, long), [0, y - 0.1 * long - 0.02 + 0.07 * t, 0]);
      if (close) wood(m, [root, add(mix(root, tip, 0.5), [0, 0.008, 0]), tip], [0.0085 * (1.2 - t), 0.006 * (1.2 - t), 0.0015], 3, () => 0.6, 0.7);
      const along = unit(sub(tip, root));
      const across: V3 = [-out[2], 0, out[0]];
      const normal = (p: V3): V3 => unit([p[0] * 1.6, 0.35, p[2] * 1.6]);
      const order = clamp(0.6 * t + 0.4 * r());
      const wide = long * (close ? 0.36 : 0.62) + 0.02;
      const hang = Math.min(wide, y / 0.83); // the lowest ones do not hang into the ground
      // Two pieces for a branch: one lies on it, one hangs from it.
      leaf(m, mix(root, tip, 0.56), across, along, [wide, long * 0.52], LeafTile.Dense, normal, light, order, k + 1, r() < 0.5);
      leaf(m, add(mix(root, tip, 0.56), [0, -hang * 0.28, 0]), along, unit([out[0] * 0.15, 1, out[2] * 0.15]), [long * 0.5, hang * 0.55], LeafTile.Needle, normal, light, order, k + 1, false);
    }
  }
  return m;
}

function tuft(detail: PlantDetail): PlantMesh {
  const m = empty();
  const n = detail === 0 ? 5 : 2;
  for (let k = 0; k < n; k++) {
    const a = (k / n) * Math.PI + 0.3;
    const off: V3 = [Math.sin(k * 2.4) * 0.16, 0, Math.cos(k * 2.4) * 0.16];
    leaf(m, add([0, 0.5, 0], off), [Math.cos(a), 0, Math.sin(a)], unit([off[0] * 0.8, 1, off[2] * 0.8]), [0.46, 0.5], LeafTile.Tuft, (p) => unit([p[0] * 0.7, 1, p[2] * 0.7]), (p) => clamp(0.45 + 0.6 * p[1]), (k % 3) / 3, k + 1, k % 2 === 1);
  }
  return m;
}
