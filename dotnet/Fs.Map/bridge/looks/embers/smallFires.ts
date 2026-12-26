/**
 * H11 [embers that fly far] and J9 [small fires join], from what a snapshot says about the fires that embers lit: where and when
 * each began, where its ember came from, how high and how long it flew; and which cells have burnt around it since.
 * Pure: no drawing, no write to the snapshot.
 */
import type { FireField, SpotFire } from '../../../../../src/core/types';
import { hash01 } from '../../../../../src/render/fields';
import { hasFlame } from '../volume/flameField';

type Height = (x: number, y: number) => number;

/** A fire is new for this long after it began (s of the simulation): its ember and its landing place are shown. */
export const NEW_FOR_S = 600;
/** A small fire of more burnt cells than this belongs to the fire that everybody sees. */
const SMALL = 80;
/** Most fires drawn, the newest first. */
const MOST = 64;
/** The drawn flight is this many times faster than the simulated one, as the embers in the air are at a distance. */
const FASTER = 14;
const FLY_MIN = 2.2;
const FLY_MAX = 4.5;
const PAUSE = 2.5;
/** The way of the ember stays this far over the ground between its two ends (m). */
const CLEAR = 8;
/** Height over the ground where the ember leaves (m): about the crown of a tree. */
const LEAVES_AT = 15;

/** Numbers for each flight: start (3), rise above the straight way; landing place (3), drawn seconds; offset, period, time the fire began, 0. */
export const FLIGHT_STRIDE = 12;
/** Height over the straight way: the ember rises fast and comes down slowly. The shader uses the same rule. */
export const rise = (u: number): number => {
  const w = Math.pow(u, 0.65);
  return 4 * w * (1 - w);
};

const isNew = (s: SpotFire, to: number): boolean => s.time <= to && to - s.time <= NEW_FOR_S;
const newest = (spots: readonly SpotFire[], to: number): SpotFire[] => spots.filter((s) => s.time <= to).slice(-MOST);

/** The embers that lit a fire. A fire from a burning log (no source, no flight time) has none. */
export function flights(spots: readonly SpotFire[], to: number, heightAt: Height): Float32Array<ArrayBuffer> {
  const out: number[] = [];
  for (const s of newest(spots, to)) {
    if (!isNew(s, to) || s.sourceX === undefined || s.sourceY === undefined || !s.flightTime) continue;
    const za = heightAt(s.sourceX, s.sourceY) + LEAVES_AT;
    const zb = heightAt(s.x, s.y);
    let high = Math.max((s.maxHeightAGL ?? 0) - LEAVES_AT, 10);
    // Over a ridge the straight way of the picture could go through the ground: then it goes just over it.
    for (let i = 2; i <= 18; i++) {
      const u = i / 20;
      const ground = heightAt(s.sourceX + (s.x - s.sourceX) * u, s.sourceY + (s.y - s.sourceY) * u);
      high = Math.max(high, (ground + CLEAR - za - (zb - za) * u) / rise(u));
    }
    const fly = Math.min(FLY_MAX, Math.max(FLY_MIN, s.flightTime / FASTER));
    out.push(s.sourceX, s.sourceY, za, high, s.x, s.y, zb, fly, hash01(s.id, 3) * (fly + PAUSE), fly + PAUSE, s.time, 0);
  }
  return new Float32Array(out);
}

/** A small fire at one moment: middle and size of what has burnt, and how strongly it shines (0: not burning, or part of a larger fire). */
export interface Patch {
  x: number;
  y: number;
  radius: number;
  shine: number;
}

/** The burnt cells that hang together with the cell where the fire began, at time `at`. */
export function patchOf(s: SpotFire, fire: FireField, at: number): Patch {
  const g = fire.grid;
  const none: Patch = { x: s.x, y: s.y, radius: 0, shine: 0 };
  const i = Math.round((s.x - g.x0) / g.cellSize);
  const j = Math.round((s.y - g.y0) / g.cellSize);
  if (s.time > at || i < 0 || j < 0 || i >= g.nx || j >= g.ny) return none;
  const start = j * g.nx + i;
  if (!(fire.arrivalTime[start]! <= at)) return none;
  const seen = new Set([start]);
  const list = [start];
  let sx = 0;
  let sy = 0;
  let burning = 0;
  let older = false;
  for (let n = 0; n < list.length && list.length <= SMALL; n++) {
    const k = list[n]!;
    const a = k % g.nx;
    const b = (k / g.nx) | 0;
    sx += a;
    sy += b;
    if (hasFlame(fire, k, at, at)) burning++;
    // It has met a fire that began before it: that one shines for both.
    if (fire.arrivalTime[k]! < s.time - 1) older = true;
    for (let dj = -1; dj <= 1; dj++) {
      for (let di = -1; di <= 1; di++) {
        const c = a + di;
        const e = b + dj;
        const m = e * g.nx + c;
        if (c < 0 || e < 0 || c >= g.nx || e >= g.ny || seen.has(m) || !(fire.arrivalTime[m]! <= at)) continue;
        seen.add(m);
        list.push(m);
      }
    }
  }
  if (older || list.length > SMALL) return none;
  const n = list.length;
  return { x: g.x0 + (sx / n) * g.cellSize, y: g.y0 + (sy / n) * g.cellSize, radius: g.cellSize * Math.sqrt(n / Math.PI), shine: burning > 0 ? 0.5 + 0.5 * Math.min(1, burning / 6) : 0 };
}

/** Numbers for each mark: place and size at the start of the shown time (4), the same at its end (4), shine at both (2), time the fire began, kind. */
export const MARK_STRIDE = 12;
/** Kinds of marks: the place where the ember landed, and the light of a small fire on what stands around it. */
export const LANDED = 0;
export const LIGHT = 1;
/** Size of the glowing place where an ember landed (m): much less than one cell, which the fire has reached there. */
const LANDED_SIZE = 2.5;

export function marks(spots: readonly SpotFire[], fire: FireField, from: number, to: number, heightAt: Height): Float32Array<ArrayBuffer> {
  const out: number[] = [];
  for (const s of newest(spots, to)) {
    if (isNew(s, to)) {
      const z = heightAt(s.x, s.y);
      out.push(s.x, s.y, z, LANDED_SIZE, s.x, s.y, z, LANDED_SIZE, 1, 1, s.time, LANDED);
    }
    const a = patchOf(s, fire, from);
    const b = patchOf(s, fire, to);
    if (a.shine === 0 && b.shine === 0) continue;
    // A fire that has just joined another fades where it was.
    const p = b.shine > 0 ? b : { ...a, shine: 0 };
    const q = a.shine > 0 ? a : { ...b, shine: 0 };
    out.push(q.x, q.y, heightAt(q.x, q.y), q.radius, p.x, p.y, heightAt(p.x, p.y), p.radius, q.shine, p.shine, s.time, LIGHT);
  }
  return new Float32Array(out);
}
