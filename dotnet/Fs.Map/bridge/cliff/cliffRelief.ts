/**
 * The real shape of the walls from a photo: the triangles of the drawn ground that the photo's ledges, overhangs and cracks fall
 * on are cut fine, and their new points are moved out or in along the wall's own direction. Pure: no scene, no GPU.
 *
 * - The places come from the photo, the depths are a guess (WallPaint.cs); the walls themselves are the ground's.
 * - No gap and no moved rim or foot: a point on an edge that an uncut triangle shares does not move, and the move grows from 0
 *   over the first metres beside it. Points that two cut triangles share get one move.
 * - The fire's terrain is not this mesh: nothing here goes to the simulation.
 */

export interface ReliefInput {
  /** x, y, height of each ground point, local metres. */
  position: ArrayLike<number>;
  index: ArrayLike<number>;
  /** The ground's own slope at each point (tangent), or null: then the triangle's own slope is used. */
  slope: ArrayLike<number> | null;
  /** x, y, height of the camera, then its right, down and forward directions. */
  camera: number[];
  focalPx: number;
  width: number;
  height: number;
  /** Four bytes a pixel: dark, light, plants, water. */
  marks: Uint8Array;
  /** One byte a pixel: metres out (over 128) or in (under 128), in steps of {@link STEP_M}. */
  relief: Uint8Array;
  depth: Float32Array;
  depthWidth: number;
  depthHeight: number;
}

export interface Relief {
  /** The ground's triangles that stay: the index without the cut ones. */
  kept: Uint32Array;
  /** The cut triangles, fine and moved. */
  position: Float32Array;
  slope: Float32Array;
  /** How each point's direction of face differs from before the move (local x, y, height). */
  bend: Float32Array;
  index: Uint32Array;
  /** How far each point went out (metres, under 0: in). */
  moved: Float32Array;
  /** x, y, height, size (m) of each shrub: only inside the plant patches of the photo. */
  shrubs: Float32Array;
}

export const STEP_M = 0.05;
export const MOST_M = 4;
const FINE_M = 2.5;
const MOST_TRIANGLES = 200_000;
const MOST_SHRUBS = 2500;
const TAPER_M = 4;
const STEEP = 0.9;

const smooth = (a: number, b: number, x: number): number => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};
const chance = (x: number, y: number, z: number): number => {
  const v = Math.sin(x * 12.9898 + y * 78.233 + z * 37.719) * 43758.5453;
  return v - Math.floor(v);
};

type V = [number, number, number];
const sub = (a: V, b: V): V => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const cross = (a: V, b: V): V => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const dot = (a: V, b: V): number => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const long = (a: V): number => Math.hypot(a[0], a[1], a[2]);

/** The pixel of the photo's pictures that sees a point of a wall, or -1: the same test as the ground's shader. */
function pixelOf(i: ReliefInput, p: V, outX: number, outY: number): number {
  const c = i.camera;
  const q = sub(p, [c[0]!, c[1]!, c[2]!]);
  const along = dot(q, [c[9]!, c[10]!, c[11]!]);
  if (!(along > 1)) return -1;
  const u = 0.5 + (i.focalPx * dot(q, [c[3]!, c[4]!, c[5]!])) / (along * i.width);
  const v = 0.5 + (i.focalPx * dot(q, [c[6]!, c[7]!, c[8]!])) / (along * i.height);
  if (!(u > 0 && u < 1 && v > 0 && v < 1)) return -1;
  const ground = i.depth[Math.floor(v * i.depthHeight) * i.depthWidth + Math.floor(u * i.depthWidth)]!;
  if (!(ground > 0) || Math.abs(along - ground) >= 70 + 0.04 * along) return -1;
  const ex = c[0]! - p[0];
  const ey = c[1]! - p[1];
  const e = Math.hypot(ex, ey) || 1;
  if ((outX * ex + outY * ey) / e < -0.4) return -1;
  return Math.floor(v * i.height) * i.width + Math.floor(u * i.width);
}

