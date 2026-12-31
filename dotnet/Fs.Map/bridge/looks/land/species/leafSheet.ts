/**
 * One picture with the leaves, fronds, needles and flowers of all 20 species, painted by this program. Pure: plain bytes, the same each time.
 *
 * Red: light and dark on the leaf. Green: how much of the second colour of the species (flower, young leaf). Blue: twig or stalk.
 * Alpha: where the leaf is. Smaller levels keep the same part of the picture covered, so that a crown does not get thin far away.
 */
import { numbers } from './plantBuilder';

export const SHEET_SIDE = 4;

export const SpeciesTile = {
  /** Long sickle leaves that hang from a twig. */
  Gum: 0,
  /** Very narrow hanging leaves. */
  GumNarrow: 1,
  /** Broad stiff leaves that stand in all directions. */
  GumBroad: 2,
  /** A flat spray: twigs in pairs with leaves in pairs. */
  Broad: 3,
  /** Fine green twigs of a cypress-pine. */
  Cypress: 4,
  /** Long thin green twigs of a she-oak. */
  Sheoak: 5,
  /** Lower half of a tree fern frond, one side of it: the stalk is at the left, the foot below. */
  Frond: 6,
  /** Long needle leaves of a grass tree, foot below. */
  Needles: 7,
  /** Upper half of the same frond. */
  FrondTip: 8,
  /** Stiff leaves with teeth, crowded towards the ends of short branches. */
  Serrata: 9,
  /** One leathery leaf with teeth, widest near the tip, foot below. */
  Waratah: 10,
  /** Twigs with fine needles all round, like bottle brushes. */
  Heath: 11,
  /** Young shoots after a fire: a few short stems with leaves. */
  Young: 12,
  /** Flowers close together on a candle or a spike. No holes. */
  Candle: 13,
  /** A strip of bark with torn sides. */
  Strip: 14,
  /** Flowers of a waratah head. No holes. */
  Flower: 15,
} as const;
export type SpeciesTile = (typeof SpeciesTile)[keyof typeof SpeciesTile];

export interface SheetLevel {
  size: number;
  data: Uint8Array;
}

class Tile {
  readonly data: Float32Array;
  /** Leaves and fills in their order, painted by paint(). */
  private readonly todo: (() => void)[] = [];
  constructor(readonly n: number) {
    this.data = new Float32Array(n * n * 4);
  }

  put(x: number, y: number, cover: number, shade: number, second: number, twig: number): void {
    if (cover <= 0 || x < 0 || y < 0 || x >= this.n || y >= this.n) return;
    const o = (y * this.n + x) * 4;
    const d = this.data;
    d[o] = d[o]! + (shade - d[o]!) * cover;
    d[o + 1] = d[o + 1]! + (second - d[o + 1]!) * cover;
    d[o + 2] = d[o + 2]! + (twig - d[o + 2]!) * cover;
    d[o + 3] = Math.max(d[o + 3]!, cover);
  }

  /** Paints what was asked for, a few leaves at a time. */
  *paint(): Generator<void, void> {
    for (const [k, one] of this.todo.entries()) {
      one();
      if (k % 12 === 11) yield;
    }
  }

  /** One leaf from (x, y), all in parts of the tile. `form`: where it is widest (0.5 middle), `teeth`: depth of the teeth. */
  blade(x: number, y: number, angle: number, long: number, wide: number, o: { bend?: number; shade?: number; second?: number; twig?: number; form?: number; blunt?: number; teeth?: number; rib?: number } = {}): void {
    this.todo.push(() => this.leaf(x, y, angle, long, wide, o));
  }

