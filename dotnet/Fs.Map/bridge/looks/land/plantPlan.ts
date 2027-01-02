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
  /** Height on the screen from which a kind gets its close mesh, when it is not CLOSE_PX. */
  closePx?: readonly number[];
  /** Kind in whose list a kind stands when it is far: the pictures of the species are drawn together. */
  together?: readonly number[];
  camera: readonly [number, number, number];
  vex: number;
  pxPerRad: number;
}

/**
 * Room around a plant for the question "can it be in the picture": its radius as a part of its height or width, and how many of these
 * a plant may stand beside the picture. The shader asks for each frame; the list has a little more room, so it never leaves out more.
 */
export const ROOM_SHADER = [0.75, 1.5] as const;
export const ROOM_LIST = [0.8, 1.6] as const;

/**
 * The plants of `list` that can be in the picture, written into `out`; returns how many. The same rule as `shown` in plantsGlsl.ts,
 * with a little more room: the graphics card then has no work for the points of plants beside the picture.
 * view: the matrix of the camera (column by column); across, up: the first two numbers on the diagonal of its projection.
 */
export function inPicture(list: ArrayLike<number>, places: Float32Array, widths: (i: number) => number, vex: number, view: ArrayLike<number>, across: number, up: number, out: Float32Array, room: readonly [number, number] = ROOM_LIST): number {
  const m = view;
  let n = 0;
  for (let k = 0; k < list.length; k++) {
    const i = list[k]!;
    const h = places[i * 4 + 3]!;
    const x = places[i * 4]!;
    const y = places[i * 4 + 2]! * vex + 0.5 * h;
    const z = -places[i * 4 + 1]!;
    const rad = room[0] * Math.max(h, widths(i));
    const depth = -(m[2]! * x + m[6]! * y + m[10]! * z + m[14]!);
    if (depth < -rad || Math.abs(m[0]! * x + m[4]! * y + m[8]! * z + m[12]!) > depth / across + rad * room[1] || Math.abs(m[1]! * x + m[5]! * y + m[9]! * z + m[13]!) > depth / up + rad * room[1]) continue;
    out[n++] = i;
  }
  return n;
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
    (px > (p.closePx?.[p.kinds[i]!] ?? CLOSE_PX) ? close : px > SIMPLE_PX ? simple : far).push(i);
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
  // The many far ones are put into order by steps of a tenth of their distance: exact order would cost more than it saves.
  const steps: number[][] = Array.from({ length: 80 }, () => []);
  for (const i of far.concat(s2)) steps[Math.min(79, Math.max(0, Math.floor(Math.log(key[i]! * SIMPLE_PX + 1) * 10)))]!.push(i);
  for (const step of steps) for (const i of step) {
    const kind = p.kinds[i]!;
    if (p.far[kind]) out[p.together?.[kind] ?? kind]![2]!.push(i);
  }
  return out;
}
