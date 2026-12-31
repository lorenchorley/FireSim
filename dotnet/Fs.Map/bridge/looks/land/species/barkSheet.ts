/**
 * Pictures of bark, computed by this program, one for each kind of bark. Pure: plain bytes, the same each time.
 *
 * One picture is about 1 m round the trunk and 2 m up, and it repeats in both directions without a seam.
 * Red: from the first to the second colour of the bark. Green: high (ridge) or low (crack). Blue: marks (scribbles, resin, lichen, scars).
 * Alpha: large slow noise, used for the uneven border between rough and smooth bark and for soot.
 */
import { numbers } from './plantBuilder';

export const Bark = {
  /** Long loose fibres in strands. */
  Stringy: 0,
  /** Short fine fibres. */
  Fine: 1,
  /** Hard ridges with deep furrows. */
  Iron: 2,
  /** Small scales in squares. */
  Scale: 3,
  /** Smooth, with patches. */
  Smooth: 4,
  /** Smooth, with flakes and small hollows. */
  Dimple: 5,
  /** Smooth, with the zigzag lines of moth larvae. */
  Scribble: 6,
  /** Close narrow furrows. */
  Furrow: 7,
  /** Short blocks of cork. */
  Cork: 8,
  /** Warts and knobs. */
  Knob: 9,
  /** Matted fibre with the feet of old stalks. */
  Fibre: 10,
  /** Packed feet of old leaves. */
  Packed: 11,
  /** Thin smooth bark with rings and pale lichen. */
  Ringed: 12,
  /** Smooth, with long streaks and patches of several colours. */
  Streaked: 13,
} as const;
export type Bark = (typeof Bark)[keyof typeof Bark];
export const BARK_COUNT = 14;

const T = new Float32Array(65536);
{
  const r = numbers(4711);
  for (let i = 0; i < T.length; i++) T[i] = r();
}
/** Noise that repeats after px, py. */
function noise(x: number, y: number, px: number, py: number, seed: number): number {
  const xi = Math.floor(x);
  const yi = Math.floor(y);
  const fx = x - xi;
  const fy = y - yi;
  const u = fx * fx * (3 - 2 * fx);
  const v = fy * fy * (3 - 2 * fy);
  const x0 = ((xi % px) + px) % px;
  const x1 = (x0 + 1) % px;
  const y0 = ((yi % py) + py) % py;
  const y1 = (y0 + 1) % py;
  const at = (i: number, j: number): number => T[(Math.imul(i, 7919) + Math.imul(j, 104729) + Math.imul(seed, 1299709)) & 65535]!;
  return (at(x0, y0) * (1 - u) + at(x1, y0) * u) * (1 - v) + (at(x0, y1) * (1 - u) + at(x1, y1) * u) * v;
}
const n2 = (u: number, v: number, px: number, py: number, s: number): number => 0.65 * noise(u * px, v * py, px, py, s) + 0.35 * noise(u * px * 2, v * py * 2, px * 2, py * 2, s + 1);
const step = (a: number, b: number, x: number): number => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};

/** Cells: distance to the border (0 at the border) and a number of the cell. */
function cells(u: number, v: number, px: number, py: number, free: number, seed: number, out: [number, number]): void {
  const x = u * px;
  const y = v * py;
  const xi = Math.floor(x);
  const yi = Math.floor(y);
  let [d1, d2, id] = [9, 9, 0];
  for (let j = -1; j <= 1; j++) for (let i = -1; i <= 1; i++) {
    const cx = (((xi + i) % px) + px) % px;
    const cy = (((yi + j) % py) + py) % py;
    const h = (Math.imul(cx, 7919) + Math.imul(cy, 104729) + Math.imul(seed, 1299709)) & 65535;
    const dx = xi + i + 0.5 + (T[h]! - 0.5) * free + (cy % 2) * 0.5 - x;
    const dy = yi + j + 0.5 + (T[(h + 977) & 65535]! - 0.5) * free - y;
    const d = Math.max(Math.abs(dx), Math.abs(dy)) * 0.6 + Math.hypot(dx, dy) * 0.4;
    if (d < d1) [d2, d1, id] = [d1, d, T[(h + 3331) & 65535]!];
    else if (d < d2) d2 = d;
  } // prettier-ignore
  out[0] = d2 - d1;
  out[1] = id;
}