  private leaf(x: number, y: number, angle: number, long: number, wide: number, o: { bend?: number; shade?: number; second?: number; twig?: number; form?: number; blunt?: number; teeth?: number; rib?: number }): void {
    const n = this.n;
    const bend = (o.bend ?? 0) * long;
    const [c, s] = [Math.cos(angle), Math.sin(angle)];
    const reach = Math.abs(bend) + wide + 2 / n;
    const xs = [x, x + c * long].flatMap((v) => [v - reach, v + reach]);
    const ys = [y, y + s * long].flatMap((v) => [v - reach, v + reach]);
    const form = o.form ?? 0.4;
    const k = Math.log(0.5) / Math.log(form);
    const blunt = o.blunt ?? 1;
    const shade = o.shade ?? 0.7;
    const half = Math.max(wide / 2, 0.6 / n);
    for (let j = Math.max(0, Math.floor(Math.min(...ys) * n)); j <= Math.min(n - 1, Math.ceil(Math.max(...ys) * n)); j++) {
      for (let i = Math.max(0, Math.floor(Math.min(...xs) * n)); i <= Math.min(n - 1, Math.ceil(Math.max(...xs) * n)); i++) {
        const px = (i + 0.5) / n - x;
        const py = (j + 0.5) / n - y;
        const t = (px * c + py * s) / long;
        if (t <= 0 || t >= 1) continue;
        const q = -px * s + py * c - bend * 4 * t * (1 - t);
        // Most points of the frame are beside the leaf: no slow sums for them.
        if (Math.abs(q) > half + 1 / n) continue;
        let w = half * Math.pow(Math.sin(Math.PI * Math.pow(t, k)), blunt);
        if (o.teeth) w *= 1 - o.teeth * ((t * 13) % 1);
        const cover = Math.min(1, (w - Math.abs(q)) * n + 0.5);
        if (cover <= 0) continue;
        const rib = 1 - Math.min(1, Math.abs(q) / Math.max(half * 0.16, 0.7 / n));
        const light = shade * (q > 0 ? 1.06 : 0.9) * (0.88 + 0.18 * t) + rib * (o.rib ?? 0.16);
        this.put(i, j, cover, Math.min(1, light), o.second ?? 0, o.twig ?? 0);
      }
    }
  }

  twig(x: number, y: number, angle: number, long: number, wide: number, bend = 0): void {
    this.blade(x, y, angle, long, wide, { bend, shade: 0.62, twig: 1, form: 0.3, blunt: 0.4, rib: 0 });
  }

  every(f: (u: number, v: number) => [number, number, number, number]): void {
    this.todo.push(() => this.fill(f));
  }

  private fill(f: (u: number, v: number) => [number, number, number, number]): void {
    for (let j = 0; j < this.n; j++) for (let i = 0; i < this.n; i++) {
      const [shade, second, twig, cover] = f((i + 0.5) / this.n, (j + 0.5) / this.n);
      this.put(i, j, cover, shade, second, twig);
    } // prettier-ignore
  }
}

const DOWN = -Math.PI / 2;
const UP = Math.PI / 2;

