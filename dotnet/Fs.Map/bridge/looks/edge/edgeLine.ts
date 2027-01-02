/**
 * Where the edge of the fire is now: the line on which the time of arrival equals the shown time. The times are those that today's
 * ground draws its own line from (src/render/fields.ts, arrivalTexture), so both lie in one place. Between two cells, one reached and
 * one not, lies a crossing. Straight strokes from crossing to crossing would have hard corners that the simulation does not have, so the
 * line is a row of arcs: one for each crossing, from the middle of the stroke before it to the middle of the next one, bent towards it.
 * The arc stays within a third of a cell of the crossing (0.28 at most). Pure: it reads the fire and writes nothing back.
 */
import { BurnState, type FireField } from '../../../../../src/core/types';

/** From this value on a time of arrival means "never". */
const NEVER = 1e29;
/** Towards a cell that never burns, today's ground lets the edge move for this long (s) ... */
const STOP_S = 600;
/** ... and here it stops at the border between the two cells. */
const BORDER = 0.5;
/**
 * A cell that should have caught fire by now but has not: today's ground says "any second", so the edge would close to a point on its
 * middle, and a row of such cells would show as a stray line inside the burnt ground. The edge stops here instead, and they show as what
 * they are, a place that has not burnt.
 */
const OVERDUE = 0.7;
/** Today's ground gives such a cell the time of the snapshot and one second more. */
const ANY_SECOND = 1.5;
/** A front that crosses a cell needs this many times as long as its rate of spread says before it counts as stopped: the rate changes on the way. */
const PATIENCE = 1.5;
/** Slower than this (m/s) nothing spreads. Today's ground takes the same least rate. */
const LEAST_ROS = 0.005;

/** Numbers of one arc: its start, the crossing that it bends towards, its end (each east, north), and how active the fire is at the three (0 to 1). */
export const ARC = 9;

/** The corners of a square of four cells, one after the other round it, and the side between each and the next. */
const CORNERS = [[0, 0], [1, 0], [1, 1], [0, 1]] as const; // prettier-ignore

export class EdgeLine {
  /** `count` arcs of ARC numbers each. */
  data = new Float32Array(64 * ARC);
  count = 0;
  private fire: FireField | null = null;
  private arrival: ArrayLike<number> = [];
  /** Squares that the edge can cross between the two times of the snapshot. */
  private squares: number[] = [];
  private until = 0;
  private readonly crossing = new Float64Array(16);
  /** For each side between two cells the arc that belongs to it, or -1; and which sides have one now. */
  private arcOf = new Int32Array(0);
  private used: number[] = [];
  private ends = new Uint8Array(64);

  /** A new snapshot: `arrival` is the picture of arrival times of today's ground, `from` and `to` the times that are shown with it. */
  take(fire: FireField | null, arrival: ArrayLike<number> | null, from: number, to: number): void {
    this.squares = [];
    this.count = 0;
    this.fire = fire;
    if (!fire || !arrival || arrival.length !== fire.grid.nx * fire.grid.ny) {
      this.fire = null;
      return;
    }
    this.arrival = arrival;
    this.until = to;
    if (this.arcOf.length !== arrival.length * 2) {
      this.arcOf = new Int32Array(arrival.length * 2).fill(-1);
      this.used = [];
    }
    const { nx, ny } = fire.grid;
    for (let j = 0; j < ny - 1; j++) {
      for (let k = j * nx, end = k + nx - 1; k < end; k++) {
        const a = arrival[k]!;
        const b = arrival[k + 1]!;
        const c = arrival[k + nx]!;
        const d = arrival[k + nx + 1]!;
        // Most squares have not burnt at all: out of the way first.
        if (a > to && b > to && c > to && d > to) continue;
        if (a > from || b > from || c > from || d > from) this.squares.push(k);
      }
    }
  }