export function buildRelief(i: ReliefInput): Relief {
  const triangles = i.index.length / 3;
  const point = (k: number): V => [i.position[3 * k]!, i.position[3 * k + 1]!, i.position[3 * k + 2]!];
  const cut: number[] = [];
  const out: V[] = []; // the level direction out of the wall, for each cut triangle
  let longest: number[] = [];
  for (let t = 0; t < triangles; t++) {
    const ids = [i.index[3 * t]!, i.index[3 * t + 1]!, i.index[3 * t + 2]!];
    const [a, b, c] = ids.map(point) as [V, V, V];
    let n = cross(sub(b, a), sub(c, a));
    if (n[2] < 0) n = [-n[0], -n[1], -n[2]];
    const level = Math.hypot(n[0], n[1]);
    const steep = i.slope ? (i.slope[ids[0]!]! + i.slope[ids[1]!]! + i.slope[ids[2]!]!) / 3 : level / (n[2] || 1e-9);
    if (!(steep >= STEEP) || level === 0) continue;
    const ox = n[0] / level;
    const oy = n[1] / level;
    let touched = false;
    for (let x = 0; x <= 8 && !touched; x++) {
      for (let y = 0; x + y <= 8 && !touched; y++) {
        const p: V = [0, 1, 2].map((d) => a[d]! + ((b[d]! - a[d]!) * x) / 8 + ((c[d]! - a[d]!) * y) / 8) as V;
        const k = pixelOf(i, p, ox, oy);
        touched = k >= 0 && (i.relief[k] !== 128 || i.marks[4 * k + 2]! > 40);
      }
    }
    if (!touched) continue;
    cut.push(t);
    out.push([ox, oy, long(n) / 2]);
    longest.push(Math.max(long(sub(b, a)), long(sub(c, b)), long(sub(a, c))));
  }

  const empty: Relief = { kept: Uint32Array.from(i.index as ArrayLike<number>), position: new Float32Array(), slope: new Float32Array(), bend: new Float32Array(), index: new Uint32Array(), moved: new Float32Array(), shrubs: new Float32Array() };
  if (cut.length === 0) return empty;
  longest = longest.sort((x, y) => x - y);
  // One fineness for all cut triangles, so that two neighbours have the same points on their shared edge.
  const parts = Math.max(1, Math.min(32, Math.ceil(longest[Math.floor(longest.length * 0.9)]! / FINE_M), Math.floor(Math.sqrt(MOST_TRIANGLES / cut.length))));

  // What must not move: the corners of uncut triangles, and the edges that only one cut triangle has.
  const isCut = new Uint8Array(triangles);
  for (const t of cut) isCut[t] = 1;
  const fixed = new Set<number>();
  for (let t = 0; t < triangles; t++) if (!isCut[t]) for (let k = 0; k < 3; k++) fixed.add(i.index[3 * t + k]!);
  const edges = new Map<string, number>();
  const edge = (a: number, b: number): string => (a < b ? `${a},${b}` : `${b},${a}`);
  for (const t of cut) {
    for (let k = 0; k < 3; k++) {
      const e = edge(i.index[3 * t + k]!, i.index[3 * t + ((k + 1) % 3)]!);
      edges.set(e, (edges.get(e) ?? 0) + 1);
    }
  }

  const place = new Map<string, number>();
  const base: V[] = [];
  const slopes: number[] = [];
  const weight: number[] = [];
  const way: [number, number][] = [];
  const index: number[] = [];
  cut.forEach((t, c) => {
    const ids = [i.index[3 * t]!, i.index[3 * t + 1]!, i.index[3 * t + 2]!];
    const corner = ids.map(point) as [V, V, V];
    const twice = long(cross(sub(corner[1], corner[0]), sub(corner[2], corner[0])));
    const grid: number[][] = [];
    for (let x = 0; x <= parts; x++) {
      grid.push([]);
      for (let y = 0; x + y <= parts; y++) {
        const share = [(parts - x - y) / parts, x / parts, y / parts];
        const p = [0, 1, 2].map((d) => share[0]! * corner[0][d]! + share[1]! * corner[1][d]! + share[2]! * corner[2][d]!) as V;
        let w = 1;
        for (let k = 0; k < 3; k++) {
          // the edge opposite corner k, and corner k itself
          const a = ids[(k + 1) % 3]!;
          const b = ids[(k + 2) % 3]!;
          if (edges.get(edge(a, b)) === 1) {
            const high = twice / (long(sub(corner[(k + 2) % 3]!, corner[(k + 1) % 3]!)) || 1);
            w = Math.min(w, smooth(0, TAPER_M, share[k]! * high));
          }
          if (fixed.has(ids[k]!)) w = Math.min(w, smooth(0, TAPER_M, long(sub(p, corner[k]!))));
        }
        const key = `${Math.round(p[0] * 20)},${Math.round(p[1] * 20)},${Math.round(p[2] * 20)}`;
        let v = place.get(key);
        if (v === undefined) {
          v = base.length;
          place.set(key, v);
          base.push(p);
          slopes.push(i.slope ? share[0]! * i.slope[ids[0]!]! + share[1]! * i.slope[ids[1]!]! + share[2]! * i.slope[ids[2]!]! : STEEP);
          weight.push(w);
          way.push([0, 0]);
        }
        weight[v] = Math.min(weight[v]!, w);
        way[v]![0] += out[c]![0] * out[c]![2];
        way[v]![1] += out[c]![1] * out[c]![2];
        grid[x]!.push(v);
      }
    }
    // The winding of the ground's triangle is kept.
    for (let x = 0; x < parts; x++) {
      for (let y = 0; x + y < parts; y++) {
        index.push(grid[x]![y]!, grid[x + 1]![y]!, grid[x]![y + 1]!);
        if (x + y + 1 < parts) index.push(grid[x + 1]![y]!, grid[x + 1]![y + 1]!, grid[x]![y + 1]!);
      }
    }
  });

  const count = base.length;
  const position = new Float32Array(3 * count);
  const moved = new Float32Array(count);
  const shrubs: number[] = [];
  base.forEach((p, v) => {
    const level = Math.hypot(way[v]![0], way[v]![1]) || 1;
    const ox = way[v]![0] / level;
    const oy = way[v]![1] / level;
    const k = pixelOf(i, p, ox, oy);
    const metres = k < 0 ? 0 : Math.max(-MOST_M, Math.min(MOST_M, (i.relief[k]! - 128) * STEP_M)) * weight[v]!;
    moved[v] = metres;
    position[3 * v] = p[0] + ox * metres;
    position[3 * v + 1] = p[1] + oy * metres;
    position[3 * v + 2] = p[2];
    // Shrubs stand where the photo has plants: thick on the ledges and in the cracks, thin on the bare face.
    if (k >= 0 && weight[v]! > 0.5 && i.marks[4 * k + 2]! > 40 && shrubs.length < 4 * MOST_SHRUBS) {
      const held = Math.abs(metres) > 0.6;
      if (chance(p[0], p[1], p[2]) < (held ? 0.3 : 0.035)) {
        shrubs.push(position[3 * v]!, position[3 * v + 1]!, p[2] - 0.3, 1.2 + 1.8 * chance(p[2], p[0], p[1]));
      }
    }
  });

  const normals = (at: ArrayLike<number>): Float32Array => {
    const n = new Float32Array(3 * count);
    for (let t = 0; t < index.length; t += 3) {
      const [a, b, c] = [index[t]!, index[t + 1]!, index[t + 2]!].map((v) => [at[3 * v]!, at[3 * v + 1]!, at[3 * v + 2]!] as V) as [V, V, V];
      const f = cross(sub(b, a), sub(c, a));
      for (let k = 0; k < 3; k++) for (let d = 0; d < 3; d++) n[3 * index[t + k]! + d]! += f[d]!;
    }
    return n;
  };
  const before = normals(base.flat());
  const after = normals(position);
  // Up is the side that a ground triangle faces: the winding says which sign that is.
  let up = 0;
  for (let v = 0; v < count; v++) up += before[3 * v + 2]!;
  const sign = up < 0 ? -1 : 1;
  const bend = new Float32Array(3 * count);
  for (let v = 0; v < count; v++) {
    const a: V = [after[3 * v]!, after[3 * v + 1]!, after[3 * v + 2]!];
    const b: V = [before[3 * v]!, before[3 * v + 1]!, before[3 * v + 2]!];
    const la = long(a) || 1;
    const lb = long(b) || 1;
    for (let d = 0; d < 3; d++) bend[3 * v + d] = sign * (a[d]! / la - b[d]! / lb);
  }

  const kept: number[] = [];
  for (let t = 0; t < triangles; t++) if (!isCut[t]) kept.push(i.index[3 * t]!, i.index[3 * t + 1]!, i.index[3 * t + 2]!);
  return { kept: Uint32Array.from(kept), position, slope: Float32Array.from(slopes), bend, index: Uint32Array.from(index), moved, shrubs: Float32Array.from(shrubs) };
}
