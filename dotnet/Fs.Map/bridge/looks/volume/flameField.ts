/**
 * Where the simulation has flames, as pictures that the flame shader reads. Only values of the fire field go in: the time the
 * fire arrived, the flame height, the intensity and the spread rate. The same rule as today's flames (src/render/fields.ts,
 * flameSites) says which cells burn and how long: so a flame can only stand in a cell that the simulated fire has reached.
 * Pure: no drawing, no write to the fire field.
 */
import { BurnState, type FireField, type FuelMap } from '../../../../../src/core/types';

const MIN_LIFE = 180;
const MAX_LIFE = 1800;
/** Today's flames fade out at 1.35 times their life (src/render/fireLayer.ts). */
export const FADE_OUT = 1.35;
/** Flames of a burnt cell are drawn as long as the model or this rule says, and stand high only this long at one place (s): decoration. */
const HIGH_FOR_S = 45;
/** So deep (in cells) flames get lower and tear towards an edge that the fire does not cross now: its sides and its rear. */
const EDGE = 0.45;
/** Free cells around the burning ones. */
const MARGIN = 2;
/** `near` knows the flames of so many cells around. */
export const NEAR_CELLS = 2;

export interface FlameField {
  /** Cells of the fire grid that have flames at some moment between the two times. 0: nothing else is filled in. */
  cells: number;
  /** Place of the pictures: west edge, south edge, width, height (m). */
  place: [number, number, number, number];
  width: number;
  height: number;
  /** For each texel: arrival (s after `zero`), how long the high flame stands (s), life (s), and 0 outside to 1 inside the burning cells (EDGE). */
  time: Float32Array<ArrayBuffer>;
  /** For each texel: flame height (m), heat 0 to 1, spread rate (m/s), 1 where the fire runs through the crowns. */
  body: Float32Array<ArrayBuffer>;
  /** A coarser picture of the same place: metres that are surely free of flames around a point (0 or less near a burning cell). */
  free: Float32Array<ArrayBuffer>;
  freeW: number;
  freeH: number;
  /** One number for each fire cell of the same place: the highest flame within NEAR_CELLS cells (m), 0 without one. */
  near: Float32Array<ArrayBuffer>;
  nearW: number;
  nearH: number;
  zero: number;
  tallest: number;
  /** Mean heat of the burning cells, 0 to 1. */
  heat: number;
}

const clamp = (v: number, lo: number, hi: number): number => (v < lo ? lo : v > hi ? hi : v);

/** 100 kW/m is 0, 20 000 kW/m is 1: the scale of today's flames. */
export function heatOf(intensity: number): number {
  const t = clamp((Math.log10(Math.max(intensity, 10)) - 2) / 2.3, 0, 1);
  return t * t * (3 - 2 * t);
}

/** How long a burnt cell keeps flames (s), as in flameSites. */
export function flameLife(fire: FireField, k: number, to: number): number {
  const life = clamp((1.3 * fire.grid.cellSize) / Math.max(fire.ros[k]!, 1e-3), MIN_LIFE, MAX_LIFE);
  return fire.burnState[k] === BurnState.Burning ? Math.max(life, to - fire.arrivalTime[k]! + 240) : life;
}

/** True when the cell shows a flame at some moment from `from` to `to`. */
export function hasFlame(fire: FireField, k: number, from: number, to: number): boolean {
  const a = fire.arrivalTime[k]!;
  if (!(a <= to)) return false;
  return fire.burnState[k] === BurnState.Burning || a >= from - FADE_OUT * flameLife(fire, k, to);
}

/** Trees: at least this high (m) and covering at least this part of the ground. */
const TREE_M = 3;
const TREE_COVER = 0.2;

/**
 * True where the simulated fire is in the crowns: there are trees, and the flame is as high as they are, or the model is in its
 * crown phase (3) and the flame reaches half way up. The phase alone is not enough: it is also 3 for flames of one metre under
 * high trees, on the slow sides of a fire whose head is in the crowns.
 */
export function inCrowns(fire: FireField, k: number, fuel: FuelMap | null): boolean {
  if (fuel === null) return false;
  const trees = fuel.canopyHeight[k]!;
  if (trees < TREE_M || fuel.canopyCover[k]! < TREE_COVER) return false;
  return fire.flameHeight[k]! >= (fire.phase[k] === 3 ? 0.5 : 1) * trees;
}

