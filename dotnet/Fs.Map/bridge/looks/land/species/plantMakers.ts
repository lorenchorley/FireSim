/**
 * The makers: each one builds a family of plants from a few numbers. Pure. All lengths are in heights of the plant.
 *  - woody: a tree with a trunk that forks, or (bush) many stems from the foot: gums, mallee, banksias, waratah, coachwood
 *  - spire: one trunk to the top with many small branches: cypress-pine, she-oak
 *  - fern: a crown of fronds on a thick trunk
 *  - grassTree: a ball of long needles on a black trunk, with a skirt and a spear
 */
import { PlantPart } from '../treeMaker';
import { SpeciesTile } from './leafSheet';
import { add, clamp, cross, GOLDEN, length, lerp, mix, mul, sub, TURN, unit, type Limb, type PlantBuilder, type V3 } from './plantBuilder';

/** Green; just burnt with the crown gone; just burnt with brown leaves; one year later. */
export type PlantState = 'green' | 'burnt' | 'brown' | 'later';
/** How a plant is one year after a fire that took its crown. */
export type Return = 'stem' | 'base' | 'crown' | 'dead';

/** What stands there one year later. Numbers of leaf pieces of the close mesh; sizes in metres. */
export interface Later {
  /** Shoots on the trunk and the limbs: how many, half their length. */
  stem?: [count: number, half: number];
  /** A ring round the foot: how many, half their height, how far it reaches. */
  foot?: [count: number, half: number, wide: number];
  /** Young plants from seed, scattered over the ground: how many, half their height, how far they reach. */
  seeds?: [count: number, half: number, wide: number];
}

export interface Flowers {
  tile: SpeciesTile;
  count: number;
  /** Length and half width. */
  long: number;
  wide: number;
  /** A round head with leaves of the flower round it. */
  head?: boolean;
  /** How far outside the end of its branch a candle stands, by the size of a clump. */
  out?: number;
}

export interface Cones {
  count: number;
  long: number;
  wide: number;
}

export interface Woody {
  maker: 'woody';
  bush?: boolean;
  /** Radius at the foot; how much wider at the ground. */
  trunk: number;
  flare: number;
  crooked: number;
  /** Heights where the first and the last limb leave the trunk. */
  clear: number;
  top: number;
  limbs: number;
  /** Angle over the horizon at which the lowest and the highest limb leave (rad). */
  rise: [number, number];
  /** Radius of a limb by the radius of the trunk there. */
  limbThick: number;
  subs: number;
  /** Middle, half height, half width of the crown, and its lowest part (-1 bottom to 1 top). */
  crown: { y: number; high: number; wide: number; low: number };
  /** Clumps of leaves on each branch, their half width, half height by half width. */
  clumps: number;
  clumpR: number;
  flat: number;
  tile: SpeciesTile;
  /** Area of all leaf pieces by the area of the crown seen from the side. */
  dense: number;
  /** Most leaf pieces of the close mesh. */
  most: number;
  /** Pieces are higher than wide by this. */
  tall?: number;
  /** Strips of shed bark that hang from the trunk and the forks: how many, their length and half width (m), how much they turn and curl. */
  ribbons?: { count: number; long: [number, number]; half: [number, number]; curl: number };
  /** Swollen collars where limbs broke off. */
  collars?: number;
  /** Old woody cones that stay on the branches: length and half width. */
  cones?: Cones;
  /** Thin twigs in each clump of the close mesh (1 when not given), and clumps on each limb itself (0). */
  twigs?: number;
  /** Sides of a limb of the close mesh. */
  sides?: number;
  /** The wind bends the crown to one side by this much at the top. */
  wind?: number;
  along?: number;
  /** Each leaf is a piece of its own along the stems (m): how many on a stem, longest leaf, width by length. */
  single?: { count: number; long: number; wide: number };
  flowers?: Flowers;
}

export interface Spire {
  maker: 'spire';
  trunk: number;
  crooked: number;
  clear: number;
  branches: number;
  /** Half width of the crown, how round it is (small: a cone; large: a column with a round top). */
  wide: number;
  round: number;
  rise: [number, number];
  tile: SpeciesTile;
  dense: number;
  most: number;
  tall: number;
  cones?: Cones;
}

export interface Fern {
  maker: 'fern';
  /** Height of the trunk, its radius, number and length of the fronds. */
  trunkHigh: number;
  trunk: number;
  fronds: number;
  long: number;
  wide: number;
}

export interface GrassTree {
  maker: 'grassTree';
  trunkHigh: number;
  trunk: number;
  leaves: number;
  long: number;
  skirt: number;
  /** Top of the spear is at 1; this part of it carries flowers. */
  spike: number;
}

export type Recipe = Woody | Spire | Fern | GrassTree;

export interface Job {
  b: PlantBuilder;
  close: boolean;
  state: PlantState;
  back: Return;
  later?: Later;
  /** Most triangles. */
  budget: number;
  metres: number;
  /** Numbers for the wood and for the leaves: wood is the same with and without leaves. */
  rw: () => number;
  rl: () => number;
  triangles: () => number;
}

const LEAFY: Record<PlantState, boolean> = { green: true, brown: true, burnt: false, later: false };

/** A bent line that leaves in one direction and ends at a point, rising at its end as branches do. */
function curve(from: V3, dir: V3, to: V3, steps: number, crooked: number, lift: number, r: () => number): V3[] {
  const L = length(sub(to, from));
  const a = add(from, mul(dir, L * 0.42));
  const b = sub(to, mul(unit(mix(unit(sub(to, from)), [0, 1, 0], lift)), L * 0.3));
  // A slow swing to the side and back, never the same twice: crooked, but without sharp elbows.
  const swing = [r(), r(), r(), r(), r(), r()].map((x) => x * TURN);
  const out: V3[] = [];
  for (let i = 0; i <= steps; i++) {
    const t = i / steps;
    const s = 1 - t;
    const p = add(add(mul(from, s * s * s), mul(a, 3 * s * s * t)), add(mul(b, 3 * s * t * t), mul(to, t * t * t)));
    const free = crooked * L * Math.sin(Math.PI * t) * 0.62;
    const side = (k: number): number => 0.75 * Math.sin(swing[k]! + 4.6 * t) + 0.3 * Math.sin(swing[k + 3]! + 7.5 * t);
    out.push([p[0] + side(0) * free, p[1] + side(1) * free * 0.8, p[2] + side(2) * free]);
  }
  return out;
}

