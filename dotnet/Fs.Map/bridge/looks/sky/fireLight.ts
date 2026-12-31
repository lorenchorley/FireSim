/** Where the fire burns now, for its light on smoke and cloud: the nearest flames to the eye (G10) and the middle and power of all (J3). Pure. */
import type { FireField } from '../../../../../src/core/types';

/** A cell counts as burning for so many seconds after the fire has reached it. */
const BURNS_S = 600;

export interface FireLight {
  /** Middle of what burns, weighted by its power (local metres). */
  x: number;
  y: number;
  /** Power of all burning cells (MW): simulated intensity times the width of a cell. */
  power: number;
  /** x and y of the burning cells, one after the other. */
  cells: Float32Array;
}

export function fireLight(fire: FireField, time: number): FireLight | null {
  const { grid: g, arrivalTime, intensity } = fire;
  const cells: number[] = [];
  let sum = 0;
  let sx = 0;
  let sy = 0;
  for (let k = 0; k < arrivalTime.length; k++) {
    const since = time - arrivalTime[k]!;
    if (!(since >= 0 && since < BURNS_S)) continue;
    const x = g.x0 + (k % g.nx) * g.cellSize;
    const y = g.y0 + Math.floor(k / g.nx) * g.cellSize;
    // The front moves on: what it leaves gives less and less light.
    const p = ((intensity[k]! * g.cellSize) / 1000) * (1 - since / BURNS_S);
    cells.push(x, y);
    sum += p;
    sx += x * p;
    sy += y * p;
  }
  return sum > 0 ? { x: sx / sum, y: sy / sum, power: sum, cells: Float32Array.from(cells) } : null;
}

export function nearestFire(f: FireLight, x: number, y: number): [number, number] {
  let best = Infinity;
  let at: [number, number] = [f.x, f.y];
  for (let i = 0; i < f.cells.length; i += 2) {
    const d = (f.cells[i]! - x) ** 2 + (f.cells[i + 1]! - y) ** 2;
    if (d >= best) continue;
    best = d;
    at = [f.cells[i]!, f.cells[i + 1]!];
  }
  return at;
}