const EMPTY: FlameField = {
  cells: 0, place: [0, 0, 1, 1], width: 1, height: 1, time: new Float32Array(4), body: new Float32Array(4), free: new Float32Array([1e6]), freeW: 1, freeH: 1, near: new Float32Array(1), nearW: 1, nearH: 1, zero: 0, tallest: 0, heat: 0,
};

export function flameField(fire: FireField, from: number, to: number, fuel: FuelMap | null = null, maxSide = 512): FlameField {
  const g = fire.grid;
  const h = g.cellSize;
  const burning: number[] = [];
  let i0 = Infinity;
  let i1 = -1;
  let j0 = Infinity;
  let j1 = -1;
  for (let k = 0; k < g.nx * g.ny; k++) {
    if (!hasFlame(fire, k, from, to)) continue;
    burning.push(k);
    const i = k % g.nx;
    const j = (k / g.nx) | 0;
    if (i < i0) i0 = i;
    if (i > i1) i1 = i;
    if (j < j0) j0 = j;
    if (j > j1) j1 = j;
  }
  if (burning.length === 0) return EMPTY;
  i0 -= MARGIN;
  j0 -= MARGIN;
  const cw = i1 + MARGIN - i0 + 1;
  const ch = j1 + MARGIN - j0 + 1;
  const per = clamp(Math.floor(maxSide / Math.max(cw, ch)), 1, 4);
  const width = cw * per;
  const height = ch * per;
  // Free space at half the size of the pictures: a long front then costs few steps where no flame stands.
  const fine = Math.max(1, per >> 1);
  const time = new Float32Array(width * height * 4);
  const body = new Float32Array(width * height * 4);
  const on = new Uint8Array(cw * ch);
  const onFine = new Uint8Array(cw * fine * ch * fine);
  const near = new Float32Array(cw * ch);
  for (const k of burning) {
    const ci = (k % g.nx) - i0;
    const cj = ((k / g.nx) | 0) - j0;
    on[cj * cw + ci] = 1;
    for (let b = Math.max(0, cj - NEAR_CELLS); b <= Math.min(ch - 1, cj + NEAR_CELLS); b++) {
      for (let a = Math.max(0, ci - NEAR_CELLS); a <= Math.min(cw - 1, ci + NEAR_CELLS); a++) near[b * cw + a] = Math.max(near[b * cw + a]!, fire.flameHeight[k]!);
    }
  }

  let tallest = 0;
  let heat = 0;
  for (const k of burning) {
    const ci = (k % g.nx) - i0;
    const cj = ((k / g.nx) | 0) - j0;
    for (let b = 0; b < fine; b++) onFine.fill(1, (cj * fine + b) * cw * fine + ci * fine, (cj * fine + b) * cw * fine + ci * fine + fine);
    if (fire.flameHeight[k]! > tallest) tallest = fire.flameHeight[k]!;
    heat += heatOf(fire.intensity[k]!);
    for (let b = 0; b < per; b++) {
      for (let a = 0; a < per; a++) {
        // The place inside the cell, in cells from its centre.
        const px = (a + 0.5) / per - 0.5;
        const py = (b + 0.5) / per - 0.5;
        let w = 0;
        let arrival = 0;
        let tall = 0;
        let hot = 0;
        let ros = 0;
        let crown = 0;
        // Each burnt cell near by says when the front that it saw reaches this place; the nearest one counts most.
        for (let dj = -1; dj <= 1; dj++) {
          for (let di = -1; di <= 1; di++) {
            if (!on[(cj + dj) * cw + ci + di]) continue;
            const m = k + dj * g.nx + di;
            const x = px - di;
            const y = py - dj;
            const near = 1 - (x * x + y * y) / 2.25;
            if (near <= 0) continue;
            const f = near * near;
            const r = Math.max(fire.ros[m]!, 1e-3);
            const az = (fire.spreadDir[m]! * Math.PI) / 180;
            arrival += f * (fire.arrivalTime[m]! + clamp(((x * Math.sin(az) + y * Math.cos(az)) * h) / r, -MAX_LIFE, MAX_LIFE));
            tall += f * fire.flameHeight[m]!;
            hot += f * heatOf(fire.intensity[m]!);
            ros += f * r;
            if (inCrowns(fire, m, fuel)) crown += f;
            w += f;
          }
        }
        // How far the next cell without flames is. Where the front has not reached the edge yet, the time of arrival ends the flames.
        let edge = 1;
        const az = (fire.spreadDir[k]! * Math.PI) / 180;
        const speed = Math.max(fire.ros[k]!, 1e-3);
        for (let dj = -1; dj <= 1; dj++) {
          for (let di = -1; di <= 1; di++) {
            if (on[(cj + dj) * cw + ci + di]) continue;
            const ex = di === 0 ? 0 : 0.5 - di * px;
            const ey = dj === 0 ? 0 : 0.5 - dj * py;
            const run = 0.5 * (di * Math.sin(az) + dj * Math.cos(az));
            const short = run > 0 ? run - ((to - fire.arrivalTime[k]!) * speed) / h : 0;
            edge = Math.min(edge, (Math.hypot(ex, ey) + Math.max(0, short)) / EDGE);
          }
        }
        const o = ((cj * per + b) * width + ci * per + a) * 4;
        const life = flameLife(fire, k, to);
        const r = ros / w;
        time[o] = arrival / w - to;
        time[o + 1] = clamp(Math.max(HIGH_FOR_S, (0.6 * h) / per / r), 0, 0.8 * life);
        time[o + 2] = life;
        time[o + 3] = Math.max(edge, 0.02);
        body[o] = tall / w;
        body[o + 1] = hot / w;
        body[o + 2] = r;
        body[o + 3] = crown / w;
      }
    }
  }
  // Beside a burning cell the values go on for one texel: the card blends neighbours, and must not blend with zeros.
  spreadEdge(time, body, width, height);
  return {
    cells: burning.length,
    place: [g.x0 + (i0 - 0.5) * h, g.y0 + (j0 - 0.5) * h, cw * h, ch * h],
    width, height, time, body, free: freeSpace(onFine, cw * fine, ch * fine, h / fine), freeW: cw * fine, freeH: ch * fine, near, nearW: cw, nearH: ch, zero: to, tallest, heat: heat / burning.length,
  };
}

