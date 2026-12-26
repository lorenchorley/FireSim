/**
 * Which plants are drawn from their close mesh, which from the simple one, and which as a picture: by their size on the screen. Pure.
 * Lists hold the number of the plant; everything else about it is read from pictures by the graphics card (plantStore.ts).
 */
import { capByKey } from '../../../../../src/render/vegetationLod';

/** Height on the screen (pixels) from which a plant gets its close mesh, its simple mesh, or is drawn at all. */
export const CLOSE_PX = 130;
export const SIMPLE_PX = 36;
export const LEAST_PX = 1.1;

export interface PlanLimits {
  /** Most plants with a close and with a simple mesh. The nearest ones have it. */
  close: number;
  simple: number;
}

export interface PlanInput {
  count: number;
  /** East, north, height of the ground, height of the plant, for each plant. */
  places: Float32Array;
  kinds: Uint8Array;
  /** Kinds that exist as a picture for far away. The others are left out when they are small. */
  far: readonly boolean[];
  camera: readonly [number, number, number];
  vex: number;
  pxPerRad: number;
}

/** For each kind three lists: close, simple, far. */
export function planPlants(p: PlanInput, limits: PlanLimits): number[][][] {
  const key = new Float32Array(p.count);
  const close: number[] = [];
  const simple: number[] = [];
  const far: number[] = [];
  const [x, y, z] = p.camera;
  for (let i = 0; i < p.count; i++) {
    const h = p.places[i * 4 + 3]!;
    const d = Math.hypot(p.places[i * 4]! - x, p.places[i * 4 + 1]! - y, (p.places[i * 4 + 2]! - z) * p.vex + h / 2);
    const px = (h / Math.max(d, 1)) * p.pxPerRad;
    if (px < LEAST_PX) continue;
    key[i] = 1 / px;
    (px > CLOSE_PX ? close : px > SIMPLE_PX ? simple : far).push(i);
  }
  const [c, c2] = capByKey(close, key, () => 1, limits.close);
  const [s, s2] = capByKey(simple.concat(c2), key, () => 1, limits.simple);
  // The nearest first: what stands behind them is then hidden before it costs time.
  const near = (a: number, b: number): number => key[a]! - key[b]!;
  c.sort(near);
  s.sort(near);
  const out: number[][][] = p.far.map(() => [[], [], []]);
  for (const i of c) out[p.kinds[i]!]![0]!.push(i);
  for (const i of s) out[p.kinds[i]!]![1]!.push(i);
  for (const i of far.concat(s2)) if (p.far[p.kinds[i]!]) out[p.kinds[i]!]![2]!.push(i);
  return out;
}