const TAU = Math.PI * 2;
type Texel = [colour: number, high: number, mark: number];
const cell: [number, number] = [0, 0];

/** Strands that split and join: ridges of a noise that is stretched along the trunk and pushed sideways. */
function strands(u: number, v: number, across: number, along: number, push: number, seed: number): number {
  const w = u + push * (n2(u, v, 5, 7, seed + 9) - 0.5);
  return 1 - Math.abs(2 * noise(w * across, v * along, across, along, seed) - 1);
}

/** Long cracks: thin dark lines that run up the trunk, join and part. 0 in the crack, 1 on the plate between them. */
function cracks(u: number, v: number, across: number, along: number, push: number, seed: number, wide: number): number {
  const w = u + push * (n2(u, v, 4, 6, seed + 9) - 0.5);
  return step(0.02, wide, Math.abs(2 * noise(w * across, v * along, across, along, seed) - 1));
}

const PAINT: Record<Bark, (u: number, v: number) => Texel> = {
  [Bark.Stringy]: (u, v) => {
    const a = cracks(u, v, 19, 3, 0.12, 1, 0.34);
    const b = strands(u, v, 42, 5, 0.1, 2);
    const f = noise(u * 150 + 6 * noise(u * 8, v * 9, 8, 9, 3), v * 11, 150, 11, 4);
    const h = (0.12 + 0.88 * a) * (0.42 + 0.36 * b + 0.22 * f);
    // Red-brown only down in the cracks; the outside is grey.
    return [step(0.34, 0.08, h) * 0.9 + 0.08 * f, h, 0];
  },
  [Bark.Fine]: (u, v) => {
    const a = strands(u, v, 19, 7, 0.1, 11);
    const b = strands(u, v, 52, 16, 0.1, 12);
    const f = noise(u * 170, v * 34, 170, 34, 13);
    const h = 0.36 * step(0.05, 0.6, a) + 0.36 * b + 0.28 * f;
    return [0.55 * n2(u, v, 5, 9, 14) + 0.35 * (1 - h), 0.25 + 0.75 * h, 0];
  },
  [Bark.Iron]: (u, v) => {
    const a = cracks(u, v, 14, 2, 0.1, 21, 0.42);
    const b = cracks(u, v, 26, 4, 0.1, 25, 0.3);
    const f = n2(u, v, 34, 24, 22);
    const h = a * (0.46 + 0.32 * b + 0.22 * f) + 0.04 * noise(u * 90, v * 30, 90, 30, 23);
    return [0.75 * step(0.35, 0.95, h) * f + 0.25 * f, h, step(0.86, 0.93, n2(u, v, 7, 5, 24)) * (1 - h)];
  },
  [Bark.Scale]: (u, v) => {
    // Plates that are not equal: the lines between them are pushed far, some plates are split again, some have come off.
    const x = u + 0.07 * (n2(u, v, 7, 11, 31) - 0.5) + 0.03 * (n2(u, v, 24, 30, 37) - 0.5);
    const y = v + 0.05 * (n2(u, v, 9, 9, 32) - 0.5) + 0.02 * (n2(u, v, 30, 30, 38) - 0.5);
    cells(x, y, 17, 21, 0.98, 33, cell);
    const [gap, id] = cell;
    cells(x, y, 41, 46, 0.98, 39, cell);
    const small = step(0, 0.16, cell[0]) * (0.75 + 0.25 * cell[1]);
    const h = (0.25 + 0.75 * step(0.01, 0.11 + 0.1 * id, gap)) * (0.4 + 0.3 * id + 0.3 * small) * (0.8 + 0.25 * noise(u * 90, v * 40, 90, 40, 34));
    // Resin runs down from a few places.
    const run = step(0.7, 0.75, 0.84 * noise(u * 11 + 0.6 * noise(u * 30, v * 24, 30, 24, 40), v * 2, 11, 2, 35) + 0.16 * noise(u * 34, v * 5, 34, 5, 36));
    return [0.4 * id + 0.25 * small + 0.3 * n2(u, v, 5, 6, 41), h, run];
  },
  [Bark.Smooth]: (u, v) => {
    const p = n2(u, v, 3, 4, 41);
    const q = n2(u, v, 7, 5, 42);
    const edge = step(0.5, 0.53, p * 0.6 + q * 0.4);
    return [0.75 * edge + 0.25 * n2(u, v, 9, 3, 43), 0.8 + 0.1 * noise(u * 40, v * 24, 40, 24, 44) + 0.05 * edge, step(0.63, 0.67, n2(u, v, 4, 3, 45))];
  },
  [Bark.Dimple]: (u, v) => {
    const p = n2(u, v, 4, 5, 51);
    const flake = step(0.47, 0.5, p);
    cells(u, v, 12, 24, 0.95, 52, cell);
    const pit = cell[1] > 0.6 ? step(0.45, 0.8, cell[0]) : 0;
    return [0.8 * flake + 0.2 * n2(u, v, 9, 9, 53), 0.86 + 0.1 * flake - 0.32 * pit + 0.05 * noise(u * 50, v * 60, 50, 60, 54), step(0.62, 0.74, n2(u, v, 9, 3, 55))];
  },
  [Bark.Scribble]: (u, v) => {
    const p = 0.7 * n2(u, v, 3, 3, 61) + 0.3 * n2(u, v, 8, 6, 64);
    // Old bark goes in patches with a clear edge.
    return [0.85 * step(0.5, 0.525, p) + 0.15 * n2(u, v, 9, 4, 62), 0.85 + 0.08 * noise(u * 40, v * 24, 40, 24, 63), 0];
  },
  [Bark.Furrow]: (u, v) => {
    const a = cracks(u, v, 27, 4, 0.08, 71, 0.45);
    const f = noise(u * 110, v * 16, 110, 16, 72);
    const h = a * (0.72 + 0.28 * f) + 0.06 * f;
    return [0.5 * step(0.3, 0.9, h) + 0.5 * n2(u, v, 12, 10, 73), h, 0];
  },
  [Bark.Cork]: (u, v) => {
    const a = strands(u, v, 15, 5, 0.08, 81);
    const cross = strands(v, u, 22, 5, 0.08, 82);
    const h = step(0.1, 0.55, a) * (0.55 + 0.45 * step(0.05, 0.4, cross)) + 0.12 * noise(u * 90, v * 90, 90, 90, 83);
    return [0.6 * (1 - h) + 0.4 * n2(u, v, 8, 12, 84), h, 0];
  },
  [Bark.Knob]: (u, v) => {
    cells(u + 0.02 * (n2(u, v, 9, 9, 91) - 0.5), v, 10, 21, 0.8, 92, cell);
    const h = step(0, 0.55, cell[0]) * (0.7 + 0.3 * cell[1]) + 0.12 * noise(u * 80, v * 90, 80, 90, 93);
    return [0.5 * cell[1] + 0.5 * (1 - h), h, 0];
  },
  [Bark.Fibre]: (u, v) => {
    cells(u, v, 9, 14, 0.4, 101, cell);
    const f = noise(u * 100 + 9 * noise(u * 9, v * 9, 9, 9, 102), v * 60, 100, 60, 103);
    const h = 0.5 * step(0, 0.5, cell[0]) + 0.5 * f;
    return [0.6 * f + 0.4 * cell[1], h, 0];
  },
  [Bark.Packed]: (u, v) => {
    cells(u, v, 22, 80, 0.35, 111, cell);
    const h = step(0.02, 0.4, cell[0]) * (0.55 + 0.45 * cell[1]);
    return [0.5 * cell[1] + 0.4 * n2(u, v, 5, 9, 112), h, 0];
  },
  [Bark.Streaked]: (u, v) => {
    const w = u + 0.09 * (n2(u, v, 3, 4, 131) - 0.5);
    const a = n2(w, v, 9, 2, 132);
    const b = n2(w, v, 13, 3, 133);
    return [0.85 * step(0.44, 0.6, a) + 0.15 * n2(u, v, 20, 6, 134), 0.8 + 0.14 * noise(w * 30, v * 5, 30, 5, 135), step(0.56, 0.68, b)];
  },
  [Bark.Ringed]: (u, v) => {
    // Raised rings, not at the same distance; they do not all go round.
    const y = v * 18 + 0.6 * (n2(u, v, 3, 5, 121) - 0.5) + 0.35 * Math.sin(TAU * v * 3);
    const d = Math.abs(y - Math.round(y));
    const ring = step(0.17, 0.03, d) * step(0.3, 0.55, n2(u, v, 4, 18, 125));
    // Lichen in large blotches with soft sides.
    const patch = step(0.46, 0.72, 0.85 * n2(u, v, 3, 4, 122) + 0.15 * noise(u * 24, v * 30, 24, 30, 126));
    return [0.55 * ring + 0.45 * n2(u, v, 4, 7, 123), 0.8 - 0.3 * ring + 0.08 * noise(u * 60, v * 60, 60, 60, 124), patch * (1 - 0.6 * ring)];
  },
};