const taper = (from: number, to: number, n: number): number[] => Array.from({ length: n }, (_, i) => lerp(from, to, Math.pow(i / Math.max(1, n - 1), 0.85)));
const pointOn = (line: V3[], t: number): V3 => {
  const x = clamp(t) * (line.length - 1);
  const i = Math.min(line.length - 2, Math.floor(x));
  return mix(line[i]!, line[i + 1]!, x - i);
};
const radiusOn = (l: Limb, t: number): number => {
  const x = clamp(t) * (l.radii.length - 1);
  const i = Math.min(l.radii.length - 2, Math.floor(x));
  return lerp(l.radii[i]!, l.radii[i + 1]!, x - i);
};

/** Where along a line that rises a height is reached (0 to 1). */
const atHeight = (line: V3[], y: number): number => {
  const i = Math.max(0, line.findIndex((_, k) => k + 1 < line.length && line[k + 1]![1] >= y));
  return (i + clamp((y - line[i]![1]) / (line[i + 1]![1] - line[i]![1]))) / (line.length - 1);
};

/** Leaves of these plants after a fire look like their usual ones; the others get young shoots. */
const SAME_LATER: ReadonlySet<SpeciesTile> = new Set([SpeciesTile.Serrata, SpeciesTile.Heath, SpeciesTile.Cypress, SpeciesTile.Sheoak]);
const HANGS: ReadonlySet<SpeciesTile> = new Set([SpeciesTile.Gum, SpeciesTile.GumNarrow, SpeciesTile.Sheoak]);

interface Clump {
  at: V3;
  r: number;
  /** Where its branch comes from. */
  dir: V3;
}

/** Leaf pieces in clumps, as many as the budget still has. */
function leaves(j: Job, clumps: Clump[], o: { tile: SpeciesTile; flat: number; most: number; area: number; tall: number }): void {
  const n = Math.max(0, Math.min(Math.floor((j.budget - j.triangles()) / 2), j.close ? o.most : 1e9));
  if (n === 0 || clumps.length === 0) return;
  const r = j.rl;
  const mean = Math.sqrt(o.area / n / o.tall) / 2;
  const [low, high] = clumps.reduce(([a, b], c) => [Math.min(a, c.at[1]), Math.max(b, c.at[1])], [9, -9]);
  for (let q = 0; q < n; q++) {
    // Fewer pieces than clumps (the simple mesh): every so many clumps get one, from the top of the crown to its lowest limb.
    const k = n < clumps.length ? Math.floor(((q + 0.5) * clumps.length) / n) : q % clumps.length;
    const c = clumps[k]!;
    const s = Math.floor(q / clumps.length);
    const per = Math.ceil(n / clumps.length);
    const y = 1 - (2 * (s + 0.5)) / per;
    const ring = Math.sqrt(Math.max(0, 1 - y * y));
    const a = k * 1.7 + s * GOLDEN + r() * 0.9;
    const out: V3 = [Math.cos(a) * ring, y, Math.sin(a) * ring];
    const depth = j.close ? 0.45 + 0.5 * r() : 0.35;
    const w = Math.min(mean * (0.78 + 0.44 * r()), j.close ? 1 : c.r * 1.5);
    const h = w * o.tall;
    let at = add(c.at, [out[0] * c.r * depth, out[1] * c.r * o.flat * depth, out[2] * c.r * depth]);
    let up: V3;
    let right: V3;
    if (HANGS.has(o.tile)) {
      // The top of the piece is on the twig, its lower end swings outwards.
      up = unit([-out[0] * (0.25 + 0.75 * Math.max(0, y)) + (r() - 0.5) * 0.5, 1 - 0.45 * Math.max(0, y), -out[2] * (0.25 + 0.75 * Math.max(0, y)) + (r() - 0.5) * 0.5]);
      const round = r() < 0.7 ? [out[0], 0, out[2]] : [out[2], 0, -out[0]];
      right = unit(cross(up, unit([round[0]! + 0.01, 0, round[2]! + (r() - 0.5) * 0.8])));
      at = add(at, mul(up, -h * 0.45));
      if (at[1] - h < 0.02) at = [at[0], h + 0.02, at[2]];
    } else {
      // The foot of the piece is a twig that goes on from the branch and to one side: no common middle.
      const flat = o.tile === SpeciesTile.Broad;
      const lift = flat ? 0.12 : 0.4;
      up = unit([c.dir[0] * 0.55 + out[0] * 0.7 + (r() - 0.5) * 0.7, c.dir[1] * (flat ? 0.2 : 0.5) + out[1] * 0.45 + lift, c.dir[2] * 0.55 + out[2] * 0.7 + (r() - 0.5) * 0.7]);
      const e = r() * TURN;
      // Flat sprays lie like roof tiles, open to the sky and a little outwards; the others stand any way round.
      const face: V3 = flat ? [out[0] * 0.75 + (r() - 0.5) * 0.7, 0.75, out[2] * 0.75 + (r() - 0.5) * 0.7] : [Math.cos(e), 0.35, Math.sin(e)];
      right = unit(cross(up, face));
      at = add(at, mul(up, h * 0.5));
      if (at[1] - h * Math.abs(up[1]) < 0.01) at = [at[0], h * Math.abs(up[1]) + 0.01, at[2]];
    }
    if (r() < 0.5) right = mul(right, -1);
    j.b.card({ at, right, up, half: [w, h], tile: o.tile, fold: (r() - 0.5) * 0.9, from: add(c.at, [0, -c.r * o.flat * 0.6, 0]), clump: k + 1, order: clamp((0.55 * (c.at[1] - low)) / Math.max(0.01, high - low) + 0.45 * r()) });
  }
}