const NEAR_X = [1, -1, 0, 0, 1, 1, -1, -1];
const NEAR_Y = [0, 0, 1, -1, 1, -1, 1, -1];

function spreadEdge(time: Float32Array, body: Float32Array, w: number, h: number): void {
  for (let j = 0; j < h; j++) {
    for (let i = 0; i < w; i++) {
      const o = (j * w + i) * 4;
      if (time[o + 3] !== 0) continue;
      for (let s = 0; s < 8; s++) {
        const a = i + NEAR_X[s]!;
        const b = j + NEAR_Y[s]!;
        if (a < 0 || b < 0 || a >= w || b >= h) continue;
        const q = (b * w + a) * 4;
        if (time[q + 3] === 0) continue;
        for (let c = 0; c < 3; c++) time[o + c] = time[q + c]!;
        for (let c = 0; c < 4; c++) body[o + c] = body[q + c]!;
        break;
      }
    }
  }
}

/** Metres around each cell that surely hold no burning cell. */
export function freeSpace(on: Uint8Array, w: number, h: number, cell: number): Float32Array<ArrayBuffer> {
  const d = new Float32Array(w * h).fill(1e6);
  const D = Math.SQRT2;
  const at = (i: number, j: number): number => (i < 0 || j < 0 || i >= w || j >= h ? 1e6 : d[j * w + i]!);
  for (let k = 0; k < d.length; k++) if (on[k]) d[k] = 0;
  for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) d[j * w + i] = Math.min(d[j * w + i]!, at(i - 1, j) + 1, at(i, j - 1) + 1, at(i - 1, j - 1) + D, at(i + 1, j - 1) + D);
  for (let j = h - 1; j >= 0; j--) for (let i = w - 1; i >= 0; i--) d[j * w + i] = Math.min(d[j * w + i]!, at(i + 1, j) + 1, at(i, j + 1) + 1, at(i + 1, j + 1) + D, at(i - 1, j + 1) + D);
  // The sum of steps is up to 8 % longer than the straight way; both ends lie anywhere in their cells, half a diagonal each. The
  // card blends four neighbours: a place between them is at most half a diagonal from them on average, so the blend is safe too.
  for (let k = 0; k < d.length; k++) d[k] = (d[k]! * 0.92 - D) * cell;
  return d;
}
