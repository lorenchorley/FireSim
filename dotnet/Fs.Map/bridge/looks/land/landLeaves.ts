/**
 * The sheet of leaves for the plants of J11 [four kinds of country] that today's sheet does not have: a fern frond, long blades of
 * grass, thin twigs with small stiff leaves, wide wet blades, and a
 * metre of meadow. Computed, no picture from elsewhere. Pure.
 *
 * As in src/render/treeTextures.ts: RGB is a neutral shade that the shader multiplies with the colour of the plant, A is the leaf, rows
 * run from the bottom up, and the smaller levels keep the share of the leaf so that plants do not thin out with the distance.
 */
export const LandTile = { Frond: 0, Blades: 1, Twigs: 2, Straps: 3, Meadow: 4 } as const;
export type LandTile = (typeof LandTile)[keyof typeof LandTile];
export const LAND_TILES = 5;
const W = 128;
const H = 256;

export interface LandSheet {
  width: number;
  height: number;
  mips: { data: Uint8Array<ArrayBuffer>; width: number; height: number }[];
}

function numbers(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = Math.imul(a ^ (a >>> 15), a | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** One tile: colour and leaf for each point, the first row at the bottom. */
class Tile {
  readonly data = new Uint8Array(W * H * 4);

  /** A stroke from one point to the next, in points of the picture; later strokes lie on top. Width at both ends (half), shade 0 to 1. */
  stroke(x0: number, y0: number, x1: number, y1: number, r0: number, r1: number, shade: number, warm = 0): void {
    const r = Math.max(r0, r1) + 1;
    const dx = x1 - x0;
    const dy = y1 - y0;
    const long = dx * dx + dy * dy || 1;
    for (let y = Math.max(0, Math.floor(Math.min(y0, y1) - r)); y <= Math.min(H - 1, Math.ceil(Math.max(y0, y1) + r)); y++) {
      for (let x = Math.max(1, Math.floor(Math.min(x0, x1) - r)); x <= Math.min(W - 2, Math.ceil(Math.max(x0, x1) + r)); x++) {
        const t = Math.min(1, Math.max(0, ((x + 0.5 - x0) * dx + (y + 0.5 - y0) * dy) / long));
        const off = Math.hypot(x + 0.5 - x0 - t * dx, y + 0.5 - y0 - t * dy);
        const a = Math.min(1, Math.max(0, r0 + (r1 - r0) * t - off + 0.5));
        const o = (y * W + x) * 4;
        if (a <= 0 || (a < 0.5 && a * 255 < this.data[o + 3]!)) continue;
        const s = shade * (0.82 + 0.18 * Math.min(1, off / Math.max(r0, 0.6))) * 255;
        this.data[o] = Math.min(255, s * (0.97 + 0.08 * warm));
        this.data[o + 1] = Math.min(255, s);
        this.data[o + 2] = Math.min(255, s * (0.92 - 0.14 * warm));
        this.data[o + 3] = Math.max(this.data[o + 3]!, Math.round(a * 255));
      }
    }
  }

  /** A blade that bends: from its foot, first direction (rad from straight up), how it turns on its way, length, width. */
  blade(x: number, y: number, way: number, turn: number, long: number, wide: number, shade: number, warm = 0): void {
    const n = 14;
    for (let k = 0; k < n; k++) {
      const t = k / n;
      const a = way + turn * t * t;
      const x1 = x + (Math.sin(a) * long) / n;
      const y1 = y + (Math.cos(a) * long) / n;
      const w = (s: number): number => wide * Math.min(1, 1.25 - s) * (1 - 0.92 * Math.max(0, s - 0.35) / 0.65);
      this.stroke(x, y, x1, y1, w(t), w((k + 1) / n), shade * (0.6 + 0.4 * t), warm);
      [x, y] = [x1, y1];
    }
  }
}

function frond(t: Tile): void {
  const r = numbers(71);
  const pairs = 27;
  for (let k = 0; k < pairs; k++) {
    const s = (k + 0.5) / pairs;
    const y = 6 + s * (H - 16);
    // Widest at a third of its length, a point at its end.
    const long = 60 * Math.pow(Math.sin(Math.PI * Math.pow(s * 0.94 + 0.05, 0.62)), 0.8) + 2;
    for (const side of [-1, 1]) {
      const shade = 0.62 + 0.3 * r();
      const rise = 0.28 + 0.25 * s + 0.08 * (r() - 0.5);
      const n = Math.max(3, Math.round(long / 4.2));
      for (let q = 0; q < n; q++) {
        // Each leaflet is made of small lobes on both sides of its own rib.
        const u = (q + 0.5) / n;
        const x = W / 2 + side * u * long;
        const at = y + u * long * rise - 5 * u * u;
        const lobe = 4.6 * (1 - 0.8 * u) + 0.6;
        t.stroke(x, at, x + side * 2.2, at + lobe, 1.5, 0.7, shade * (0.85 + 0.15 * u));
        t.stroke(x, at, x + side * 2.2, at - lobe * 0.9, 1.5, 0.7, shade * (0.72 + 0.15 * u));
      }
      t.stroke(W / 2, y, W / 2 + side * long, y + long * rise - 5, 1.1, 0.5, shade * 1.08);
    }
  }
  t.stroke(W / 2, 0, W / 2, H - 8, 2.2, 0.7, 0.55, 0.8);
}

function blades(t: Tile): void {
  const r = numbers(72);
  for (let k = 0; k < 74; k++) {
    const foot = (r() - 0.5) * 34;
    const way = foot / 95 + (r() - 0.5) * 0.36;
    const old = r() < 0.35 ? 0.9 : 0.15;
    t.blade(W / 2 + foot, 0, way, way * 1.6 + (r() - 0.5) * 0.5, (0.45 + 0.52 * r()) * H, 1.25 + 0.75 * r(), 0.55 + 0.45 * r(), old);
  }
  // Stalks with seeds stand out at the top.
  for (let k = 0; k < 7; k++) {
    const way = (r() - 0.5) * 0.42;
    const long = (0.8 + 0.16 * r()) * H;
    const x = W / 2 + (r() - 0.5) * 22;
    t.stroke(x, 0, x + Math.sin(way) * long, Math.cos(way) * long, 0.8, 0.6, 0.85, 1);
    for (let q = 0; q < 7; q++) {
      const s = 0.84 + q * 0.024;
      t.stroke(x + Math.sin(way) * long * s, Math.cos(way) * long * s, x + Math.sin(way) * long * s + (q % 2 ? 4 : -4), Math.cos(way) * long * s + 6, 1.3, 0.6, 0.9, 1);
    }
  }
}

function twigs(t: Tile): void {
  const r = numbers(73);
  for (let k = 0; k < 15; k++) {
    let x = W / 2 + (r() - 0.5) * 20;
    let y = 0;
    const way = (k / 14 - 0.5) * 1.15 + (r() - 0.5) * 0.2;
    const long = (0.55 + 0.4 * r()) * H;
    const n = 30;
    const shade = 0.6 + 0.4 * r();
    for (let q = 0; q < n; q++) {
      const s = q / n;
      const a = way * (0.55 + 0.6 * s) + 0.22 * Math.sin(q * 0.7 + k);
      const x1 = x + (Math.sin(a) * long) / n;
      const y1 = y + (Math.cos(a) * long) / n;
      if (s > 0.22) {
        for (const side of [-1, 1]) {
          const b = a + side * (0.75 + 0.3 * r());
          const l = 6 + 5 * r();
          t.stroke(x, y, x + Math.sin(b) * l, y + Math.cos(b) * l, 1.7, 0.6, shade * (0.7 + 0.3 * s));
        }
      }
      t.stroke(x, y, x1, y1, 1.5 - s, 1.4 - s, 0.42, 0.9);
      [x, y] = [x1, y1];
    }
  }
}

function straps(t: Tile): void {
  const r = numbers(74);
  for (let k = 0; k < 24; k++) {
    const foot = (r() - 0.5) * 26;
    const way = foot / 60 + (r() - 0.5) * 0.3;
    t.blade(W / 2 + foot, 0, way, way * 2.6 + (r() - 0.5) * 0.7, (0.6 + 0.42 * r()) * H, 3.2 + 2.2 * r(), 0.5 + 0.5 * r());
  }
}

/** One metre of meadow, seen from the side: this tile is three times as wide as it is high in the picture, so its blades are thin and steep here. */
function meadow(t: Tile): void {
  const r = numbers(75);
  for (let k = 0; k < 95; k++) {
    const x = W * (0.06 + 0.88 * r());
    const edge = Math.min(1, 7 * Math.min(x / W, 1 - x / W)); // lower at both ends: pieces beside each other have no steps
    const long = (0.22 + 0.74 * r()) * H * (0.45 + 0.55 * edge);
    const way = (r() - 0.5) * 0.12;
    const shade = 0.6 + 0.4 * r();
    const x1 = x + Math.sin(way) * long * 0.6;
    t.stroke(x, 0, x1, long * 0.6, 1.0, 0.8, shade * 0.88, r());
    t.stroke(x1, long * 0.6, x1 + Math.sin(way * 2.2) * long * 0.4, long, 0.8, 0.5, shade, r());
  }
}

const PAINT = [frond, blades, twigs, straps, meadow];

/** Half the size; each tile keeps the share of points that are leaf. */
function smaller(from: LandSheet['mips'][number], share: readonly number[]): LandSheet['mips'][number] {
  const width = from.width / 2;
  const height = from.height / 2;
  const data = new Uint8Array(width * height * 4);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const sum = [0, 0, 0, 0];
      for (const o of [0, 4, from.width * 4, from.width * 4 + 4]) {
        const p = (2 * y * from.width + 2 * x) * 4 + o;
        const a = from.data[p + 3]! + 0.01;
        for (let c = 0; c < 3; c++) sum[c]! += from.data[p + c]! * a;
        sum[3]! += a;
      }
      const o = (y * width + x) * 4;
      for (let c = 0; c < 3; c++) data[o + c] = sum[c]! / sum[3]!;
      data[o + 3] = sum[3]! / 4;
    }
  }
  const wide = width / LAND_TILES;
  share.forEach((want, k) => {
    const alphas: number[] = [];
    for (let y = 0; y < height; y++) for (let x = 0; x < wide; x++) alphas.push(data[(y * width + k * wide + x) * 4 + 3]!);
    alphas.sort((a, b) => b - a);
    const at = Math.max(1, alphas[Math.min(alphas.length - 1, Math.round(want * alphas.length))]!);
    for (let y = 0; y < height; y++) for (let x = 0; x < wide; x++) data[(y * width + k * wide + x) * 4 + 3] = Math.min(255, (data[(y * width + k * wide + x) * 4 + 3]! * 128) / at);
  });
  return { data, width, height };
}

/** The sheet, one tile for each step of the generator, so that no frame waits for all of it. */
export function* landLeaves(): Generator<void, LandSheet> {
  const width = W * LAND_TILES;
  const data = new Uint8Array(width * H * 4);
  const share: number[] = [];
  for (const [k, paint] of PAINT.entries()) {
    const tile = new Tile();
    paint(tile);
    let leaf = 0;
    for (let y = 0; y < H; y++) data.set(tile.data.subarray(y * W * 4, (y + 1) * W * 4), (y * width + k * W) * 4);
    for (let i = 3; i < tile.data.length; i += 4) if (tile.data[i]! > 127) leaf++;
    share.push(leaf / (W * H));
    yield;
  }
  const mips: LandSheet['mips'] = [{ data, width, height: H }];
  // Down to tiles two points wide; below that a plant is far too small to have leaves.
  while (mips[mips.length - 1]!.width > LAND_TILES * 2) {
    mips.push(smaller(mips[mips.length - 1]!, share));
    yield;
  }
  return { width, height: H, mips };
}