/** Young leaves out of the bark, on the trunk and the limbs. */
function shoots(j: Job, limbs: readonly Limb[], count: number, half: number, tile: SpeciesTile): void {
  const r = j.rl;
  const weight = limbs.map((l) => length(sub(l.line[l.line.length - 1]!, l.line[0]!)) * (l.thin < 0.1 ? 1.5 : l.thin < 0.4 ? 1.3 : 0.55));
  const all = weight.reduce((a, b) => a + b, 0);
  for (let q = 0; q < count; q++) {
    let x = ((q + r()) / count) * all;
    let i = 0;
    while (i < limbs.length - 1 && x > weight[i]!) x -= weight[i++]!;
    const l = limbs[i]!;
    const t = clamp(x / weight[i]!);
    if (l.thin < 0.1 && t < 0.12) continue;
    const a = r() * TURN;
    const out: V3 = [Math.cos(a), 0.7 + 0.6 * r(), Math.sin(a)];
    const up = unit(out);
    const h = half * (0.7 + 0.6 * r());
    const root = add(pointOn(l.line, t), mul([out[0], 0, out[2]], radiusOn(l, t) * 0.8));
    j.b.card({ at: add(root, mul(up, h * 0.9)), right: unit(cross(up, [r() - 0.5, r(), r() - 0.5])), up, half: [h * 0.8, h], tile, fold: (r() - 0.5) * 0.8, from: add(root, [0, -h, 0]), clump: (q % 40) + 1, order: r() });
  }
}

/** Leafy shoots out of the feet of the stems: they stand up and are not equally high. */
function footShoots(j: Job, count: number, half: number, wide: number, tile: SpeciesTile): void {
  const r = j.rl;
  for (let q = 0; q < count; q++) {
    const a = q * GOLDEN + r() * 0.8;
    const d = wide * Math.pow((q + 0.2 + 0.7 * r()) / count, 0.7);
    const lean = 0.08 + (0.34 * d) / wide;
    const up = unit([Math.cos(a) * lean + (r() - 0.5) * 0.2, 1, Math.sin(a) * lean + (r() - 0.5) * 0.2]);
    // Whole groups are high or low, so that the ring has no even top.
    const group = 0.5 + 0.5 * Math.sin(a * 2 + 1.3) * Math.cos(a * 3 + 0.4);
    const h = half * (0.4 + 0.75 * group + 0.55 * r() * r()) * (1.15 - (0.45 * d) / wide);
    const e = r() * TURN;
    j.b.card({ at: add([Math.cos(a) * d, 0, Math.sin(a) * d], mul(up, h * 0.96)), right: unit(cross(up, [Math.cos(e), 0, Math.sin(e)])), up, half: [h * 0.62, h], tile, fold: (r() - 0.5) * 0.9, from: [0, -3 * h, 0], clump: (q % 40) + 1, order: r() });
  }
}

/** How well a place on the ground suits seedlings, 0 to 1: patches of several sizes, thin towards the outside. */
function goodGround(x: number, z: number, wide: number, turn: number): number {
  const [u, v] = [(x / wide) * 4, (z / wide) * 4];
  const patch = 0.5 + 0.3 * Math.sin(u * 1.5 + turn + 1.2 * Math.sin(v * 1.1 + turn)) + 0.3 * Math.sin(v * 1.9 - turn * 2 + 1.1 * Math.sin(u * 0.9)) + 0.14 * Math.sin(u * 4.3 + v * 3.1 + turn);
  return clamp(patch) * clamp((1 - Math.hypot(x, z) / wide) * 3.2);
}

/** Young plants from seed over the whole ground: in patches, some alone, not equally high. `slim`: half width by half height. */
function seedlings(j: Job, count: number, half: number, wide: number, tile: SpeciesTile): void {
  const r = j.rl;
  const turn = r() * TURN;
  const slim = tile === SpeciesTile.Cypress ? 0.5 : tile === SpeciesTile.Sheoak ? 0.62 : 0.9;
  // The twigs of a she-oak hang from the top of their picture; its young plants stand: the picture is turned over.
  const over = tile === SpeciesTile.Sheoak ? -1 : 1;
  for (let q = 0, tries = 0; q < count && tries < count * 30; tries++) {
    const a = r() * TURN;
    const d = wide * Math.sqrt(r());
    const [x, z] = [Math.cos(a) * d, Math.sin(a) * d];
    const good = goodGround(x, z, wide, turn);
    if (r() > 0.14 + Math.pow(good, 1.4)) continue;
    q++;
    const h = half * (0.35 + 0.75 * good + 0.75 * r() * r() * r());
    const up = unit([(r() - 0.5) * 0.35, 1, (r() - 0.5) * 0.35]);
    const e = r() * TURN;
    j.b.card({ at: add([x, 0, z], mul(up, h * 0.94)), right: unit(cross(up, [Math.cos(e), 0, Math.sin(e)])), up: mul(up, over), half: [h * slim, h], tile, fold: (r() - 0.5) * 0.9, from: [x, -2 * h, z], clump: (q % 40) + 1, order: r() });
  }
}

const RETURN: Record<Return, (metres: number) => Later> = {
  stem: (m) => ({ stem: [900, Math.min(0.5, 0.13 + 0.016 * m)] }),
  base: () => ({ foot: [110, 0.28, 0.6] }),
  crown: () => ({}),
  dead: () => ({ seeds: [420, 0.13, 1.4] }),
};

