/**
 * Where the edge of the fire is now, as short straight pieces: the line on which the time of arrival equals the shown time. The
 * times are those that today's ground draws its own line from (src/render/fields.ts, arrivalTexture), so both lie in one place.
 * Each end of a piece also says whether the fire is active there. Pure: it reads the fire and writes nothing back.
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

/** Numbers of one piece: from east, north, to east, north, active at the start, active at the end (0 or 1). */
export const PIECE = 6;

/** The corners of a square of four cells, one after the other round it, and the side between each and the next. */
const CORNERS = [[0, 0], [1, 0], [1, 1], [0, 1]] as const; // prettier-ignore

export class EdgeLine {
  /** `count` pieces of PIECE numbers each. */
  data = new Float32Array(64 * PIECE);
  count = 0;
  private fire: FireField | null = null;
  private arrival: ArrayLike<number> = [];
  /** Squares that the edge can cross between the two times of the snapshot. */
  private squares: number[] = [];
  private until = 0;
  private readonly crossing = new Float64Array(12);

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

  /** The pieces of the edge at this time. */
  at(time: number): void {
    this.count = 0;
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
        crossing[found * 3] = ax + (bx - ax) * u;
        crossing[found * 3 + 1] = ay + (by - ay) * u;
        crossing[found * 3 + 2] = this.active(inside, outside, time) ? 1 : 0;
        found++;
      }
      if (found === 2) this.add(k, 0, 1);
      else if (found === 4) {
        // Two reached cells that touch at a corner only: a line round each of them.
        if (arrival[k]! <= time) (this.add(k, 3, 0), this.add(k, 1, 2));
        else (this.add(k, 0, 1), this.add(k, 2, 3));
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

  private add(k: number, a: number, b: number): void {
    const { nx, x0, y0, cellSize } = this.fire!.grid;
    if ((this.count + 1) * PIECE > this.data.length) {
      const more = new Float32Array(this.data.length * 2);
      more.set(this.data);
      this.data = more;
    }
    const x = x0 + (k % nx) * cellSize;
    const y = y0 + Math.floor(k / nx) * cellSize;
    const c = this.crossing;
    this.data.set([x + c[a * 3]! * cellSize, y + c[a * 3 + 1]! * cellSize, x + c[b * 3]! * cellSize, y + c[b * 3 + 1]! * cellSize, c[a * 3 + 2]!, c[b * 3 + 2]!], this.count * PIECE);
    this.count++;
  }
}