const PAINT: Record<SpeciesTile, (t: Tile, r: () => number) => void> = {
  [SpeciesTile.Gum]: (t, r) => hanging(t, r, 104, 0.185, 0.035, 0.16),
  [SpeciesTile.GumNarrow]: (t, r) => hanging(t, r, 135, 0.185, 0.0205, 0.1),
  [SpeciesTile.GumBroad]: (t, r) => {
    const stem: Twig = { x: 0.5, y: 0, a: UP + 0.1, long: 0.84, bend: -0.06 };
    for (const w of sideTwigs(t, r, stem, 8, 0.5, 0.75)) {
      alongTwig(w, 8, 0.2, (x, y, a, s, side) => t.blade(x, y, a + side * (0.45 + 0.6 * r()) * (s > 0.97 ? 0.2 : 1), 0.1 + 0.07 * r(), 0.036 + 0.018 * r(), { bend: side * -0.12 * r(), shade: 0.42 + 0.42 * r(), form: 0.4, second: r() < 0.09 ? 0.6 : 0 }));
    }
  },
  [SpeciesTile.Broad]: (t, r) => {
    const stem: Twig = { x: 0.5, y: 0, a: UP - 0.05, long: 0.86, bend: 0.03 };
    for (const w of sideTwigs(t, r, stem, 12, 0.46, 0.85, true)) {
      for (const side of [-1, 1]) alongTwig(w, 5, 0.18, (x, y, a, s) => t.blade(x, y, a + side * (0.55 + 0.25 * r()) * (s > 0.97 ? 0.35 : 1), 0.105 + 0.03 * r(), 0.044, { shade: 0.4 + 0.42 * r(), form: 0.45, rib: 0.22, second: s > 0.97 && r() < 0.07 ? 0.7 : 0 }));
    }
  },
  [SpeciesTile.Cypress]: (t, r) => {
    // Upright plumes: a thin stem with short twigs close to it, and finer ones on those.
    for (const [lean, long] of [[-0.3, 0.7], [0.27, 0.74], [-0.1, 0.9], [0.1, 0.82], [-0.02, 0.97]] as const) {
      const stem: Twig = { x: 0.5, y: 0, a: UP + lean, long, bend: -lean * 0.35 };
      t.twig(stem.x, stem.y, stem.a, stem.long, 0.012, stem.bend);
      alongTwig(stem, 30, 0.1, (x, y, a, s, side) => {
        const w: Twig = { x, y, a: a + side * (0.3 + 0.3 * r()) * (s > 0.97 ? 0.2 : 1), long: (0.2 - 0.13 * s) * (0.8 + 0.4 * r()), bend: side * -0.12 };
        const shade = 0.4 + 0.42 * r();
        t.blade(w.x, w.y, w.a, w.long, 0.0125, { bend: w.bend, shade, form: 0.5, blunt: 0.35, rib: 0 });
        alongTwig(w, 6, 0.25, (px, py, b, _, si) => t.blade(px, py, b + si * 0.5, 0.045, 0.0105, { shade: shade * (0.85 + 0.3 * r()), form: 0.5, blunt: 0.35, rib: 0 }));
      });
    }
  },
  [SpeciesTile.Sheoak]: (t, r) => {
    // Loose wisps with air between them: each one is a few needle twigs from one place on the branch.
    const branch: Twig = { x: 0.05, y: 0.9, a: 0.04, long: 0.9, bend: 0.05 };
    t.twig(branch.x, branch.y, branch.a, branch.long, 0.012, branch.bend);
    for (let w = 0; w < 9; w++) {
      const [x, y] = onTwig(branch, 0.04 + (0.92 * (w + 0.8 * r())) / 9);
      const lean = (r() - 0.5) * 0.5;
      const long = (0.45 + 0.42 * r()) * (1 - 0.25 * Math.abs(x - 0.5) * 2);
      for (let k = 0; k < 9; k++) t.blade(x, y, DOWN + lean + (r() - 0.5) * 0.42, long * (0.65 + 0.35 * r()), 0.0085, { bend: (r() - 0.5) * 0.16 - lean * 0.12, shade: 0.4 + 0.45 * r(), form: 0.4, blunt: 0.3, rib: 0 });
    }
  },
  [SpeciesTile.Frond]: (t, r) => halfFrond(t, r, 0),
  [SpeciesTile.Needles]: (t, r) => {
    for (let k = 0; k < 15; k++) {
      const x = 0.12 + (0.76 * k) / 14;
      t.blade(x, 0, UP + (x - 0.5) * -0.12 + (r() - 0.5) * 0.12, 0.82 + 0.17 * r(), 0.026, { bend: (r() - 0.5) * 0.05, shade: 0.45 + 0.45 * r(), form: 0.3, blunt: 0.35, rib: 0.12 });
    }
  },
  [SpeciesTile.FrondTip]: (t, r) => halfFrond(t, r, 0.5),
  [SpeciesTile.Serrata]: (t, r) => {
    const stem: Twig = { x: 0.46, y: 0, a: UP + 0.04, long: 0.7, bend: 0.08 };
    for (const w of sideTwigs(t, r, stem, 5, 0.46, 0.7)) {
      // Leaves stand all round the twig: those that point to the eye look short.
      alongTwig(w, 15, 0.42, (x, y, a, s, _, k) => {
        const round = k * 2.4;
        const open = 0.35 + 0.95 * (1 - s) * 1.7;
        t.blade(x, y, a + Math.sin(round) * Math.min(1.5, open), 0.24 * (0.55 + 0.45 * Math.abs(Math.sin(round * 0.5 + 0.6))) * (0.85 + 0.3 * r()), 0.042, { bend: (r() - 0.5) * 0.2, shade: 0.4 + 0.45 * r(), form: 0.6, blunt: 0.6, teeth: 0.28, rib: 0.3, second: r() < 0.06 ? 0.4 : 0 });
      });
    }
  },
  [SpeciesTile.Waratah]: (t) => {
    t.every((u, v) => {
      const x = Math.abs(u - 0.5) * 2;
      const s = (v - 0.1) / 0.89;
      const tooth = v > 0.42 ? 0.13 * ((v * 11) % 1) : 0;
      const wide = s <= 0 ? 0.05 : Math.max(0.05, 0.94 * Math.pow(Math.sin(Math.PI * Math.pow(Math.min(1, s), 1.75)), 0.7) * (1 - tooth));
      const cover = Math.max(0, Math.min(1, ((wide - x) * t.n) / 2 + 0.5)) * (v < 0.99 ? 1 : 0);
      const vein = Math.pow(Math.abs(Math.sin((v - x * 0.22) * 34)), 14) * 0.12;
      return [0.55 + 0.2 * (u > 0.5 ? 1 : -0.4) * (1 - x) + (x < 0.06 ? 0.3 : 0) + vein - 0.12 * x, 0, v < 0.1 ? 0.6 : 0, cover];
    });
  },
  [SpeciesTile.Heath]: (t, r) => {
    // Round brushes, those behind first. Each one is drawn as a round thing: dark needles at its sides, light ones that point to the eye.
    const brushes: Twig[] = [
      { x: 0.5, y: 0.02, a: UP + 0.62, long: 0.66, bend: -0.14 }, { x: 0.5, y: 0.02, a: UP - 0.64, long: 0.64, bend: 0.14 }, { x: 0.46, y: 0.2, a: UP + 0.42, long: 0.72, bend: -0.1 },
      { x: 0.55, y: 0.18, a: UP - 0.42, long: 0.74, bend: 0.1 }, { x: 0.5, y: 0, a: UP + 0.24, long: 0.9, bend: 0.06 }, { x: 0.52, y: 0, a: UP - 0.2, long: 0.86, bend: -0.05 }, { x: 0.5, y: 0.1, a: UP + 0.02, long: 0.85, bend: 0.05 },
    ]; // prettier-ignore
    for (const b of brushes) {
      t.twig(b.x, b.y, b.a, b.long, 0.018, b.bend);
      const n = Math.round(b.long * 62);
      for (const ring of [1, 0.55, 0]) alongTwig(b, n, 0.12, (_x, _y, _a, s0) => {
        for (const side of [-1, 1]) {
          // Not at equal distances: that would look like stripes.
          const s = Math.min(1, s0 + 0.03 * r());
          const [x, y, a] = onTwig(b, s);
          const lean = ring ? side * (ring * 0.95 + 0.3 * r()) : (r() - 0.5) * 1.6;
          const long = (ring === 1 ? 0.062 : ring ? 0.05 : 0.03) * (0.85 + 0.35 * r()) * (s > 0.95 ? 1.15 : 1);
          t.blade(x, y, a + lean * (s > 0.96 ? 0.45 : 1), Math.min(long, 0.995 - y), 0.0115, { shade: (ring === 1 ? 0.22 : ring ? 0.42 : 0.62) + 0.32 * r(), form: 0.45, blunt: 0.35, rib: 0 });
        }
      });
    }
  },
  [SpeciesTile.Young]: (t, r) => {
    for (const [x, lean, long] of [[0.24, 0.2, 0.62], [0.45, -0.05, 0.8], [0.63, 0.1, 0.55], [0.76, -0.22, 0.7]] as const) {
      const w: Twig = { x, y: 0, a: UP + lean, long, bend: (r() - 0.5) * 0.12 };
      t.twig(w.x, w.y, w.a, w.long, 0.013, w.bend);
      alongTwig(w, 10, 0.08, (px, py, a, s, side) => t.blade(px, py, a + side * (0.5 + 0.5 * r()) * (s > 0.97 ? 0.15 : 1), Math.min(0.99 - py, 0.2 + 0.07 * r()) * (1.1 - 0.35 * s), 0.058 + 0.016 * r(), { bend: side * -0.14 * r(), shade: 0.45 + 0.42 * r(), form: 0.38, second: s > 0.88 && r() < 0.5 ? 1 : 0 }));
    }
  },
  [SpeciesTile.Candle]: (t, r) => {
    t.every(() => [0.35, 0.7, 0, 1]);
    for (let j = 0; j < 40; j++) for (let i = 0; i < 17; i++) {
      const u = (i + (j % 2) * 0.5) / 16.5;
      t.blade(u, j / 40 - 0.02, UP + (r() - 0.5) * 0.5, 0.06, 0.03, { shade: 0.55 + 0.42 * r(), second: 1, form: 0.6, blunt: 0.5, rib: 0.1 });
    } // prettier-ignore
  },
  [SpeciesTile.Strip]: (t, r) => {
    const w = Array.from({ length: 12 }, () => [r(), r(), r()] as const);
    const at = (v: number, k: 0 | 1 | 2): number => {
      const x = Math.min(10.99, v * 11);
      const i = Math.floor(x);
      return w[i]![k] + (w[i + 1]![k] - w[i]![k]) * (x - i);
    };
    t.every((u, v) => {
      const mid = 0.5 + 0.2 * (at(v, 0) - 0.5);
      const wide = 0.13 + 0.24 * at(v, 1) * Math.min(1, v * 3 + 0.25);
      const edge = (wide - Math.abs(u - mid)) * t.n;
      return [0.45 + 0.4 * at(v, 2) + 0.25 * ((u - mid) / wide), 0, 0, Math.max(0, Math.min(1, edge))];
    });
  },
  [SpeciesTile.Flower]: (t, r) => {
    t.every(() => [0.3, 1, 0, 1]);
    for (let j = 0; j < 13; j++) for (let i = 0; i < 13; i++) t.blade((i + (j % 2) * 0.5) / 12.5, j / 13 - 0.03, UP + (r() - 0.5) * 1.1, 0.13, 0.05, { bend: 0.35 * (r() - 0.5), shade: 0.5 + 0.45 * r(), second: 1, form: 0.65, blunt: 0.5, rib: 0.2 });
  },
};

