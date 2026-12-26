/** The things that are not plants: a piece of sandstone ground, a person of 1.8 m, a height scale. Pure. Colours are linear. */
export interface Solid {
  pos: number[];
  nor: number[];
  /** Colour, and what it is: 0 plain, 1 top of the ground, 2 side of the sandstone. */
  col: number[];
  idx: number[];
}
type V = [number, number, number];
const none = (): Solid => ({ pos: [], nor: [], col: [], idx: [] });

function wave(x: number, z: number, seed: number): number {
  return 0.5 * Math.sin(x * 1.3 + seed) * Math.cos(z * 1.1 + seed * 2) + 0.3 * Math.sin(x * 2.7 + z * 1.9 + seed * 3) + 0.2 * Math.cos(z * 3.7 - x * 2.2 + seed);
}

/** How high the land of the forest pieces is at a place (m). */
export const landHigh = (x: number, z: number, radius: number, seed: number): number => wave((x / radius) * 2.2, (z / radius) * 2.2, seed) * radius * 0.035;

export function groundMesh(radius: number, seed: number, kind: 'slab' | 'land'): Solid {
  const m = none();
  const N = 72;
  const rings = kind === 'land' ? 26 : 9;
  const deep = Math.min(1.1, radius * 0.16);
  const edge = (a: number): number => (kind === 'land' ? 1 : 0.88 + 0.07 * Math.sin(a * 3 + seed) + 0.04 * Math.sin(a * 7 + seed * 2) + 0.02 * Math.sin(a * 17));
  const rows: V[][] = [];
  for (let i = 0; i <= rings; i++) {
    const t = i / rings;
    rows.push(Array.from({ length: N + 1 }, (_, k): V => {
      const a = ((k % N) / N) * Math.PI * 2;
      const r = radius * t * (1 + (edge(a) - 1) * t);
      const [x, z] = [Math.cos(a) * r, Math.sin(a) * r];
      return [x, kind === 'land' ? landHigh(x, z, radius, seed) : Math.min(1, t * 1.6) * wave(x, z, seed) * 0.03 * Math.min(1, radius / 4) - 0.004 * radius * t * t * t, z];
    })); // prettier-ignore
  }
  const put = (list: V[][], what: number): void => {
    const base = m.pos.length / 3;
    list.forEach((row, i) => row.forEach((p, k) => {
      const a = list[Math.max(0, i - 1)]![k]!;
      const b = list[Math.min(list.length - 1, i + 1)]![k]!;
      const c = row[(k + 1) % N]!;
      const d = row[(k + N - 1) % N]!;
      const u = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
      const v = [c[0] - d[0], c[1] - d[1], c[2] - d[2]];
      let n = [v[1]! * u[2]! - v[2]! * u[1]!, v[2]! * u[0]! - v[0]! * u[2]!, v[0]! * u[1]! - v[1]! * u[0]!];
      const l = Math.hypot(...n);
      n = l < 1e-9 ? [0, 1, 0] : n.map((x) => x / l);
      m.pos.push(...p);
      m.nor.push(...n);
      m.col.push(0.4, 0.3, 0.2, what);
    })); // prettier-ignore
    for (let i = 0; i + 1 < list.length; i++) for (let k = 0; k < N; k++) {
      const q = base + i * (N + 1) + k;
      m.idx.push(q, q + 1, q + N + 1, q + 1, q + N + 2, q + N + 1);
    } // prettier-ignore
  };
  put(rows, 1);
  if (kind === 'slab') {
    // Beds of stone: each one a little farther in or out.
    const rim = rows[rings]!;
    put(Array.from({ length: 9 }, (_, i) => rim.map((p, k): V => {
      const a = ((k % N) / N) * Math.PI * 2;
      const f = 1 + (i === 0 ? 0 : 0.012 * Math.sin(Math.floor(i / 2) * 2.4 + a * 2) - 0.02 * i + 0.012 * Math.sin(a * 11 + i * 1.7));
      return [p[0] * f, p[1] - (deep * i) / 8, p[2] * f];
    })), 2); // prettier-ignore
  }
  return m;
}

