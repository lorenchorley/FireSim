/**
 * J18 [from the helicopter]: the way along the burning front, and where the eye stands over it. Pure: it reads the snapshot and the
 * height of the ground and writes nothing back.
 */
import { BurnState, type FireField } from '../../../../../src/core/types';

/** The edge of the fire is looked at in so many directions from its middle; in each the strongest burning place counts. */
const DIRECTIONS = 48;
/** So many directions without a burning edge are bridged: small gaps in one front. */
const BRIDGED = 3;
/**
 * Two places that follow each other belong to one front when they are no farther apart than this (m): the flight then always looks at
 * a point within 150 m of the fire, and the fire stays in the picture. Places within EVENED metres of each other are evened out.
 */
export const JOINED = 300;
const EVENED = 120;
/** The eye: metres beside the place that it looks at, on the side that the wind comes from, and metres over the ground. */
const BESIDE = 300;
const ABOVE = 250;
/** Least room between the ground and the eye, and between the ground and the line of sight (m). */
export const ROOM = 90;
const SIGHT_ROOM = 15;

export type Place = readonly [east: number, north: number];

export interface Front {
  /** Burning places, one after the other along the edge. */
  readonly places: readonly Place[];
  /** The edge burns all around: the last place is beside the first. */
  readonly closed: boolean;
}

const away = (a: Place, b: Place): number => Math.hypot(b[0] - a[0], b[1] - a[1]);

/** The part of the front that the flight is at (`now`), otherwise its longest part. Null: nothing burns at the edge of the fire. */
export function frontOf(fire: FireField, now: Place | null = null): Front | null {
  const { nx, ny, cellSize, x0, y0 } = fire.grid;
  const { burnState, intensity } = fire;
  let count = 0;
  let mx = 0;
  let my = 0;
  for (let k = 0; k < nx * ny; k++) {
    if (burnState[k] !== BurnState.Burning && burnState[k] !== BurnState.BurntOut) continue;
    count++;
    mx += k % nx;
    my += Math.floor(k / nx);
  }
  if (count === 0) return null;
  mx /= count;
  my /= count;
  const best = new Int32Array(DIRECTIONS).fill(-1);
  for (let j = 0; j < ny; j++) {
    for (let i = 0; i < nx; i++) {
      const k = j * nx + i;
      if (burnState[k] !== BurnState.Burning) continue;
      const edge = (i > 0 && burnState[k - 1] === BurnState.Unburnt) || (i < nx - 1 && burnState[k + 1] === BurnState.Unburnt) || (j > 0 && burnState[k - nx] === BurnState.Unburnt) || (j < ny - 1 && burnState[k + nx] === BurnState.Unburnt);
      if (!edge) continue;
      const d = Math.floor((Math.atan2(j - my, i - mx) / (2 * Math.PI) + 1) * DIRECTIONS) % DIRECTIONS;
      if (best[d]! < 0 || intensity[k]! > intensity[best[d]!]!) best[d] = k;
    }
  }
  // The directions with a burning edge, in order, cut where there is a gap or the next place is far away.
  const all: { d: number; p: Place }[] = [];
  for (let d = 0; d < DIRECTIONS; d++) if (best[d]! >= 0) all.push({ d, p: [x0 + (best[d]! % nx) * cellSize, y0 + Math.floor(best[d]! / nx) * cellSize] });
  const n = all.length;
  if (n === 0) return null;
  const cutAfter = all.map((a, i) => {
    const b = all[(i + 1) % n]!;
    return ((b.d - a.d + DIRECTIONS) % DIRECTIONS || DIRECTIONS) > BRIDGED + 1 || away(a.p, b.p) > JOINED;
  });
  const cut = cutAfter.indexOf(true);
  if (cut < 0) return { closed: n > 3, places: evened(all.map((a) => a.p), n > 3) }; // prettier-ignore
  const rows: Place[][] = [[]];
  for (let i = 1; i <= n; i++) {
    const k = (cut + i) % n;
    rows[rows.length - 1]!.push(all[k]!.p);
    if (cutAfter[k] && i < n) rows.push([]);
  }
  const here = now && rows.map((r) => Math.min(...r.map((p) => away(p, now))));
  const nearest = here ? here.indexOf(Math.min(...here)) : -1;
  const row = here && here[nearest]! <= JOINED ? rows[nearest]! : rows.reduce((a, b) => (b.length > a.length ? b : a));
  return { closed: false, places: evened(row, false) };
}

/** Each place a little towards its two neighbours, if they are near. */
function evened(raw: readonly Place[], closed: boolean): Place[] {
  const n = raw.length;
  return raw.map((p, i) => {
    const side = (k: number): Place => {
      const q = raw[closed ? (k + n) % n : Math.min(n - 1, Math.max(0, k))]!;
      return away(p, q) <= EVENED ? q : p;
    };
    const a = side(i - 1);
    const b = side(i + 1);
    return [(a[0] + 2 * p[0] + b[0]) / 4, (a[1] + 2 * p[1] + b[1]) / 4];
  });
}

/**
 * The next place to look at: `step` metres along the front from the part that is nearest to `now`. At an end the flight turns round.
 * It does not stop between two places that are farther apart than `step`, because nothing may burn there: it stops before, then crosses.
 */
export function nextPlace(front: Front, now: Place, way: 1 | -1, step: number): { place: Place; way: 1 | -1 } {
  const { places, closed } = front;
  const n = places.length;
  const near = places.reduce((b, p, i) => (away(p, now) < away(places[b]!, now) ? i : b), 0);
  // Far from the front (the flight begins, or the fire went on): first to its nearest part.
  if (n === 1 || away(places[near]!, now) > step) return { place: places[near]!, way };
  if (!closed && (way > 0 ? near === n - 1 : near === 0)) way = way > 0 ? -1 : 1;
  let left = step;
  for (let i = near, done = 0; done < n; done++) {
    const k = closed ? (i + way + n) % n : i + way;
    if (k < 0 || k >= n) return { place: places[i]!, way };
    const d = away(places[i]!, places[k]!);
    if (d > step) return { place: places[i === near ? k : i]!, way };
    if (d > 0 && d >= left) {
      const part = left / d;
      return { place: [places[i]![0] + (places[k]![0] - places[i]![0]) * part, places[i]![1] + (places[k]![1] - places[i]![1]) * part], way };
    }
    left -= d;
    i = k;
  }
  return { place: places[near]!, way };
}

/** Where the eye stands to look at a place: on the side that the wind comes from (degrees), so the smoke goes away from it. Height above sea level. */
export function eyeFor(place: Place, windFrom: number, heightAt: (x: number, y: number) => number): { x: number; y: number; z: number } {
  const a = (windFrom * Math.PI) / 180;
  const x = place[0] + Math.sin(a) * BESIDE;
  const y = place[1] + Math.cos(a) * BESIDE;
  const low = heightAt(place[0], place[1]);
  let z = Math.max(low + ABOVE, heightAt(x, y) + ROOM);
  // No hill or cliff between the eye and the front.
  for (let k = 1; k < 10; k++) {
    const part = k / 10;
    const ground = heightAt(place[0] + (x - place[0]) * part, place[1] + (y - place[1]) * part) + SIGHT_ROOM * Math.min(1, part * 3);
    z = Math.max(z, low + (ground - low) / part);
  }
  return { x, y, z };
}