/** A short twig: it starts at a place, goes one way and bends to its left by a part of its length. */
interface Twig { x: number; y: number; a: number; long: number; bend: number } // prettier-ignore

/** Place and direction on a twig, 0 its foot to 1 its tip. */
function onTwig(w: Twig, s: number): [x: number, y: number, a: number] {
  const over = w.bend * w.long * 4 * s * (1 - s);
  return [w.x + Math.cos(w.a) * w.long * s - Math.sin(w.a) * over, w.y + Math.sin(w.a) * w.long * s + Math.cos(w.a) * over, w.a + Math.atan(w.bend * 4 * (1 - 2 * s))];
}

/** Single leaves from the foot part `from` to the tip, left and right in turn, so that no point has them all. */
function alongTwig(w: Twig, n: number, from: number, leaf: (x: number, y: number, a: number, s: number, side: number, k: number) => void): void {
  for (let k = 0; k < n; k++) {
    const s = from + ((1 - from) * k) / Math.max(1, n - 1);
    leaf(...onTwig(w, s), s, k % 2 ? 1 : -1, k);
  }
}

/** Draws a twig with smaller ones to its sides, in turn or in pairs. Gives all of them, the main one last. */
function sideTwigs(t: Tile, r: () => number, stem: Twig, n: number, long: number, open: number, pairs = false): Twig[] {
  t.twig(stem.x, stem.y, stem.a, stem.long, 0.018, stem.bend);
  const out = Array.from({ length: n }, (_, k): Twig => {
    const s = 0.12 + (0.76 * (pairs ? Math.floor(k / 2) * 2 : k + 0.5 * r())) / n;
    const [x, y, a] = onTwig(stem, s);
    const side = k % 2 ? 1 : -1;
    const w = { x, y, a: a + side * open * (0.85 + 0.3 * r()), long: long * (1.12 - 0.62 * s) * (0.85 + 0.3 * r()), bend: side * -0.1 };
    t.twig(w.x, w.y, w.a, w.long, 0.011, w.bend);
    return w;
  });
  return [...out, stem];
}