function tube(m: Solid, line: V[], radii: [number, number][], col: V, sides = 12): void {
  const base = m.pos.length / 3;
  line.forEach((c, i) => {
    const [rx, rz] = radii[i]!;
    for (let k = 0; k <= sides; k++) {
      const a = (k / sides) * Math.PI * 2;
      const l = Math.hypot(Math.cos(a) / Math.max(rx, 1e-3), Math.sin(a) / Math.max(rz, 1e-3));
      m.pos.push(c[0] + Math.cos(a) * rx, c[1], c[2] + Math.sin(a) * rz);
      m.nor.push(Math.cos(a) / Math.max(rx, 1e-3) / l, i === line.length - 1 ? 0.7 : 0, Math.sin(a) / Math.max(rz, 1e-3) / l);
      m.col.push(...col, 0);
    }
  });
  for (let i = 0; i + 1 < line.length; i++) for (let k = 0; k < sides; k++) {
    const q = base + i * (sides + 1) + k;
    m.idx.push(q, q + sides + 1, q + 1, q + 1, q + sides + 1, q + sides + 2);
  } // prettier-ignore
}

/** A standing person, 1.8 m with the hat. */
export function person(): Solid {
  const m = none();
  const trousers: V = [0.055, 0.065, 0.085];
  const shirt: V = [0.62, 0.3, 0.06];
  const skin: V = [0.42, 0.24, 0.16];
  const hat: V = [0.3, 0.24, 0.14];
  const boot: V = [0.03, 0.022, 0.016];
  for (const s of [-1, 1]) {
    tube(m, [[s * 0.1, 0, 0.03], [s * 0.1, 0.1, 0.02], [s * 0.1, 0.13, 0]], [[0.05, 0.12], [0.055, 0.11], [0.05, 0.05]], boot);
    tube(m, [[s * 0.1, 0.11, 0], [s * 0.1, 0.48, 0.01], [s * 0.095, 0.88, 0]], [[0.058, 0.06], [0.068, 0.072], [0.09, 0.1]], trousers);
    tube(m, [[s * 0.285, 0.82, 0.04], [s * 0.27, 1.08, 0], [s * 0.215, 1.4, 0], [s * 0.17, 1.45, 0]], [[0.036, 0.036], [0.042, 0.045], [0.058, 0.062], [0.02, 0.02]], shirt);
    tube(m, [[s * 0.288, 0.7, 0.06], [s * 0.286, 0.78, 0.05], [s * 0.285, 0.83, 0.04]], [[0.012, 0.02], [0.03, 0.042], [0.026, 0.028]], skin, 8);
  }
  tube(m, [[0, 0.84, 0], [0, 0.98, 0], [0, 1.2, 0], [0, 1.38, 0], [0, 1.47, 0], [0, 1.49, 0]], [[0.17, 0.115], [0.16, 0.11], [0.185, 0.12], [0.2, 0.115], [0.1, 0.075], [0.05, 0.05]], shirt, 16); // prettier-ignore
  tube(m, [[0, 1.45, 0], [0, 1.53, 0.005], [0, 1.57, 0.012], [0, 1.65, 0.012], [0, 1.74, 0.005]], [[0.05, 0.05], [0.05, 0.055], [0.068, 0.08], [0.076, 0.094], [0.06, 0.075]], skin, 14); // prettier-ignore
  tube(m, [[0, 1.69, 0], [0, 1.7, 0], [0, 1.705, 0], [0, 1.78, 0], [0, 1.8, 0]], [[0.16, 0.18], [0.165, 0.185], [0.084, 0.1], [0.075, 0.09], [0.01, 0.01]], hat, 18); // prettier-ignore
  return m;
}

/** The step of the height scale for a plant of this height (m). */
export const poleStep = (high: number): number => (high <= 6 ? 1 : high <= 14 ? 2 : high <= 35 ? 5 : 10);

export function pole(high: number): Solid {
  const m = none();
  const step = poleStep(high);
  const r = Math.max(0.018, high * 0.0035);
  for (let y = 0, i = 0; y < high - 1e-6; y += step / 2, i++) tube(m, [[0, y, 0], [0, Math.min(high, y + step / 2), 0]], [[r, r], [r, r]], i % 2 ? [0.75, 0.74, 0.7] : [0.5, 0.05, 0.03], 8); // prettier-ignore
  return m;
}
