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

const PAINT: Record<Bark, (u: number, v: number) => Texel> = {
  [Bark.Stringy]: (u, v) => {
    const a = strands(u, v, 11, 3, 0.16, 1);
    const b = strands(u, v, 34, 6, 0.12, 2);
    const f = noise(u * 150 + 6 * noise(u * 8, v * 9, 8, 9, 3), v * 14, 150, 14, 4);
    const h = 0.45 * step(0.1, 0.75, a) + 0.33 * b + 0.22 * f;
    return [step(0.62, 0.2, h) * 0.75 + 0.2 * f, h, 0];
  },
  [Bark.Fine]: (u, v) => {
    const a = strands(u, v, 19, 7, 0.1, 11);
    const b = strands(u, v, 52, 16, 0.1, 12);
    const f = noise(u * 170, v * 34, 170, 34, 13);
    const h = 0.36 * step(0.05, 0.6, a) + 0.36 * b + 0.28 * f;
    return [0.55 * n2(u, v, 5, 9, 14) + 0.35 * (1 - h), 0.25 + 0.75 * h, 0];
  },
  [Bark.Iron]: (u, v) => {
    const a = strands(u, v, 9, 3, 0.2, 21);
    const f = n2(u, v, 34, 30, 22);
    const h = step(0.16, 0.62, a) * (0.8 + 0.2 * f) + 0.1 * noise(u * 90, v * 40, 90, 40, 23);
    return [step(0.55, 0.05, h) * 0.6 + 0.35 * f, h, step(0.86, 0.93, n2(u, v, 7, 5, 24)) * (1 - h)];
  },
  [Bark.Scale]: (u, v) => {
    const x = u + 0.012 * (n2(u, v, 20, 30, 31) - 0.5);
    cells(x, v + 0.01 * (n2(u, v, 24, 24, 32) - 0.5), 17, 26, 0.55, 33, cell);
    const h = step(0.03, 0.26, cell[0]) * (0.62 + 0.38 * cell[1]) + 0.14 * noise(u * 90, v * 90, 90, 90, 34);
    return [0.75 * cell[1] * step(0.02, 0.2, cell[0]) + 0.2 * n2(u, v, 4, 5, 36), h, step(0.72, 0.8, n2(u, v, 5, 3, 35))];
  },
  [Bark.Smooth]: (u, v) => {
    const p = n2(u, v, 3, 4, 41);
    const q = n2(u, v, 7, 5, 42);
    const edge = step(0.5, 0.53, p * 0.6 + q * 0.4);
    return [0.75 * edge + 0.25 * n2(u, v, 9, 3, 43), 0.8 + 0.1 * noise(u * 40, v * 24, 40, 24, 44) + 0.05 * edge, step(0.63, 0.67, n2(u, v, 4, 3, 45))];
  },
  [Bark.Dimple]: (u, v) => {
    const p = n2(u, v, 4, 5, 51);
    const flake = step(0.55, 0.58, p);
    cells(u, v, 12, 24, 0.95, 52, cell);
    const pit = cell[1] > 0.6 ? step(0.45, 0.8, cell[0]) : 0;
    return [0.8 * flake + 0.2 * n2(u, v, 9, 9, 53), 0.86 + 0.1 * flake - 0.32 * pit + 0.05 * noise(u * 50, v * 60, 50, 60, 54), step(0.62, 0.74, n2(u, v, 9, 3, 55))];
  },
  [Bark.Scribble]: (u, v) => {
    const p = n2(u, v, 3, 3, 61);
    return [0.8 * step(0.46, 0.56, p) + 0.2 * n2(u, v, 9, 4, 62), 0.85 + 0.08 * noise(u * 40, v * 24, 40, 24, 63), 0];
  },
  [Bark.Furrow]: (u, v) => {
    const a = strands(u, v, 17, 4, 0.1, 71);
    const h = step(0.12, 0.7, a) * 0.8 + 0.2 * noise(u * 110, v * 20, 110, 20, 72);
    return [0.7 * (1 - h) + 0.3 * n2(u, v, 6, 6, 73), h, 0];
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
    // Fine raised rings, not at the same distance; they do not all go round.
    const y = v * 24 + 0.5 * (n2(u, v, 3, 5, 121) - 0.5) + 0.35 * Math.sin(TAU * v * 3);
    const d = Math.abs(y - Math.round(y));
    const ring = step(0.17, 0.03, d) * step(0.28, 0.42, n2(u, v, 3, 24, 125));
    const patch = step(0.54, 0.6, 0.75 * n2(u, v, 6, 9, 122) + 0.25 * noise(u * 40, v * 50, 40, 50, 126));
    return [0.75 * ring + 0.45 * n2(u, v, 5, 9, 123), 0.78 - 0.42 * ring + 0.1 * noise(u * 60, v * 60, 60, 60, 124), patch * (1 - 0.6 * ring)];
  },
};

/** The lines of the scribbly gum: a grub goes one way, turns round and comes back beside its own line. */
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
  for (let k = 0; k < 17; k++) {
    let x = r();
    let y = r();
    let a = r() * 6.28;
    const zig = 0.05 + 0.05 * r();
    const legs = 7 + Math.floor(r() * 8);
    for (let leg = 0; leg < legs; leg++) {
      // Longer in the middle, and the line gets thicker as the grub grows.
      const long = zig * (0.5 + Math.sin((Math.PI * (leg + 0.5)) / legs));
      const dir = a + (leg % 2 ? Math.PI - 0.42 : 0);
      const wave = r() * 6;
      const steps = 34;
      for (let s = 0; s < steps; s++) {
        const b = dir + 0.7 * Math.sin(wave + s * 0.28);
        x += (Math.cos(b) * long) / steps;
        y += (Math.sin(b) * long) / steps / 2;
        dot(x, y, 0.0036 + 0.0034 * (leg / legs));
      }
      a += (r() - 0.5) * 0.35;
    }
  }
}

/** One kind of bark, RGBA, `w` pixels round and `h` up. */
export function barkPicture(kind: Bark, w = 256, h = 512): Uint8Array {
  const data = new Uint8Array(w * h * 4);
  const paint = PAINT[kind];
  for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) {
    const u = (i + 0.5) / w;
    const v = (j + 0.5) / h;
    const [colour, high, mark] = paint(u, v);
    const o = (j * w + i) * 4;
    data[o] = 255 * Math.min(1, Math.max(0, colour));
    data[o + 1] = 255 * Math.min(1, Math.max(0, high));
    data[o + 2] = 255 * mark;
    data[o + 3] = 255 * n2(u, v, 3, 2, 200);
  } // prettier-ignore
  if (kind === Bark.Scribble) scribbles(data, w, h);
  return data;
}
