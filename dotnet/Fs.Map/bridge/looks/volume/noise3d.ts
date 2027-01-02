/**
 * The noise of flames and smoke as a small 3-D picture that repeats without a seam. Made once on the processor, a few
 * milliseconds at a time, so that the shader only reads it: computing noise in the shader made it slow to prepare on Windows.
 *   red    three octaves of smooth noise (folds of the flames)
 *   green  billows: round shapes, like a cloud
 *   blue, alpha  broad noise, to bend the two others
 */
const FADE = (t: number): number => t * t * t * (t * (t * 6 - 15) + 10);

/** A small generator with a fixed start: the same noise on every computer. */
function random(seed: number): () => number {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = s;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Smooth noise with `cells` cells along each side of the unit cube, repeating. About -1 to 1. */
export function smoothNoise(cells: number, seed: number): (x: number, y: number, z: number) => number {
  const r = random(seed);
  const n = cells * cells * cells;
  const g = new Float32Array(n * 3);
  for (let k = 0; k < n; k++) {
    const z = r() * 2 - 1;
    const a = r() * Math.PI * 2;
    const s = Math.sqrt(1 - z * z);
    g[k * 3] = s * Math.cos(a);
    g[k * 3 + 1] = s * Math.sin(a);
    g[k * 3 + 2] = z;
  }
  const dot = (i: number, j: number, k: number, x: number, y: number, z: number): number => {
    const o = ((k % cells) * cells * cells + (j % cells) * cells + (i % cells)) * 3;
    return g[o]! * x + g[o + 1]! * y + g[o + 2]! * z;
  };
  return (px, py, pz) => {
    const x = px * cells;
    const y = py * cells;
    const z = pz * cells;
    const i = Math.floor(x);
    const j = Math.floor(y);
    const k = Math.floor(z);
    const a = x - i;
    const b = y - j;
    const c = z - k;
    const u = FADE(a);
    const v = FADE(b);
    const w = FADE(c);
    const x00 = dot(i, j, k, a, b, c) * (1 - u) + dot(i + 1, j, k, a - 1, b, c) * u;
    const x10 = dot(i, j + 1, k, a, b - 1, c) * (1 - u) + dot(i + 1, j + 1, k, a - 1, b - 1, c) * u;
    const x01 = dot(i, j, k + 1, a, b, c - 1) * (1 - u) + dot(i + 1, j, k + 1, a - 1, b, c - 1) * u;
    const x11 = dot(i, j + 1, k + 1, a, b - 1, c - 1) * (1 - u) + dot(i + 1, j + 1, k + 1, a - 1, b - 1, c - 1) * u;
    return ((x00 * (1 - v) + x10 * v) * (1 - w) + (x01 * (1 - v) + x11 * v) * w) * 1.55;
  };
}

/** Distance to the nearest of one random point per cell, repeating: 0 at a point, about 1 far from all. */
export function cellNoise(cells: number, seed: number): (x: number, y: number, z: number) => number {
  const r = random(seed);
  const p = Float32Array.from({ length: cells * cells * cells * 3 }, () => r());
  return (px, py, pz) => {
    const x = px * cells;
    const y = py * cells;
    const z = pz * cells;
    const i = Math.floor(x);
    const j = Math.floor(y);
    const k = Math.floor(z);
    let best = 9;
    for (let c = k - 1; c <= k + 1; c++)
      for (let b = j - 1; b <= j + 1; b++)
        for (let a = i - 1; a <= i + 1; a++) {
          const o = (((c + cells) % cells) * cells * cells + ((b + cells) % cells) * cells + ((a + cells) % cells)) * 3;
          const dx = a + p[o]! - x;
          const dy = b + p[o + 1]! - y;
          const dz = c + p[o + 2]! - z;
          const d = dx * dx + dy * dy + dz * dz;
          if (d < best) best = d;
        }
    return Math.min(1, Math.sqrt(best));
  };
}

const byte = (v: number): number => Math.max(0, Math.min(255, Math.round(v * 255)));

/** Fills the picture slice by slice: call `step` until it says true. */
export class NoiseMaker {
  readonly data: Uint8Array<ArrayBuffer>;
  private slice = 0;
  private readonly a = [smoothNoise(8, 11), smoothNoise(16, 12), smoothNoise(32, 13)] as const;
  private readonly b = [cellNoise(5, 21), cellNoise(10, 22), cellNoise(20, 23)] as const;
  private readonly c = smoothNoise(4, 31);
  private readonly d = smoothNoise(4, 32);

  constructor(readonly size = 64) {
    this.data = new Uint8Array(size * size * size * 4);
  }

  step(budgetMs: number, now: () => number = () => performance.now()): boolean {
    const t0 = now();
    const n = this.size;
    while (this.slice < n) {
      const z = (this.slice + 0.5) / n;
      let o = this.slice * n * n * 4;
      for (let j = 0; j < n; j++) {
        const y = (j + 0.5) / n;
        for (let i = 0; i < n; i++, o += 4) {
          const x = (i + 0.5) / n;
          this.data[o] = byte(0.5 + 0.5 * (0.6 * this.a[0](x, y, z) + 0.3 * this.a[1](x, y, z) + 0.15 * this.a[2](x, y, z)));
          this.data[o + 1] = byte(1.18 - (0.62 * this.b[0](x, y, z) + 0.28 * this.b[1](x, y, z) + 0.14 * this.b[2](x, y, z)) * 1.35);
          this.data[o + 2] = byte(0.5 + 0.5 * this.c(x, y, z));
          this.data[o + 3] = byte(0.5 + 0.5 * this.d(x, y, z));
        }
      }
      this.slice++;
      if (now() - t0 >= budgetMs) break;
    }
    return this.slice >= n;
  }
}