function comeBack(j: Job, usual: SpeciesTile): void {
  const m = 1 / j.metres;
  const tile = SAME_LATER.has(usual) ? usual : SpeciesTile.Young;
  const { stem, foot, seeds } = j.later ?? RETURN[j.back](j.metres);
  const wanted = (stem?.[0] ?? 0) + (foot?.[0] ?? 0) + (seeds?.[0] ?? 0);
  const left = Math.floor((j.budget - j.triangles()) / 2);
  // Few pieces far away: each one stands for several.
  const share = Math.min(1, left / Math.max(1, wanted));
  const big = j.close ? 1 : Math.min(3, Math.sqrt(1 / share));
  const n = (c: number): number => Math.floor(c * share);
  if (stem) shoots(j, j.b.limbs.slice(), n(stem[0]), stem[1] * m * big, tile);
  if (foot) footShoots(j, n(foot[0]), foot[1] * m * Math.min(big, 1.6), foot[2] * m, tile);
  if (seeds) seedlings(j, n(seeds[0]), seeds[1] * m * Math.min(big, 1.8), seeds[2] * m, tile);
}

/** Leaves that are each a piece of their own, all round a stem and along it. */
function singleLeaves(j: Job, lines: readonly V3[][], count: number, long: number, wide: number, from: number): void {
  const r = j.rl;
  lines.forEach((line, i) => {
    for (let k = 0; k < count; k++) {
      const s = lerp(from, 0.985, (k + 0.6 * r()) / count);
      const at = pointOn(line, s);
      const along = unit(sub(pointOn(line, Math.min(1, s + 0.05)), pointOn(line, Math.min(1, s + 0.05) - 0.1)));
      const a = k * GOLDEN + i;
      const out: V3 = [Math.cos(a), 0, Math.sin(a)];
      const up = unit(add(mul(along, 0.5 + 0.5 * s + 0.3 * r()), mul(out, 0.95)));
      const h = (long / 2) * (0.5 + 0.5 * Math.sin(Math.PI * Math.min(1, s * 0.9 + 0.12))) * (0.75 + 0.3 * r());
      const right = unit(cross(up, add(along, [(r() - 0.5) * 0.7, 0, (r() - 0.5) * 0.7])));
      j.b.card({ at: add(at, mul(up, h)), right, up, half: [h * wide, h], tile: SpeciesTile.Waratah, fold: 0.5 * r(), flat: 0.7, from: add(at, [0, -h, 0]), clump: i * 7 + (k % 7) + 1, order: clamp(0.5 * s + 0.4 * r()) });
    }
  });
}