  /** The edge at this time. */
  at(time: number): void {
    this.count = 0;
    for (const side of this.used) this.arcOf[side] = -1;
    this.used = [];
    if (!this.fire) return;
    const { nx } = this.fire.grid;
    const { arrival, crossing } = this;
    for (const k of this.squares) {
      const cell = [k, k + 1, k + nx + 1, k + nx] as const;
      let found = 0;
      for (let side = 0; side < 4; side++) {
        const p = cell[side]!;
        const q = cell[(side + 1) & 3]!;
        const reached = arrival[p]! <= time;
        if (reached === arrival[q]! <= time) continue;
        const [inside, outside] = reached ? [p, q] : [q, p];
        const part = this.part(inside, outside, time);
        const u = reached ? part : 1 - part;
        const [ax, ay] = CORNERS[side]!;
        const [bx, by] = CORNERS[(side + 1) & 3]!;
        crossing[found * 4] = ax + (bx - ax) * u;
        crossing[found * 4 + 1] = ay + (by - ay) * u;
        crossing[found * 4 + 2] = this.active(inside, outside, time) ? 1 : 0;
        // Sides that run east have even numbers, sides that run north odd ones: the squares on both sides find the same number.
        crossing[found * 4 + 3] = side & 1 ? 2 * Math.min(p, q) + 1 : 2 * Math.min(p, q);
        found++;
      }
      if (found === 2) this.add(k, 0, 1);
      else if (found === 4) {
        // Two reached cells that touch at a corner only: a line round each of them.
        if (arrival[k]! <= time) (this.add(k, 3, 0), this.add(k, 1, 2));
        else (this.add(k, 0, 1), this.add(k, 2, 3));
      }
    }
    // At the border of the map a line can end at a crossing: a straight stroke up to it.
    const { data } = this;
    for (let i = 0; i < this.count; i++) {
      if (this.ends[i] !== 1) continue;
      const o = i * ARC;
      for (const [start, middle, end] of [[0, 2, 4], [1, 3, 5], [6, 7, 8]] as const) {
        data[o + end] = data[o + middle]!;
        data[o + middle] = (data[o + start]! + data[o + middle]!) / 2;
      }
    }
  }

  /** How far the edge has come from the middle of a reached cell to the middle of the next one, 0 to 1. */
  private part(inside: number, outside: number, time: number): number {
    const from = this.arrival[inside]!;
    const to = this.arrival[outside]!;
    if (to >= NEVER) return Math.min(BORDER, (time - from) / STOP_S);
    const part = (time - from) / (to - from);
    return to > this.until && to < this.until + ANY_SECOND ? Math.min(OVERDUE, part) : part;
  }

  /** The fire is active here: the reached cell burns, or the front is still on its way to the next one. */
  private active(inside: number, outside: number, time: number): boolean {
    const { burnState, ros, grid } = this.fire!;
    if (burnState[inside] === BurnState.Burning) return true;
    if (burnState[outside] === BurnState.NonFlammable || ros[inside]! < LEAST_ROS) return false;
    return time - this.arrival[inside]! < (PATIENCE * grid.cellSize) / ros[inside]!;
  }

  /** The stroke between two crossings of a square, given as their places in `crossing`: its middle is the end of the arcs of both. */
  private add(k: number, a: number, b: number): void {
    const { nx, x0, y0, cellSize } = this.fire!.grid;
    const c = this.crossing;
    const x = x0 + (k % nx) * cellSize;
    const y = y0 + Math.floor(k / nx) * cellSize;
    const middle = [x + ((c[a * 4]! + c[b * 4]!) / 2) * cellSize, y + ((c[a * 4 + 1]! + c[b * 4 + 1]!) / 2) * cellSize, (c[a * 4 + 2]! + c[b * 4 + 2]!) / 2] as const;
    for (const n of [a, b]) {
      const arc = this.arcAt(c[n * 4 + 3]!, x + c[n * 4]! * cellSize, y + c[n * 4 + 1]! * cellSize, c[n * 4 + 2]!);
      const second = this.ends[arc]!++;
      const o = arc * ARC;
      this.data[o + second * 4] = middle[0];
      this.data[o + second * 4 + 1] = middle[1];
      this.data[o + 6 + second * 2] = middle[2];
    }
  }

  private arcAt(side: number, x: number, y: number, live: number): number {
    const known = this.arcOf[side]!;
    if (known >= 0) return known;
    const arc = this.count++;
    if (this.count * ARC > this.data.length) {
      const data = new Float32Array(this.data.length * 2);
      data.set(this.data);
      this.data = data;
      const ends = new Uint8Array(this.ends.length * 2);
      ends.set(this.ends);
      this.ends = ends;
    }
    this.arcOf[side] = arc;
    this.used.push(side);
    this.ends[arc] = 0;
    this.data[arc * ARC + 2] = x;
    this.data[arc * ARC + 3] = y;
    this.data[arc * ARC + 7] = live;
    return arc;
  }
}