/** Leaves on a thin branch that arches over the picture; small twigs hang from it, and the leaves hang from those. */
function hanging(t: Tile, r: () => number, count: number, long: number, wide: number, bend: number): void {
  const arch: Twig = { x: 0.07, y: 0.72, a: 0.03, long: 0.86, bend: 0.23 };
  t.twig(arch.x, arch.y, arch.a, arch.long, 0.014, arch.bend);
  const twigs = Array.from({ length: 9 }, (_, k): Twig => {
    const [x, y] = onTwig(arch, 0.04 + (0.92 * (k + 0.7 * r())) / 9);
    return { x, y, a: DOWN + (x - 0.5) * 0.7 + (r() - 0.5) * 0.7, long: (0.26 + 0.34 * r()) * (y / 0.9), bend: (r() - 0.5) * 0.3 };
  });
  for (const w of twigs) t.twig(w.x, w.y, w.a, w.long, 0.01, w.bend);
  for (let k = 0; k < count; k++) {
    const w = twigs[k % twigs.length]!;
    const [x, y, a] = onTwig(w, 0.02 + 0.98 * ((k * 0.618) % 1));
    const size = Math.min(long * (0.7 + 0.5 * r()), Math.max(0.08, y - 0.01));
    t.blade(x, y, DOWN + (a - DOWN) * 0.35 + (r() - 0.5) * 0.9, size, wide * (0.75 + 0.45 * r()), { bend: (r() < 0.5 ? -1 : 1) * bend * (0.4 + r()), shade: 0.4 + 0.46 * r(), form: 0.36, blunt: 0.9, second: r() < 0.05 ? 0.55 : 0 });
  }
}