export function woody(j: Job, s: Woody): void {
  const { b, close, rw: r } = j;
  const turn = r() * TURN;
  const C: V3 = [0, s.crown.y, 0];
  const lean = (r() - 0.5) * s.crooked * 1.5;
  const lean2 = (r() - 0.5) * s.crooked * 1.5;
  let trunk: Limb | null = null;
  if (!s.bush) {
    // Rings close together at the foot, where the roots begin.
    const low = close && j.metres > 9 ? [0, 0.3 / j.metres, 1 / j.metres] : [0];
    const more = close ? 8 : 2;
    const ys = low.concat(Array.from({ length: more }, (_, i) => lerp(low[low.length - 1]!, s.top, (i + 1) / more)));
    const swing = [r(), r(), r(), r()].map((x) => x * TURN);
    const line = ys.map((y): V3 => {
      const t = y / s.top;
      const free = s.crooked * 0.3 * Math.min(1, t * 2);
      return [lean * t + free * (Math.sin(swing[0]! + 4.4 * t) - Math.sin(swing[0]!)) * 0.7, y, lean2 * t + free * (Math.sin(swing[1]! + 4.9 * t) - Math.sin(swing[1]!)) * 0.7];
    });
    const roots = close && j.metres > 9 ? (y: number, a: number): number => 1 + 0.26 * Math.exp((-y * j.metres) / 0.4) * (0.6 + Math.cos(4 * a + swing[2]!)) : undefined;
    trunk = b.wood(line, line.map((p) => s.trunk * (1 - 0.52 * (p[1] / s.top)) * (1 + s.flare * 1.25 * Math.exp((-p[1] * j.metres) / 0.5))), close ? 12 : 4, 0, roots ? { foot: roots } : {}); // prettier-ignore
  }
  const clumps: Clump[] = [];
  const tips: { at: V3; dir: V3 }[] = [];
  const aim = (y: number, a: number, d: number): V3 => {
    const ring = Math.sqrt(Math.max(0.03, 1 - y * y));
    const up = C[1] + y * s.crown.high * d;
    return [Math.cos(a) * ring * s.crown.wide * d + (s.wind ?? 0) * up * up, up, Math.sin(a) * ring * s.crown.wide * d];
  };
  for (let k = 0; k < s.limbs; k++) {
    const q = (k + 0.35) / s.limbs;
    const y = lerp(0.95, s.crown.low, q);
    const a = turn + k * GOLDEN + (r() - 0.5) * 0.5;
    const end = aim(y, a, 0.72 + 0.14 * r());
    let from: V3;
    let thick: number;
    const el = lerp(s.rise[1], s.rise[0], q);
    if (trunk) {
      const t = k === 0 ? 1 : atHeight(trunk.line, lerp(s.top * 0.97, s.clear, Math.pow(q, 0.9)));
      from = pointOn(trunk.line, t);
      thick = k === 0 ? radiusOn(trunk, 1) : Math.min(radiusOn(trunk, t) * s.limbThick, s.trunk * 0.62);
    } else {
      from = [Math.cos(a) * s.trunk * s.flare * r(), 0, Math.sin(a) * s.trunk * s.flare * r()];
      thick = s.trunk * (0.75 + 0.5 * r());
    }
    let dir: V3 = [Math.cos(a) * Math.cos(el), Math.sin(el), Math.sin(a) * Math.cos(el)];
    // The first limb goes on where the trunk ends.
    if (trunk && k === 0) dir = unit(sub(trunk.line[trunk.line.length - 1]!, trunk.line[trunk.line.length - 2]!));
    else if (trunk) dir = unit(add(dir, [0, 0.45, 0]));
    const line = curve(from, dir, end, close ? (s.crooked > 0.24 && s.bush ? 10 : 8) : 2, s.crooked, 0.35, r);
    const radii = taper(thick, thick * 0.36, line.length);
    // A collar where the limb leaves the trunk.
    if (trunk && k > 0 && close) [radii[0], radii[1]] = [Math.min(thick * 1.3, s.trunk * 0.7), thick * 1.1];
    const limb = b.wood(line, radii, close ? (s.sides ?? (s.bush ? 5 : 6)) : 3, s.bush ? 0.2 : 0.25, trunk ? { root: 0.05 } : {});
    if (s.subs === 0) tips.push({ at: end, dir: unit(sub(end, line[line.length - 2]!)) });
    for (let n = 0; n < (s.along ?? 0); n++) {
      const t = lerp(0.3, 0.95, n / Math.max(1, (s.along ?? 1) - 1));
      clumps.push({ at: pointOn(line, t), r: s.clumpR * 0.8, dir: unit(add(unit(sub(pointOn(line, t + 0.05), pointOn(line, t - 0.05))), [0, 0.2, 0])) });
    }
    for (let n = 0; n < s.subs; n++) {
      const first = n === 0;
      const t = first ? 1 : lerp(0.42, 0.85, (n - 1 + 0.6 * r()) / Math.max(1, s.subs - 1));
      const wideStep = 1.75 / Math.sqrt(s.limbs);
      const side = n % 2 ? 1 : -1;
      let target = first ? aim(clamp(y + 0.1, -1, 0.99), a, 0.99) : aim(clamp(y + (r() - 0.5) * 0.75, -0.95, 0.98), a + side * wideStep * (0.55 + 0.5 * r()), 0.78 + 0.22 * r());
      const root = pointOn(line, t);
      // A branch goes on with its limb and to the side; it does not turn back and cross the others.
      const along = unit(sub(pointOn(line, Math.min(1, t + 0.08)), pointOn(line, Math.min(1, t + 0.08) - 0.16)));
      const way = sub(target, root);
      const far = length(way);
      const same = (way[0] * along[0] + way[1] * along[1] + way[2] * along[2]) / (far || 1);
      if (same < 0.5) target = add(root, mul(unit(add(mul(way, 1 / (far || 1)), mul(along, 0.75 - same * 0.7))), far * 0.85));
      const go = unit(add(unit(sub(target, root)), mul(along, 0.9)));
      const path = curve(root, go, target, close ? 4 : 1, s.crooked * 1.2, 0.4, r);
      const thin = Math.max(radiusOn(limb, t) * (first ? 0.95 : 0.66), 0.0012);
      const br = b.wood(path, taper(thin, Math.max(thin * 0.3, 0.0008), path.length), 3, 0.55);
      const tip = path[path.length - 1]!;
      const out = unit(sub(tip, path[path.length - 2]!));
      tips.push({ at: tip, dir: out });
      for (let c = 0; c < s.clumps; c++) {
        const at = c === 0 ? tip : pointOn(path, 1 - c / s.clumps);
        const size = s.clumpR * (0.75 + 0.5 * r());
        const off: V3 = c === 0 ? [0, 0, 0] : [(r() - 0.5) * size * 1.15, (r() - 0.35) * size * s.flat, (r() - 0.5) * size * 1.15];
        const mid = add(at, off);
        clumps.push({ at: mid, r: size, dir: out });
        if (!close || c > 0) continue;
        for (let w = 0; w < (s.twigs ?? 1); w++) {
          const e = r() * TURN;
          const twig = add(mid, mul(unit(add(out, [Math.cos(e) * 0.6, 0.25, Math.sin(e) * 0.6])), size * 0.7));
          b.wood([at, twig], [Math.max(radiusOn(br, c === 0 ? 1 : 0.6), 0.0009), 0.0005], 3, 1);
        }
      }
    }
  }
  // A thick ring round the wood and a short blunt end: a limb broke off here long ago.
  const arms = b.limbs.filter((l) => l.thin === 0.25);
  for (let k = 0; close && trunk && k < (s.collars ?? 0); k++) {
    const l = k < 2 ? trunk : arms[k - 1]!;
    const t = k < 2 ? 0.45 + 0.27 * k : 0.38 + 0.07 * (k % 3);
    const a = turn + 1.1 + k * 2.1;
    const out = unit([Math.cos(a), 0.35, Math.sin(a)]);
    const R = radiusOn(l, t);
    const at = pointOn(l.line, t);
    b.wood([add(at, mul(out, R * 0.45)), add(at, mul(out, R * 1.12)), add(at, mul(out, R * 1.5)), add(at, mul(out, R * 1.42))], [R * 0.86, R * 0.74, R * 0.5, 0.0003], 6, l.thin, { root: 0.05 });
  }
  if (s.ribbons && close && LEAFY[j.state]) ribbons(j, trunk ? [trunk, ...b.limbs.filter((l) => l.thin === 0.25)] : b.limbs, s.ribbons);
  if (s.flowers && LEAFY[j.state]) flowers(j, s.flowers, tips, clumps);
  if (s.cones && close && LEAFY[j.state]) cones(j, s.cones, b.limbs.filter((l) => l.thin === 0.55).map((l) => pointOn(l.line, 0.62)));
  if (s.single) {
    const { count, long, wide } = s.single;
    const m = 1 / j.metres;
    const stems = b.limbs.map((l) => l.line);
    if (LEAFY[j.state]) {
      const n = Math.min(count, Math.floor((j.budget - j.triangles()) / 2 / stems.length));
      singleLeaves(j, stems, n, long * m * Math.min(2, Math.sqrt(count / n)), wide, 0.1);
    } else if (j.state === 'later') {
      // Fresh stems from the foot, full of leaves; the burnt ones still stand.
      const young = Array.from({ length: close ? 17 : 6 }, (_, k): V3[] => {
        const a = k * GOLDEN;
        const d = 0.055 + 0.17 * Math.sqrt((k + 0.5) / (close ? 17 : 6));
        const high = (0.45 + 0.45 * j.rl()) * m;
        const foot: V3 = [Math.cos(a) * d * 0.35, 0, Math.sin(a) * d * 0.35];
        return [foot, add(foot, [Math.cos(a) * d * 0.35, high * 0.55, Math.sin(a) * d * 0.35]), add(foot, [Math.cos(a) * d * 0.55, high, Math.sin(a) * d * 0.55])];
      });
      const n = Math.min(26, Math.floor((j.budget - j.triangles()) / 2 / young.length));
      singleLeaves(j, young, n, long * m * (close ? 0.8 : 1.5), wide, 0.12);
    }
    return;
  }
  if (LEAFY[j.state]) leaves(j, clumps, { tile: s.tile, flat: s.flat, most: s.most, area: s.dense * Math.PI * s.crown.wide * s.crown.high, tall: s.tall ?? 1 });
  if (j.state === 'later') comeBack(j, s.tile);
}

