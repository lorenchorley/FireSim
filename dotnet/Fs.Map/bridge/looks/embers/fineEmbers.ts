/**
 * Where fine embers are drawn that are decoration: G13 [ember storm], J8 [embers along the ground], J10 [embers over the edge].
 * The simulation says where and how many: its flames, its embers in the air, the places where its embers land, its wind and the
 * ground. Without them there is nothing. They are smaller than the simulated embers, fade before they land, and light no fire.
 * Pure: no drawing, no write to the snapshot.
 */
import type { EmberParticles, FireField } from '../../../../../src/core/types';
import { hash01 } from '../../../../../src/render/fields';
import { hasFlame, heatOf } from '../volume/flameField';
import type { Wind } from './emberPaths';

type Height = (x: number, y: number) => number;
/** Place of the eye: east, north. */
type Eye = readonly [number, number];

/** Places and temperatures as in a snapshot, and for each one a speed upwards that the simulated wind does not have (m/s). */
export interface Seeds extends EmberParticles {
  lift: Float32Array;
}

/** Most of each kind, at the finest detail. */
export const MOST_STORM = 5000;
export const MOST_GROUND = 1800;
export const MOST_EDGE = 1200;

/** A burnt cell throws fine embers for about this long after the front (s). */
const THROWS_FOR = 90;
/** Side of the squares in which the simulated embers are counted (m), and the number around a flame that counts as half of "many". */
const SQUARE = 100;
const MANY = 12;
/** Wind near the ground (m/s) from which embers begin to roll, and with which all do: 25 and 50 km/h. */
const ROLLS_FROM = 7;
const ROLLS_ALL = 14;
/** An edge: the ground falls at least this much (m) over this way (m), downwind of a flame and not farther from it than this (m). */
const DROP = 14;
const DROP_OVER = 18;
const EDGE_WITHIN = 70;

const smooth = (a: number, b: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - a) / (b - a)));
  return t * t * (3 - 2 * t);
};

/** Embers wanted at each site (`rate`), more of them near the eye, never more than `most`; then `put` places each one. */
function sow(sites: readonly number[], rate: readonly number[], most: number, put: (site: number, e: number, data: Float32Array, lift: Float32Array) => void): Seeds {
  const upTo: number[] = [];
  let sum = 0;
  for (const r of rate) upTo.push((sum += r));
  const count = Math.min(most, Math.round(sum));
  const data = new Float32Array(count * 4);
  const lift = new Float32Array(count);
  for (let e = 0; e < count; e++) {
    // Steps of the golden ratio: any first part of the list is spread over all sites.
    const want = ((e * 0.6180339887 + 0.37) % 1) * sum;
    let a = 0;
    let b = upTo.length - 1;
    while (a < b) {
      const m = (a + b) >> 1;
      if (upTo[m]! > want) b = m;
      else a = m + 1;
    }
    put(sites[a]!, e, data, lift);
  }
  return { count, data, lift };
}

const nearEye = (x: number, y: number, eye: Eye, half: number, end: number): number => {
  const d = Math.hypot(x - eye[0], y - eye[1]);
  return d > end ? 0 : 1 / (1 + (d / half) ** 2);
};

/** G13: from the flames of the front, as many as the flames are hot and as the simulation has embers in the air around them. */
export function stormSeeds(fire: FireField, embers: EmberParticles, from: number, to: number, eye: Eye, heightAt: Height, most = MOST_STORM): Seeds {
  const g = fire.grid;
  const counted = new Map<number, number>();
  const square = (x: number, y: number): number => Math.floor(x / SQUARE) * 65536 + Math.floor(y / SQUARE);
  for (let e = 0; e < embers.count; e++) {
    const at = square(embers.data[e * 4]!, embers.data[e * 4 + 1]!);
    counted.set(at, (counted.get(at) ?? 0) + 1);
  }
  const sites: number[] = [];
  const rate: number[] = [];
  for (let k = 0; embers.count > 0 && k < g.nx * g.ny; k++) {
    const age = to - fire.arrivalTime[k]!;
    if (!(age >= 0 && age < 4 * THROWS_FOR) || !hasFlame(fire, k, from, to)) continue;
    const x = g.x0 + (k % g.nx) * g.cellSize;
    const y = g.y0 + ((k / g.nx) | 0) * g.cellSize;
    const near = nearEye(x, y, eye, 160, 900);
    if (near === 0) continue;
    let n = 0;
    for (let j = -1; j <= 1; j++) for (let i = -1; i <= 1; i++) n += counted.get(square(x + i * SQUARE, y + j * SQUARE)) ?? 0;
    if (n === 0) continue;
    sites.push(k);
    // For each square metre of flames: the size of the cells must not change the number.
    rate.push(0.9 * g.cellSize ** 2 * heatOf(fire.intensity[k]!) * Math.exp(-age / THROWS_FOR) * (n / (n + MANY)) * near);
  }
  return sow(sites, rate, most, (k, e, data, lift) => {
    const x = g.x0 + ((k % g.nx) + hash01(e, 21) - 0.5) * g.cellSize;
    const y = g.y0 + (((k / g.nx) | 0) + hash01(e, 22) - 0.5) * g.cellSize;
    const flame = Math.max(1, fire.flameHeight[k]!);
    data.set([x, y, heightAt(x, y) + flame * (0.3 + 0.9 * hash01(e, 23)), 0.5 + 0.45 * hash01(e, 24)], e * 4);
    // Hot gas over a flame rises faster the higher the flame is; the air of the model knows only the mean of a large cell.
    lift[e] = (0.5 + hash01(e, 25)) * 1.7 * Math.sqrt(flame);
  });
}

