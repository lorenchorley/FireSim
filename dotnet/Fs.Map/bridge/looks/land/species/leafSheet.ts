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
  /** Dense glossy leaves in threes. */
  Broad: 3,
  /** Fine green twigs of a cypress-pine. */
  Cypress: 4,
  /** Long thin green twigs of a she-oak. */
  Sheoak: 5,
  /** Frond of a tree fern, foot below. */
  Frond: 6,
  /** Long needle leaves of a grass tree, foot below. */
  Needles: 7,
  /** Dead leaves that hang. */
  Skirt: 8,
  /** Stiff leaves with teeth, all from one point below. */
  Serrata: 9,
  /** Leaves that are widest near the tip, on a stem that stands up. */
  Waratah: 10,
  /** Short fine leaves close together on stems that stand up. */
  Heath: 11,
  /** Round young leaves after a fire. */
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

  /** One leaf from (x, y), all in parts of the tile. `form`: where it is widest (0.5 middle), `teeth`: depth of the teeth. */
  blade(x: number, y: number, angle: number, long: number, wide: number, o: { bend?: number; shade?: number; second?: number; twig?: number; form?: number; blunt?: number; teeth?: number; rib?: number } = {}): void {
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
    for (let k = 0; k < 6; k++) t.twig(0.5, 0.5, k * 1.05 + r() * 0.5, 0.36, 0.012, 0.1);
    for (let k = 0; k < 88; k++) {
      const a = k * 2.4;
      const d = 0.06 + 0.31 * Math.sqrt(k / 88);
      t.blade(0.5 + Math.cos(a) * d, 0.5 + Math.sin(a) * d, a + (r() - 0.5) * 1.6, 0.125 + 0.035 * r(), 0.044, { bend: (r() - 0.5) * 0.3, shade: 0.5 + 0.35 * r(), form: 0.38, second: r() < 0.12 ? 0.6 : 0 });
    }
  },
  [SpeciesTile.Broad]: (t, r) => {
    for (let k = 0; k < 46; k++) {
      const a = k * 2.4;
      const d = 0.4 * Math.sqrt((k + 0.5) / 46);
      const [x, y] = [0.5 + Math.cos(a) * d, 0.5 + Math.sin(a) * d];
      const out = a + (r() - 0.5) * 1.4;
      for (const q of [-0.75, 0.75, 0]) {
        const long = Math.min(0.17, 0.02 + Math.max(0.05, 0.49 - Math.hypot(x - 0.5, y - 0.5)) * 1.2);
        t.blade(x, y, out + q, long * (q ? 0.85 : 1), 0.05, { shade: 0.45 + 0.4 * r(), form: 0.45, second: r() < 0.05 ? 0.7 : 0 });
      }
    }
  },
  [SpeciesTile.Cypress]: (t, r) => {
    const grow = (x: number, y: number, a: number, long: number, level: number): void => {
      t.blade(x, y, a, long, level > 1 ? 0.014 : 0.02, { shade: 0.45 + 0.4 * r(), form: 0.5, blunt: 0.35, twig: level === 0 ? 0.7 : 0, rib: 0 });
      if (level === 3) return;
      const n = level === 0 ? 11 : 6;
      for (let k = 1; k <= n; k++) {
        const s = k / n;
        const side = k % 2 ? 1 : -1;
        grow(x + Math.cos(a) * long * s, y + Math.sin(a) * long * s, a + side * (0.35 + 0.35 * r()) * (s > 0.95 ? 0.2 : 1), long * (level === 0 ? 0.48 : 0.42) * (1.1 - 0.5 * s), level + 1);
      }
    };
    for (const a of [-0.42, 0, 0.42]) grow(0.5, 0.04, UP + a, 0.62, 0);
  },
  [SpeciesTile.Sheoak]: (t, r) => {
    t.twig(0.05, 0.9, 0.05, 0.9, 0.018, 0.05);
    for (let k = 0; k < 58; k++) {
      const x = 0.06 + 0.88 * ((k * 0.618) % 1);
      const long = (0.5 + 0.42 * r()) * (1 - 0.35 * Math.abs(x - 0.5) * 2);
      t.blade(x, 0.95 - 0.06 * r(), DOWN + (r() - 0.5) * 0.28, long, 0.0125, { bend: (r() - 0.5) * 0.12, shade: 0.42 + 0.45 * r(), form: 0.4, blunt: 0.3, rib: 0 });
    }
  },
  [SpeciesTile.Frond]: (t, r) => {
    for (let k = 0; k < 30; k++) {
      const v = 0.05 + (0.93 * k) / 30;
      const long = 0.47 * Math.pow(Math.sin(Math.PI * Math.min(1, 0.1 + v * 0.9)), 0.6) * (0.92 + 0.1 * r());
      for (const side of [-1, 1]) {
        const a = side > 0 ? 0.32 : Math.PI - 0.32;
        t.blade(0.5, v, a, long, 0.007, { shade: 0.8, form: 0.3, blunt: 0.3, rib: 0 });
        const n = 14;
        for (let q = 1; q < n; q++) {
          const s = q / n;
          const x = 0.5 + Math.cos(a) * long * s;
          const y = v + Math.sin(a) * long * s;
          for (const up of [-1, 1]) t.blade(x, y, a + up * 1.25, 0.021 * (1.25 - s * 0.8), 0.0145, { shade: 0.5 + 0.35 * r(), form: 0.4, rib: 0.08 });
        }
      }
    }
    t.twig(0.5, 0, UP, 0.99, 0.02);
  },
  [SpeciesTile.Needles]: (t, r) => {
    for (let k = 0; k < 15; k++) {
      const x = 0.12 + (0.76 * k) / 14;
      t.blade(x, 0, UP + (x - 0.5) * -0.12 + (r() - 0.5) * 0.12, 0.82 + 0.17 * r(), 0.026, { bend: (r() - 0.5) * 0.05, shade: 0.45 + 0.45 * r(), form: 0.3, blunt: 0.35, rib: 0.12 });
    }
  },
  [SpeciesTile.Skirt]: (t, r) => {
    for (let k = 0; k < 24; k++) t.blade(0.08 + 0.84 * r(), 0, UP + (r() - 0.5) * 0.22, 0.6 + 0.39 * r(), 0.024, { bend: (r() - 0.5) * 0.12, shade: 0.4 + 0.5 * r(), form: 0.35, blunt: 0.35, rib: 0.1 });
  },
  [SpeciesTile.Serrata]: (t, r) => {
    // Several rosettes on short branches.
    for (const [x, y, lean] of [[0.5, 0.6, 0], [0.24, 0.42, -0.5], [0.77, 0.45, 0.5], [0.4, 0.24, -0.25], [0.66, 0.2, 0.3]] as const) {
      t.twig(0.5, 0, Math.atan2(y, x - 0.5), Math.hypot(x - 0.5, y), 0.018);
      for (let k = 0; k < 17; k++) {
        const a = ((k * 0.618) % 1 - 0.5) * 3.9 + lean;
        t.blade(x, y, UP - a, (0.23 + 0.09 * r()) * (Math.abs(a - lean) > 1.4 ? 0.8 : 1), 0.042, { bend: (r() - 0.5) * 0.14, shade: 0.42 + 0.42 * r(), form: 0.62, blunt: 0.6, teeth: 0.25, rib: 0.3, second: k > 15 ? 0.35 : 0 });
      }
    }
  },
  [SpeciesTile.Waratah]: (t, r) => {
    t.twig(0.5, 0, UP, 0.82, 0.022, 0.02);
    for (let k = 0; k < 22; k++) {
      const v = 0.05 + (0.72 * k) / 22;
      const a = (k % 2 ? 1 : -1) * (0.95 - 0.6 * v) + (r() - 0.5) * 0.4;
      t.blade(0.5, v, UP - a, 0.31 + 0.06 * r(), 0.085, { bend: (r() - 0.5) * 0.12, shade: 0.42 + 0.42 * r(), form: 0.7, blunt: 0.7, teeth: v > 0.3 ? 0.1 : 0, rib: 0.25 });
    }
  },
  [SpeciesTile.Heath]: (t, r) => {
    for (let k = 0; k < 7; k++) {
      const lean = (k - 3) * 0.2 + (r() - 0.5) * 0.1;
      const long = 0.86 - Math.abs(k - 3) * 0.05 - 0.08 * r();
      t.twig(0.5, 0.01, UP - lean, long, 0.013);
      for (let q = 0; q < 52; q++) {
        const s = 0.2 + (0.8 * q) / 52;
        const side = q % 2 ? 1 : -1;
        t.blade(0.5 + Math.sin(lean) * long * s, 0.01 + Math.cos(lean) * long * s, UP - lean - side * (0.7 + 0.35 * r()), 0.062 + 0.02 * r(), 0.0115, { shade: 0.42 + 0.45 * r(), form: 0.6, blunt: 0.35, rib: 0, second: 0 });
      }
    }
  },
  [SpeciesTile.Young]: (t, r) => {
    for (let k = 0; k < 7; k++) {
      const a = (k - 3) * 0.33;
      t.twig(0.5, 0.02, UP - a, 0.8, 0.011, 0.04);
      for (let q = 0; q < 12; q++) {
        const s = 0.12 + (0.88 * q) / 12;
        const long = 0.125 * (1.15 - 0.55 * s);
        for (const side of [-1, 1]) t.blade(0.5 + Math.sin(a) * 0.8 * s, 0.02 + Math.cos(a) * 0.8 * s, UP - a - side * (0.9 + 0.3 * r()), long, long * 0.55, { shade: 0.55 + 0.35 * r(), form: 0.42, blunt: 0.75, second: Math.max(0, s * 1.5 - 0.6) });
      }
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

/** Leaves on a branch that comes in above; they hang, as those of most gum trees do. */
function hanging(t: Tile, r: () => number, count: number, long: number, wide: number, bend: number): void {
  const twigs = [-1, -0.68, -0.36, -0.05, 0.28, 0.6, 1].map((x) => ({ a: DOWN + x * 0.95 + (r() - 0.5) * 0.2, long: 0.56 + 0.1 * r(), bend: x * 0.12 }));
  for (const w of twigs) t.twig(0.5, 0.96, w.a, w.long, 0.012, w.bend);
  for (let k = 0; k < count; k++) {
    const w = twigs[k % twigs.length]!;
    const s = 0.16 + 0.84 * ((k * 0.618) % 1);
    const across = w.bend * w.long * 4 * s * (1 - s);
    const x = 0.5 + Math.cos(w.a) * w.long * s - Math.sin(w.a) * across;
    const y = 0.96 + Math.sin(w.a) * w.long * s + Math.cos(w.a) * across;
    const size = Math.min(long * (0.75 + 0.4 * r()), Math.max(0.08, y - 0.01));
    t.blade(x, y, DOWN + (w.a - DOWN) * 0.35 + (r() - 0.5) * 0.75, size, wide * (0.8 + 0.4 * r()), { bend: (r() < 0.5 ? -1 : 1) * bend * (0.4 + r()), shade: 0.44 + 0.42 * r(), form: 0.36, blunt: 0.9, second: r() < 0.07 ? 0.65 : 0 });
  }
}

/** The whole sheet with its smaller levels. `tile`: pixels of one tile, a power of two. */
export function leafSheet(tile = 256): SheetLevel[] {
  const size = tile * SHEET_SIDE;
  let data: Uint8Array<ArrayBuffer> = new Uint8Array(size * size * 4);
  const covered: number[] = [];
  for (let k = 0; k < SHEET_SIDE * SHEET_SIDE; k++) {
    const t = new Tile(tile);
    PAINT[k as SpeciesTile](t, numbers(900 + k * 77));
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
    const [ox, oy] = [(k % SHEET_SIDE) * tile, Math.floor(k / SHEET_SIDE) * tile];
    for (let j = 0; j < tile; j++) for (let i = 0; i < tile; i++) {
      const from = (j * tile + i) * 4;
      const to = ((oy + j) * size + ox + i) * 4;
      const a = d[from + 3]!;
      // Where there is no leaf the colour is the mean of the tile: no dark line round the leaves.
      for (let c = 0; c < 3; c++) data[to + c] = 255 * (a > 0.02 ? d[from + c]! : mean[c]! / mean[3]!);
      data[to + 3] = a * 255;
    } // prettier-ignore
  }
  const out: SheetLevel[] = [{ size, data }];
  for (let s = size / 2; s >= 1; s /= 2) {
    data = half(data, s * 2);
    if (s >= SHEET_SIDE * 4) keepCover(data, s, covered);
    out.push({ size: s, data });
  }
  return out;
}

function half(from: Uint8Array, size: number): Uint8Array<ArrayBuffer> {
  const s = size / 2;
  const out = new Uint8Array(s * s * 4);
  for (let j = 0; j < s; j++) for (let i = 0; i < s; i++) {
    const at = [0, 4, size * 4, size * 4 + 4].map((o) => (j * 2 * size + i * 2) * 4 + o);
    let a = 0;
    for (const k of at) a += from[k + 3]!;
    for (let c = 0; c < 3; c++) {
      let sum = 0;
      for (const k of at) sum += from[k + c]! * (from[k + 3]! + 1);
      out[(j * s + i) * 4 + c] = sum / (a + 4);
    }
    out[(j * s + i) * 4 + 3] = a / 4;
  } // prettier-ignore
  return out;
}

/** Makes a small level as full as the first one, tile by tile. */
function keepCover(data: Uint8Array, size: number, covered: number[]): void {
  const t = size / SHEET_SIDE;
  covered.forEach((want, k) => {
    const all: number[] = [];
    const at: number[] = [];
    for (let j = 0; j < t; j++) for (let i = 0; i < t; i++) at.push((((Math.floor(k / SHEET_SIDE) * t + j) * size + (k % SHEET_SIDE) * t + i) * 4) + 3); // prettier-ignore
    for (const i of at) all.push(data[i]!);
    all.sort((a, b) => b - a);
    const edge = Math.max(8, all[Math.min(all.length - 1, Math.floor(want * all.length))]!);
    const f = Math.min(3, 128 / edge);
    if (want < 0.98) for (const i of at) data[i] = Math.min(255, data[i]! * f);
  });
}