/** Strips of bark that hang from the trunk and from the forks. Long ones turn round themselves and curl at their end. */
function ribbons(j: Job, limbs: Limb[], s: NonNullable<Woody['ribbons']>): void {
  const r = j.rl;
  const m = 1 / j.metres;
  for (let k = 0; k < s.count; k++) {
    // Most of them hang from the forks and the limbs, the others from the upper trunk.
    const l = limbs[k % 5 < 2 ? 0 : 1 + (k % Math.max(1, limbs.length - 1))] ?? limbs[0]!;
    const t = l.thin === 0 ? 0.42 + 0.56 * Math.sqrt(r()) : 0.06 + 0.5 * r();
    const a = k * GOLDEN;
    const out: V3 = [Math.cos(a), 0, Math.sin(a)];
    const side: V3 = [-out[2], 0, out[0]];
    const top = add(pointOn(l.line, t), mul(out, radiusOn(l, t) * 0.95));
    const long = Math.min(top[1] * 0.9, lerp(s.long[0], s.long[1], r() * r()) * m, 0.32);
    const half = lerp(s.half[0], s.half[1], r()) * m;
    const steps = s.curl > 0.5 ? 6 : 3;
    const turn = s.curl * (1.2 + 2.2 * r()) * (r() < 0.5 ? -1 : 1);
    const swing = long * (0.04 + 0.1 * s.curl * r());
    const wave = r() * TURN;
    const line = Array.from({ length: steps + 1 }, (_, i): V3 => {
      const q = i / steps;
      const w = swing * Math.sqrt(q) * (0.6 + Math.sin(wave + 5 * q));
      // The end curls up and away.
      const curl = s.curl * half * 1.6 * Math.max(0, q - 0.75) * 4;
      return add(top, [out[0] * (w + curl) + side[0] * w * 0.7, -long * q + curl * 0.5, out[2] * (w + curl) + side[2] * w * 0.7]);
    });
    const across = (q: number): V3 => add(mul(side, Math.cos(turn * q)), mul(out, Math.sin(turn * q)));
    j.b.strip(line, (q) => half * (1 - 0.35 * q), SpeciesTile.Strip, { clump: 0, order: r() * 0.3, part: PlantPart.Bark, across });
  }
}

/** Old woody cones on the branches, below the leaves. */
function cones(j: Job, c: Cones, at: readonly V3[]): void {
  const r = j.rl;
  for (let k = 0; k < c.count && at.length > 0; k++) {
    const p = at[Math.floor((k * at.length) / c.count)]!;
    const up = unit([(r() - 0.5) * 0.7, 1, (r() - 0.5) * 0.7]);
    const big = c.long * (0.8 + 0.4 * r());
    j.b.spike([p, add(p, mul(up, big * 0.25)), add(p, mul(up, big * 0.8)), add(p, mul(up, big))], [c.wide * 0.5, c.wide, c.wide * 0.9, c.wide * 0.25], 4, SpeciesTile.Flower, 0, 0.7, PlantPart.Bark);
  }
}

function flowers(j: Job, f: Flowers, tips: { at: V3; dir: V3 }[], clumps: Clump[]): void {
  const r = j.rl;
  // Candles stand upright on the outside of the leaves round the end of a branch.
  const reach = (clumps[0]?.r ?? 0) * (f.out ?? 0.9);
  const places = f.head ? tips.map((t) => t.at) : tips.filter((t) => t.at[1] > 0.32).map((t) => add(t.at, mul(unit([t.at[0], 0.22, t.at[2]]), reach))).concat(clumps.map((c) => add(c.at, [(r() - 0.5) * c.r, c.r * 0.6, (r() - 0.5) * c.r])));
  // Those on the outside of the crown can be seen.
  places.sort((a, b) => Math.hypot(b[0], b[2]) + 0.9 * b[1] - Math.hypot(a[0], a[2]) - 0.9 * a[1]);
  // Far away the flowers take at most a third of what is left: the leaves need the rest.
  const count = j.close ? f.count : Math.min(Math.ceil(f.count * 0.4), Math.floor((j.budget - j.triangles()) / 3 / 24));
  const step = Math.max(1, Math.floor((places.length * (f.head ? 1 : 0.75)) / count));
  for (let k = 0; k < count; k++) {
    const at = places[(k * step) % places.length]!;
    const up = f.head ? unit(add(tips.find((x) => x.at === at)!.dir, [0, 0.6, 0])) : unit([(r() - 0.5) * 0.3 + at[0] * 0.25, 1, (r() - 0.5) * 0.3 + at[2] * 0.25]);
    const foot = add(at, mul(up, f.long * (f.head ? -0.1 : 0.05)));
    const big = f.long * (0.85 + 0.3 * r());
    const at2 = (t: number): V3 => add(foot, mul(up, big * t));
    if (f.head) {
      j.b.spike([at2(0), at2(0.35), at2(0.75), at2(1)], [f.wide * 0.8, f.wide, f.wide * 0.72, f.wide * 0.12], j.close ? 7 : 4, f.tile, 0, 0.6);
      if (!j.close) continue;
      for (let q = 0; q < 7; q++) {
        const a = (q / 7) * TURN + r();
        const o: V3 = [Math.cos(a), 0, Math.sin(a)];
        j.b.strip([add(at2(0.05), mul(o, f.wide * 0.5)), add(at2(0.05), mul(o, f.wide * 1.5)), add(at2(-0.25), mul(o, f.wide * 2.1))], (t) => f.wide * 0.42 * (1.05 - t), f.tile, { clump: 0, order: 0.6 });
      }
    } else j.b.spike([at2(0), at2(0.08), at2(0.9), at2(1)], [f.wide * 0.5, f.wide, f.wide * 0.92, f.wide * 0.3], !j.close ? 3 : f.count > 20 ? 4 : 5, f.tile, 0, 0.6);
  }
}

