/**
 * What the simulated smoke leaves of the daylight (H9 [day turned to night], J6 [copper light]): for each place on the ground, and
 * for the eye. Smoke holds back blue more than red, so light that has crossed much of it is copper, then dark red.
 * Reads the smoke picture of ../volume/smokeField.ts and writes nothing to it. Pure: no drawing.
 */
import { amountOf, DARKNESS, LEVELS, type SmokeField } from '../volume/smokeField';

/** Loss in red, green and blue, for a loss of 1 in green. The same numbers are in skyGlsl.ts. */
export const SMOKE_TINT = [0.72, 1, 1.42] as const;
/** Smoke throws most light forward: only this part of the loss is really missing on the ground below. */
export const LOST = 0.42;

/** Loss per metre at a place (local metres; z above sea level). */
export function lossAt(f: SmokeField, x: number, y: number, z: number): number {
  const u = ((x - f.place[0]) / f.place[2]) * f.nx - 0.5;
  const v = ((y - f.place[1]) / f.place[3]) * f.ny - 0.5;
  if (u < 0 || v < 0 || u > f.nx - 1 || v > f.ny - 1) return 0;
  const i = Math.min(f.nx - 2, u | 0);
  const j = Math.min(f.ny - 2, v | 0);
  const a = u - i;
  const b = v - j;
  const c = j * f.nx + i;
  const g = (f.ground[c]! * (1 - a) + f.ground[c + 1]! * a) * (1 - b) + (f.ground[c + f.nx]! * (1 - a) + f.ground[c + f.nx + 1]! * a) * b;
  const above = z - g;
  if (above > f.top) return 0;
  const w = Math.min(LEVELS - 1, Math.max(0, LEVELS * Math.sqrt(Math.max(above, 0) / f.top) - 0.5));
  const k = Math.min(LEVELS - 2, w | 0);
  const t = w - k;
  const plane = f.nx * f.ny;
  const at = (l: number): number => {
    const o = (l * plane + c) * 4 + 1;
    const d = f.data;
    return (d[o]! * (1 - a) + d[o + 4]! * a) * (1 - b) + (d[o + f.nx * 4]! * (1 - a) + d[o + f.nx * 4 + 4]! * a) * b;
  };
  return amountOf(at(k) * (1 - t) + at(k + 1) * t) * DARKNESS;
}

/** Loss from a place towards a direction (unit vector: east, north, up), as far as the smoke reaches. */
export function lossTowards(f: SmokeField, x: number, y: number, z: number, to: readonly [number, number, number], steps: number): number {
  const [x0, x1, y0, y1, , high] = f.box;
  let end = to[2] > 0.02 ? Math.max(0, high + groundHigh(f) - z) / to[2] : 1e5;
  if (to[0] !== 0) end = Math.min(end, Math.max(0, ((to[0] > 0 ? x1 : x0) - x) / to[0]));
  if (to[1] !== 0) end = Math.min(end, Math.max(0, ((to[1] > 0 ? y1 : y0) - y) / to[1]));
  let start = 0;
  if (to[0] !== 0) start = Math.max(start, ((to[0] > 0 ? x0 : x1) - x) / to[0]);
  if (to[1] !== 0) start = Math.max(start, ((to[1] > 0 ? y0 : y1) - y) / to[1]);
  if (end <= start) return 0;
  const ds = (end - start) / steps;
  let sum = 0;
  for (let i = 0; i < steps; i++) {
    const t = start + (i + 0.5) * ds;
    sum += lossAt(f, x + to[0] * t, y + to[1] * t, z + to[2] * t);
  }
  return sum * ds;
}

const highest = new WeakMap<SmokeField, number>();
function groundHigh(f: SmokeField): number {
  let h = highest.get(f);
  if (h === undefined) highest.set(f, (h = f.ground.reduce((a, b) => Math.max(a, b), -Infinity)));
  return h;
}

/** For each column of the smoke picture two numbers: loss between the ground and the sun, and loss of the light of the sky above, taken over the surroundings. */
export function groundLoss(f: SmokeField, toSun: readonly [number, number, number]): Float32Array<ArrayBuffer> {
  const { nx, ny } = f;
  const h = f.place[2] / nx;
  const out = new Float32Array(nx * ny * 2);
  const over = new Float32Array(nx * ny);
  // A sun at the horizon would be behind all smoke of the land: as in lightSmoke.
  const up = Math.max(0.12, toSun[2]);
  const flat = Math.hypot(toSun[0], toSun[1]) || 1;
  const side = Math.sqrt(1 - up * up);
  const sun = [(toSun[0] / flat) * side, (toSun[1] / flat) * side, up] as const;
  for (let c = 0; c < nx * ny; c++) {
    const x = f.place[0] + ((c % nx) + 0.5) * h;
    const y = f.place[1] + (((c / nx) | 0) + 0.5) * h;
    if (toSun[2] > -0.03) out[c * 2] = lossTowards(f, x, y, f.ground[c]! + 2, sun, 28);
    let sum = 0;
    for (let k = 0; k < LEVELS; k++) sum += amountOf(f.data[(k * nx * ny + c) * 4 + 1]!) * (((k + 1) / LEVELS) ** 2 - (k / LEVELS) ** 2);
    over[c] = sum * f.top * DARKNESS;
  }
  // The sky is seen over a wide angle: twice the mean over about 700 m to each side.
  const r = Math.max(1, Math.round(700 / h));
  blur(over, nx, ny, r);
  blur(over, nx, ny, r);
  for (let c = 0; c < nx * ny; c++) out[c * 2 + 1] = over[c]!;
  return out;
}

function blur(a: Float32Array, nx: number, ny: number, r: number): void {
  const line = new Float32Array(Math.max(nx, ny));
  const run = (start: number, step: number, n: number): void => {
    for (let i = 0; i < n; i++) line[i] = a[start + i * step]!;
    let sum = 0;
    for (let i = -r; i <= r; i++) sum += line[i] ?? 0;
    for (let i = 0; i < n; i++) {
      a[start + i * step] = sum / (2 * r + 1);
      sum += (line[i + r + 1] ?? 0) - (line[i - r] ?? 0);
    }
  };
  for (let j = 0; j < ny; j++) run(j * nx, 1, nx);
  for (let i = 0; i < nx; i++) run(i, nx, ny);
}

/** Directions over the eye: a ring low, a ring high, and straight up. */
const AROUND: readonly (readonly [number, number, number])[] = [
  ...Array.from({ length: 8 }, (_, i) => [Math.cos((i * Math.PI) / 4) * 0.87, Math.sin((i * Math.PI) / 4) * 0.87, 0.49] as const),
  ...Array.from({ length: 5 }, (_, i) => [Math.cos((i * 2 * Math.PI) / 5) * 0.5, Math.sin((i * 2 * Math.PI) / 5) * 0.5, 0.87] as const),
  [0, 0, 1],
];

/** For the eye: loss between it and the sun, and the mean loss between it and the sky. */
export function eyeLoss(f: SmokeField, eye: readonly [number, number, number], toSun: readonly [number, number, number]): { sun: number; sky: number } {
  let open = 0;
  for (const d of AROUND) open += Math.exp(-LOST * lossTowards(f, eye[0], eye[1], eye[2], d, 16));
  return { sun: toSun[2] > -0.03 ? lossTowards(f, eye[0], eye[1], eye[2], toSun, 40) : 0, sky: -Math.log(open / AROUND.length) / LOST };
}