/** The lines of the scribbly gum: a grub goes to and fro, each time a little farther on, and its line gets longer and thicker as it grows. */
function scribbles(data: Uint8Array, w: number, h: number): void {
  const r = numbers(77);
  const dot = (x: number, y: number, size: number): void => {
    const rx = (size * w) / 1;
    const ry = (size * h) / 2;
    for (let j = Math.floor(y * h - ry); j <= y * h + ry; j++) for (let i = Math.floor(x * w - rx); i <= x * w + rx; i++) {
      const d = Math.hypot((i + 0.5 - x * w) / rx, (j + 0.5 - y * h) / ry);
      const o = ((((j % h) + h) % h) * w + (((i % w) + w) % w)) * 4 + 2;
      data[o] = Math.max(data[o]!, 255 * Math.min(1, Math.max(0, (1 - d) * 2.5)));
    } // prettier-ignore
  };
  // Two groups and a few alone: large parts of the trunk have none.
  const homes = [[0.25, 0.16], [0.4, 0.27], [0.12, 0.34], [0.7, 0.56], [0.9, 0.66], [0.55, 0.72], [0.1, 0.88], [0.82, 0.06]] as const;
  for (const [hx, hy] of homes) {
    // x and y in metres here: the picture is 1 m wide and 2 m high.
    let x = hx + 0.06 * (r() - 0.5);
    let y = (hy + 0.05 * (r() - 0.5)) * 2;
    let way = r() * 6.28;
    const turns = 13 + Math.floor(r() * 13);
    for (let k = 0; k < turns; k++) {
      const grown = (k + 1) / turns;
      const wide = 0.025 + 0.095 * grown;
      way += (r() - 0.5) * 0.3;
      const on = 0.013 + 0.012 * grown;
      const side = k % 2 ? 1 : -1;
      const [cx, cy] = [Math.cos(way), Math.sin(way)];
      const steps = 30;
      for (let s = 0; s < steps; s++) {
        // One stroke across, with a small shake, while the line moves on.
        const go = (side * wide) / steps;
        const shake = 0.0022 * Math.sin(s * 1.1 + k * 2);
        x += -cy * go + cx * (on / steps + shake * 0.4);
        y += cx * go + cy * (on / steps + shake * 0.4);
        dot(x, y / 2, 0.0036 + 0.0034 * grown);
      }
    }
  }
}

/** One kind of bark, RGBA, `w` pixels round and `h` up. */
export function barkPicture(kind: Bark, w = 256, h = 512): Uint8Array {
  const data = new Uint8Array(w * h * 4);
  for (const _ of barkSteps(kind, data, w, h)) void _;
  return data;
}

/** The same in pieces of eight rows, written into `data`. */
export function* barkSteps(kind: Bark, data: Uint8Array, w = 256, h = 512): Generator<void, void> {
  const paint = PAINT[kind];
  for (let j = 0; j < h; j++) {
    if (j % 8 === 7) yield;
    for (let i = 0; i < w; i++) {
    const u = (i + 0.5) / w;
    const v = (j + 0.5) / h;
    const [colour, high, mark] = paint(u, v);
    const o = (j * w + i) * 4;
    data[o] = 255 * Math.min(1, Math.max(0, colour));
    data[o + 1] = 255 * Math.min(1, Math.max(0, high));
    data[o + 2] = 255 * mark;
    data[o + 3] = 255 * n2(u, v, 3, 2, 200);
    }
  } // prettier-ignore
  if (kind === Bark.Scribble) scribbles(data, w, h);
}