export function spire(j: Job, s: Spire): void {
  const { b, close, rw: r } = j;
  const line: V3[] = [];
  const steps = close ? 7 : 1;
  for (let i = 0; i <= steps; i++) line.push([i === 0 ? 0 : (r() - 0.5) * s.crooked, (0.96 * i) / steps, i === 0 ? 0 : (r() - 0.5) * s.crooked]);
  const trunk = b.wood(line, line.map((p) => s.trunk * (1.02 - p[1]) * (1 + 0.5 * Math.exp((-p[1] * j.metres) / 0.3))), close ? 8 : 3, 0); // prettier-ignore
  const clumps: Clump[] = [];
  const n = close ? s.branches : Math.min(7, s.branches);
  const turn = r() * TURN;
  let area = 0;
  const wideAt = (t: number): number => s.wide * Math.pow(clamp(1 - Math.pow(t, s.round)), 0.8) * (0.55 + 0.45 * clamp(t * 6)) + 0.012;
  for (let i = 0; i < 20; i++) area += (2 * wideAt((i + 0.5) / 20) * (1 - s.clear)) / 20;
  for (let k = 0; k < n; k++) {
    const t = Math.pow((k + 0.4 * r()) / n, 1.1);
    const reach = wideAt(t) * (0.78 + 0.26 * r());
    const el = lerp(s.rise[0], s.rise[1], t);
    const a = turn + k * GOLDEN;
    // The branch starts lower than its leaves, because it rises.
    const y1 = lerp(s.clear, 0.98, t);
    const y0 = Math.max(s.clear * 0.8, y1 - reach * Math.tan(el) * 0.8);
    const root = pointOn(trunk.line, y0 / 0.96);
    const tip: V3 = [root[0] + Math.cos(a) * reach, y1, root[2] + Math.sin(a) * reach];
    const dir: V3 = [Math.cos(a) * Math.cos(el), Math.sin(el), Math.sin(a) * Math.cos(el)];
    const path = curve(root, dir, tip, close ? 3 : 1, 0.06, 0.4, r);
    const thick = Math.min(radiusOn(trunk, y0 / 0.96) * 0.6, s.trunk * 0.32);
    b.wood(path, taper(thick, 0.0008, path.length), 3, 0.5);
    const out = unit(sub(tip, root));
    if (!close) continue;
    for (const q of [1, 0.72, 0.42]) clumps.push({ at: pointOn(path, q), r: Math.max(0.02, reach * 0.36), dir: out });
    for (const q of [0.55, 0.8]) {
      const e = a + (r() - 0.5) * 2.2;
      const p = pointOn(path, q);
      b.wood([p, add(p, [Math.cos(e) * reach * 0.35, reach * (0.15 + 0.3 * r()), Math.sin(e) * reach * 0.35])], [thick * 0.35, 0.0006], 3, 1);
    }
  }
  // The simple mesh has few branches: its leaves stand round the trunk from the lowest branch to the top.
  for (let k = 0; !close && k < 22; k++) {
    const t = Math.pow((k + 0.5) / 22, 1.15);
    const reach = wideAt(t);
    const out: V3 = [Math.cos(turn + k * GOLDEN), 0.5, Math.sin(turn + k * GOLDEN)];
    const y = lerp(s.clear, 0.97, t);
    clumps.push({ at: add(pointOn(trunk.line, y / 0.96), [out[0] * reach * 0.55, 0, out[2] * reach * 0.55]), r: Math.max(0.03, reach * 0.6), dir: unit(out) });
  }
  if (s.cones && close && LEAFY[j.state]) cones(j, s.cones, b.limbs.filter((l) => l.thin === 0.5).map((l) => pointOn(l.line, 0.7)));
  if (LEAFY[j.state]) leaves(j, clumps, { tile: s.tile, flat: 1.1, most: s.most, area: s.dense * area, tall: s.tall });
  if (j.state === 'later') comeBack(j, s.tile);
}