/** J8: where simulated embers land (`landing`, on the grid of the fire) and the simulated wind near the ground is strong. */
export function groundSeeds(landing: Float32Array | undefined, fire: FireField, wind: Wind | null, eye: Eye, heightAt: Height, most = MOST_GROUND): Seeds {
  const g = fire.grid;
  const sites: number[] = [];
  const rate: number[] = [];
  const ways = new Map<number, [number, number]>();
  const w = new Float32Array(3);
  let top = 0;
  if (wind && landing?.length === g.nx * g.ny) for (const v of landing) top = Math.max(top, v);
  for (let k = 0; top > 0 && k < landing!.length; k++) {
    if (!(landing![k]! > 0.002 * top)) continue;
    const x = g.x0 + (k % g.nx) * g.cellSize;
    const y = g.y0 + ((k / g.nx) | 0) * g.cellSize;
    // Seen close up, and hardly from farther away.
    const near = nearEye(x, y, eye, 60, 650) ** 2;
    if (near === 0) continue;
    wind!(x, y, heightAt(x, y) + 10, 10, w);
    const speed = Math.hypot(w[0]!, w[1]!);
    const rolls = smooth(ROLLS_FROM, ROLLS_ALL, speed);
    if (rolls === 0) continue;
    ways.set(k, [w[0]! / speed, w[1]! / speed]);
    sites.push(k);
    rate.push(0.8 * g.cellSize ** 2 * rolls * Math.sqrt(landing![k]! / top) * near);
  }
  return sow(sites, rate, most, (k, e, data) => {
    let x = g.x0 + ((k % g.nx) + hash01(e, 31) - 0.5) * g.cellSize;
    let y = g.y0 + (((k / g.nx) | 0) + hash01(e, 32) - 0.5) * g.cellSize;
    // They run in streams beside each other: closer together at some distances across the wind.
    const [u, v] = ways.get(k)!;
    const across = x * -v + y * u;
    const closer = 1.7 * Math.sin((across * 2 * Math.PI) / 11);
    x += -v * closer;
    y += u * closer;
    data.set([x, y, heightAt(x, y) + 0.5, 0.35 + 0.45 * hash01(e, 33)], e * 4);
  });
}

/** J10: where the ground drops just downwind of a flame. The simulated wind carries them out; where it rises at the wall, some go up again. */
export function edgeSeeds(fire: FireField, embers: EmberParticles, wind: Wind | null, from: number, to: number, eye: Eye, heightAt: Height, most = MOST_EDGE): Seeds {
  const g = fire.grid;
  const sites: number[] = [];
  const rate: number[] = [];
  const edges: { x: number; y: number; z: number; u: number; v: number; rises: number }[] = [];
  const w = new Float32Array(3);
  for (let k = 0; wind && embers.count > 0 && k < g.nx * g.ny; k++) {
    const age = to - fire.arrivalTime[k]!;
    if (!(age >= 0 && age < 6 * THROWS_FOR) || !hasFlame(fire, k, from, to)) continue;
    const x = g.x0 + (k % g.nx) * g.cellSize;
    const y = g.y0 + ((k / g.nx) | 0) * g.cellSize;
    const near = nearEye(x, y, eye, 500, 2500);
    if (near === 0) continue;
    const ground = heightAt(x, y);
    wind(x, y, ground + 15, 15, w);
    const speed = Math.hypot(w[0]!, w[1]!);
    if (speed < 1) continue;
    const [u, v] = [w[0]! / speed, w[1]! / speed];
    let z = ground;
    for (let d = 0; d <= EDGE_WITHIN; d += DROP_OVER / 3) {
      const [ex, ey] = [x + u * d, y + v * d];
      z = heightAt(ex, ey);
      // Behind a rise the embers of this flame do not get to the edge.
      if (z > ground + 10) break;
      if (z - heightAt(ex + u * DROP_OVER, ey + v * DROP_OVER) < DROP) continue;
      wind(ex + u * DROP_OVER, ey + v * DROP_OVER, z, 30, w);
      sites.push(edges.length);
      edges.push({ x: ex, y: ey, z, u, v, rises: Math.max(0, w[2]!) });
      rate.push(1.2 * g.cellSize ** 2 * (0.25 + heatOf(fire.intensity[k]!)) * Math.exp(-age / (2 * THROWS_FOR)) * (1 - d / (1.4 * EDGE_WITHIN)) * near);
      break;
    }
  }
  return sow(sites, rate, most, (s, e, data, lift) => {
    const p = edges[s]!;
    const side = (hash01(e, 41) - 0.5) * 1.6 * g.cellSize;
    const out = hash01(e, 42) * 10;
    const x = p.x + p.u * out - p.v * side;
    const y = p.y + p.v * out + p.u * side;
    data.set([x, y, Math.max(p.z, heightAt(x, y)) + 1 + 5 * hash01(e, 43), 0.5 + 0.45 * hash01(e, 44)], e * 4);
    lift[e] = hash01(e, 45) < 0.35 ? 2.5 * p.rises : -1 - 4 * hash01(e, 46);
  });
}

/** The same wind, read once for all places in a box of 40 x 40 x 12 m: thousands of fine embers need no more. */
export function coarse(wind: Wind): Wind {
  const read = new Map<number, [number, number, number]>();
  return (x, y, z, above, out) => {
    const key = ((Math.round(x / 40) + 5000) * 10000 + Math.round(y / 40) + 5000) * 1000 + Math.round(z / 12) + 100;
    let w = read.get(key);
    if (!w) {
      wind(x, y, z, above, out);
      read.set(key, (w = [out[0]!, out[1]!, out[2]!]));
    }
    [out[0], out[1], out[2]] = w;
  };
}
