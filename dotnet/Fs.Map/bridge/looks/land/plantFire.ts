/**
 * What the simulated fire does to each placed plant, from the cell of ground under it: when the fire came there, how high its flames
 * were, and whether it was a crown fire. A plant stands where today's placement puts it (decoration); its state is only what is
 * computed here. Pure: reads the fire field, writes nothing to it.
 */
import { BurnState, type FireField } from '../../../../../src/core/types';

/** No fire has come here. */
export const NEVER = 1e9;
/** Values for each plant: arrival (s), flame height (m), Vesta phase 0 to 3, intensity (kW/m). */
export const FIRE_VALUES = 4;

/** Fills `out` (FIRE_VALUES for each plant) for plants at `places` (`stride` numbers each, east and north first). Returns how many plants the fire has reached. */
export function plantFire(fire: FireField | null, places: Float32Array, count: number, stride: number, out: Float32Array): number {
  let reached = 0;
  if (!fire) {
    for (let i = 0; i < count; i++) out.set([NEVER, 0, 0, 0], i * FIRE_VALUES);
    return 0;
  }
  const g = fire.grid;
  const h = g.cellSize;
  for (let i = 0; i < count; i++) {
    const o = i * FIRE_VALUES;
    out[o] = NEVER;
    out[o + 1] = out[o + 2] = out[o + 3] = 0;
    const u = (places[i * stride]! - g.x0) / h;
    const v = (places[i * stride + 1]! - g.y0) / h;
    const ci = Math.round(u);
    const cj = Math.round(v);
    if (ci < 0 || cj < 0 || ci >= g.nx || cj >= g.ny) continue;
    const k = cj * g.nx + ci;
    // Only a cell that the fire has reached: a plant beside the fire stays green.
    if (!burnt(fire, k)) continue;
    out[o] = arrivalAt(fire, k, u - ci, v - cj);
    out[o + 1] = fire.flameHeight[k]!;
    out[o + 2] = fire.phase[k]!;
    out[o + 3] = fire.intensity[k]!;
    reached++;
  }
  return reached;
}

const burnt = (fire: FireField, k: number): boolean => fire.burnState[k] !== BurnState.Unburnt && Number.isFinite(fire.arrivalTime[k]!);

/**
 * When the front passed a place inside a burnt cell: each burnt cell around says when the front that it saw gets there, the nearest
 * counts most. The same rule as the flames with volume (volume/flameField.ts), so that a plant burns when the flames stand at it.
 * Never earlier than the first of these cells.
 */
function arrivalAt(fire: FireField, k: number, px: number, py: number): number {
  const g = fire.grid;
  let sum = 0;
  let all = 0;
  let first = Infinity;
  for (let dj = -1; dj <= 1; dj++) {
    for (let di = -1; di <= 1; di++) {
      const i = (k % g.nx) + di;
      const m = k + dj * g.nx + di;
      if (i < 0 || i >= g.nx || m < 0 || m >= g.nx * g.ny || !burnt(fire, m)) continue;
      const x = px - di;
      const y = py - dj;
      const near = 1 - (x * x + y * y) / 2.25;
      if (near <= 0) continue;
      const az = (fire.spreadDir[m]! * Math.PI) / 180;
      const way = ((x * Math.sin(az) + y * Math.cos(az)) * g.cellSize) / Math.max(fire.ros[m]!, 1e-3);
      const f = near * near;
      sum += f * (fire.arrivalTime[m]! + Math.min(1800, Math.max(-1800, way)));
      all += f;
      first = Math.min(first, fire.arrivalTime[m]!);
    }
  }
  return Math.max(first, sum / all);
}