/**
 * One side of a fern frond, cut three times: leaflets along the stalk (left border), smaller ones along each of them, with toothed sides.
 * The frond is a wide triangle: longest leaflets near its foot. `from`: this tile shows the part from there, half of the frond long.
 */
function halfFrond(t: Tile, r: () => number, from: number): void {
  const gap = 0.027;
  for (let k = 0; k * gap < 1; k++) {
    const T = 0.075 + k * gap;
    const y = (T - from) * 2;
    if (y < -0.25 || y > 1.05 || T > 0.995) continue;
    const long = 0.97 * Math.min(1, Math.pow((T - 0.04) / 0.17, 0.8)) * Math.min(1, Math.pow((1 - T) / 0.76, 0.85)) * (0.93 + 0.07 * r());
    const a = 0.13 + 0.1 * r();
    t.blade(0, y, a, long, 0.009, { shade: 0.75, form: 0.3, blunt: 0.3, rib: 0, bend: 0.03 });
    const n = Math.max(3, Math.round(long / 0.031));
    for (let q = 0; q < n; q++) {
      const s = (q + 0.4) / n;
      const [x, z] = onTwig({ x: 0, y, a, long, bend: 0.03 }, s);
      for (const up of [-1, 1]) t.blade(x, z, a + up * 1.2, 0.036 * (1.08 - 0.75 * s * s), 0.0235, { shade: 0.36 + 0.5 * r(), form: 0.35, blunt: 0.75, teeth: 0.3, rib: 0.1 });
    }
  }
  t.twig(0, -0.3, UP, 1.6, from ? 0.03 : 0.05);
}

/** The whole sheet with its smaller levels. `tile`: pixels of one tile, a power of two. */
export function leafSheet(tile = 256): SheetLevel[] {
  const work = leafSheetSteps(tile);
  for (;;) {
    const next = work.next();
    if (next.done) return next.value;
  }
}