export function fern(j: Job, s: Fern): void {
  const { b, close, rw: r, rl } = j;
  const top: V3 = [(r() - 0.5) * 0.06, s.trunkHigh, (r() - 0.5) * 0.06];
  const steps = close ? 8 : 2;
  const line: V3[] = Array.from({ length: steps + 1 }, (_, i) => {
    const t = i / steps;
    return [top[0] * t * t, s.trunkHigh * t, top[2] * t * t];
  });
  // Thick at the foot and again under the crown, from the old stalks.
  b.wood(line, line.map((_, i) => s.trunk * (1 + 0.45 * Math.pow(1 - i / steps, 4) + 0.18 * Math.pow(i / steps, 5))), close ? 11 : 5, 0); // prettier-ignore
  // Stubs of old stalks stay on the trunk, most of them on its upper part, also after a fire.
  const stubs = close ? 72 : 0;
  for (let k = 0; k < stubs; k++) {
    const a = k * GOLDEN;
    const y = s.trunkHigh * lerp(0.22, 1, Math.pow(k / stubs, 0.7));
    const c = pointOn(line, y / s.trunkHigh);
    const o: V3 = [Math.cos(a), 0, Math.sin(a)];
    b.wood([add(c, mul(o, s.trunk * 0.8)), add(c, add(mul(o, s.trunk * (1.14 + 0.22 * r())), [0, s.trunk * (0.3 + 0.3 * r()), 0]))], [s.trunk * 0.24, s.trunk * 0.13], 3, 0.3);
  }
  if (j.state === 'burnt') return;
  // This species drops its old fronds: no brown ones hang there.
  const young = j.state === 'later';
  const green = Math.round((close ? s.fronds : Math.min(18, s.fronds)) * (young ? 0.62 : 1));
  const frond = (a: number, el: number, long: number, wide: number, order: number, clump: number, bend: number): void => {
    const o: V3 = [Math.cos(a), 0, Math.sin(a)];
    const n = close ? 8 : 2;
    const path: V3[] = [];
    let p = add(top, mul(o, s.trunk * 0.5));
    for (let i = 0; i <= n; i++) {
      path.push(p);
      // It rises, bends over in one slow arch, and its outer part hangs: most of all on the old fronds outside.
      const e = el - bend * Math.pow((i + 0.5) / n, 1.35);
      p = add(p, mul(add(mul(o, Math.cos(e)), [0, Math.sin(e), 0]), long / n));
      if (p[1] < 0.02) p = [p[0], 0.02, p[2]];
    }
    // The frond is turned a little round its stalk, one side higher than the other.
    const across = unit([-o[2], (rl() - 0.5) * 0.5, o[0]]);
    const how = { clump, order, fold: 0.5, across, mirror: true };
    b.strip(path.slice(0, n / 2 + 1), () => wide, SpeciesTile.Frond, how);
    b.strip(path.slice(n / 2), () => wide, SpeciesTile.FrondTip, how);
  };
  for (let k = 0; k < green; k++) {
    const q = k / Math.max(1, green - 1);
    frond(k * GOLDEN + rl() * 0.4, lerp(1.25, 0.3, Math.pow(q, 0.75)) + (rl() - 0.5) * 0.2, s.long * lerp(0.7, 1, Math.min(1, q * 1.6)) * (0.88 + 0.2 * rl()) * (young ? 0.72 : 1), s.wide * (young ? 0.8 : 1) * lerp(0.8, 1, q), 0.3 + 0.7 * (1 - q), k + 1, lerp(1.35, young ? 1.2 : 1.6, q));
  }
}

export function grassTree(j: Job, s: GrassTree): void {
  const { b, close, rw: r, rl } = j;
  const top: V3 = [(r() - 0.5) * 0.05, s.trunkHigh, (r() - 0.5) * 0.05];
  const steps = close ? 7 : 2;
  const line: V3[] = Array.from({ length: steps + 1 }, (_, i) => {
    const t = i / steps;
    return [top[0] * t * t, s.trunkHigh * t, top[2] * t * t];
  });
  b.wood(line, line.map((_, i) => s.trunk * (1 + 0.12 * Math.sin(i * 2.3) - 0.1 * (i / steps))), close ? 11 : 5, 0); // prettier-ignore
  // After a fire the grass tree flowers: the spear is there one year later too.
  const spear = j.state !== 'burnt';
  if (spear) {
    const tip: V3 = [top[0] + (r() - 0.5) * 0.05, 1, top[2] + (r() - 0.5) * 0.05];
    const at = (t: number): V3 => add(mix(top, tip, t), [0, 0, 0]);
    const start = 1 - s.spike;
    b.wood([at(0), at(start)], [0.0075, 0.0065], close ? 5 : 3, 1);
    b.spike([at(start - 0.01), at(start + 0.03), at(0.96), at(1)], [0.008, 0.017, 0.014, 0.004], close ? 7 : 4, SpeciesTile.Candle, 0, 0.9);
  }
  if (j.state === 'burnt') {
    // Short black stumps of the leaves.
    for (let k = 0; k < (close ? 46 : 8); k++) {
      const a = k * GOLDEN;
      const el = lerp(1.45, 0.1, k / 46);
      const d: V3 = [Math.cos(a) * Math.cos(el), Math.sin(el), Math.sin(a) * Math.cos(el)];
      const c = add(top, mul(d, s.trunk * 0.7));
      b.wood([c, add(c, mul(d, s.trunk * (0.5 + 0.5 * r())))], [s.trunk * 0.09, s.trunk * 0.03], 3, 0.6);
    }
    return;
  }
  const n = close ? s.leaves : Math.min(36, s.leaves);
  const strand = (a: number, el: number, long: number, droop: number, wide: number, tile: SpeciesTile, order: number, clump: number, part: number): void => {
    const o: V3 = [Math.cos(a), 0, Math.sin(a)];
    const seg = close ? 4 : 2;
    let p = add(top, mul([o[0] * Math.cos(el), Math.sin(el), o[2] * Math.cos(el)], s.trunk * 0.6));
    const path: V3[] = [];
    for (let i = 0; i <= seg; i++) {
      path.push(p);
      const e = Math.max(-1.5, el - droop * Math.pow((i + 0.5) / seg, 1.5));
      p = add(p, mul(add(mul(o, Math.cos(e)), [0, Math.sin(e), 0]), long / seg));
      if (p[1] < 0.015) p = [p[0], 0.015, p[2]];
    }
    b.strip(path, (t) => wide * (0.35 + 0.65 * t), tile, { clump, order, part, across: [-o[2], 0, o[0]] });
  };
  for (let k = 0; k < n; k++) {
    const q = (k + 0.5) / n;
    const el = Math.asin(lerp(0.99, -0.25, q));
    strand(k * GOLDEN + rl(), el, s.long * (0.88 + 0.2 * rl()), 0.75 + 0.35 * rl(), s.long * (close ? 0.12 : 0.2), SpeciesTile.Needles, 0.2 + 0.8 * (1 - q), (k % 30) + 1, PlantPart.Leaf);
  }
  if (j.state === 'later') return; // the fire took the skirt
  const m = close ? s.skirt : Math.min(10, s.skirt);
  for (let k = 0; k < m; k++) strand(k * GOLDEN, lerp(-0.4, -1.35, k / m), Math.min(s.long * 0.95, s.trunkHigh * 1.05) * (0.8 + 0.3 * rl()), 0.7, s.long * (close ? 0.12 : 0.2), SpeciesTile.Needles, 0.2 * rl(), 0, PlantPart.Bark);
}