/** The same in pieces, for the map: a picture on the screen waits for one piece at most. */
export function* leafSheetSteps(tile = 256): Generator<void, SheetLevel[]> {
  const size = tile * SHEET_SIDE;
  let data: Uint8Array<ArrayBuffer> = new Uint8Array(size * size * 4);
  const covered: number[] = [];
  for (let k = 0; k < SHEET_SIDE * SHEET_SIDE; k++) {
    const t = new Tile(tile);
    PAINT[k as SpeciesTile](t, numbers(900 + k * 77));
    yield* t.paint();
    yield;
    const d = t.data;
    const mean = [0, 0, 0, 0];
    let solid = 0;
    for (let i = 0; i < d.length; i += 4) {
      const a = d[i + 3]!;
      for (let c = 0; c < 3; c++) mean[c]! += d[i + c]! * a;
      mean[3]! += a;
      if (a > 0.5) solid++;
    }
    covered.push(solid / (tile * tile));
    yield;
    const [ox, oy] = [(k % SHEET_SIDE) * tile, Math.floor(k / SHEET_SIDE) * tile];
    for (let j = 0; j < tile; j++) for (let i = 0; i < tile; i++) {
      const from = (j * tile + i) * 4;
      const to = ((oy + j) * size + ox + i) * 4;
      const a = d[from + 3]!;
      // Where there is no leaf the colour is the mean of the tile: no dark line round the leaves.
      for (let c = 0; c < 3; c++) data[to + c] = 255 * (a > 0.02 ? d[from + c]! : mean[c]! / mean[3]!);
      data[to + 3] = a * 255;
    } // prettier-ignore
    yield;
  }
  const out: SheetLevel[] = [{ size, data }];
  for (let s = size / 2; s >= 1; s /= 2) {
    data = yield* half(data, s * 2);
    if (s >= SHEET_SIDE * 4) yield* keepCover(data, s, covered);
    out.push({ size: s, data });
    yield;
  }
  return out;
}

function* half(from: Uint8Array, size: number): Generator<void, Uint8Array<ArrayBuffer>> {
  const s = size / 2;
  const out = new Uint8Array(s * s * 4);
  for (let j = 0; j < s; j++) {
    if (j % 32 === 31) yield;
    for (let i = 0; i < s; i++) {
    const at = [0, 4, size * 4, size * 4 + 4].map((o) => (j * 2 * size + i * 2) * 4 + o);
    let a = 0;
    for (const k of at) a += from[k + 3]!;
    for (let c = 0; c < 3; c++) {
      let sum = 0;
      for (const k of at) sum += from[k + c]! * (from[k + 3]! + 1);
      out[(j * s + i) * 4 + c] = sum / (a + 4);
    }
    // Mostly the cover of one of the four points, not their mean: with the mean the gaps between leaves close and a twig looks like one big leaf.
    const one = from[at[(Math.imul(i, 7919) ^ Math.imul(j, 104729) ^ ((i * j) >> 2)) & 3]! + 3]!;
    out[(j * s + i) * 4 + 3] = 0.3 * (a / 4) + 0.7 * one;
    }
  } // prettier-ignore
  return out;
}

/** Makes a small level as full as the first one, tile by tile. */
function* keepCover(data: Uint8Array, size: number, covered: number[]): Generator<void, void> {
  const t = size / SHEET_SIDE;
  for (const [k, want] of covered.entries()) {
    const all: number[] = [];
    const at: number[] = [];
    for (let j = 0; j < t; j++) for (let i = 0; i < t; i++) at.push((((Math.floor(k / SHEET_SIDE) * t + j) * size + (k % SHEET_SIDE) * t + i) * 4) + 3); // prettier-ignore
    for (const i of at) all.push(data[i]!);
    all.sort((a, b) => b - a);
    const edge = Math.max(8, all[Math.min(all.length - 1, Math.floor(want * all.length))]!);
    const f = Math.min(3, 128 / edge);
    if (want < 0.98) for (const i of at) data[i] = Math.min(255, data[i]! * f);
    yield;
  }
}
