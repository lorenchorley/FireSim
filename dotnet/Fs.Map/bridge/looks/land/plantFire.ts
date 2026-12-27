/**
 * What the simulated fire does to each placed plant, from the cell of ground under it: when the fire came there, how high its flames
 * were, and what it left of the crown (gone, brown or green), by the rule of the burnt ground (ground/burnField.ts): from above and
 * from afar both show the same share of black, brown and green. A plant stands where today's placement puts it (decoration); its state is only what is
 * computed here. Pure: reads the fire field, writes nothing to it.
 */
import { BurnState, type FireField, type FuelMap } from '../../../../../src/core/types';
import { crowns, scorchHeight } from '../ground/burnField';

/** No fire has come here. */
export const NEVER = 1e9;
/** What is left of the crown. */
export const Crown = { Green: 1, Brown: 2, Gone: 3 } as const;
/** Values for each plant: arrival (s), flame height (m), Crown (0: no fire), height (m) up to which the heat kills leaves. */
export const FIRE_VALUES = 4;

/** What the plants are: `stride` numbers for each in both lists. */
export interface PlantPlaces {
  count: number;
  stride: number;
  /** East, north, ground, height. */
  places: Float32Array;
  /** Width, two numbers of chance from 0 to 1, kind. */
  shapes: Float32Array;
}

/** Fills `out` (FIRE_VALUES for each plant). Returns how many plants the fire has reached. */
export function plantFire(fire: FireField | null, fuel: FuelMap | null, plants: PlantPlaces, out: Float32Array): number {
  const { count, stride, places, shapes } = plants;
  let reached = 0;
  if (!fire) {
    for (let i = 0; i < count; i++) out.set([NEVER, 0, 0, 0], i * FIRE_VALUES);
    return 0;
  }
  const g = fire.grid;
  const h = g.cellSize;
  const known = fuel !== null && fuel.grid.nx === g.nx && fuel.grid.ny === g.ny;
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
    const chance = shapes[i * stride + 1]!;
    // The height of the trees in the cell, as the ground takes it; which single tree is gone, brown or green is chance.
    // The crown takes the state of this cell or of one beside it, each as often as the ground mixes them (a linear read of the same
    // values): the border between brown and black forest is then ragged as in nature, and not the edge of a cell.
    const di = Math.round(u + (part(chance * 7.31) - 0.5)) - ci;
    const dj = Math.round(v + (part(chance * 13.7 + shapes[i * stride + 2]!) - 0.5)) - cj;
    const beside = k + dj * g.nx + di;
    const s = ci + di >= 0 && ci + di < g.nx && cj + dj >= 0 && cj + dj < g.ny && burnt(fire, beside) ? beside : k;
    const tall = known && fuel.canopyHeight[s]! > 2 ? fuel.canopyHeight[s]! : places[i * stride + 3]!;
    const c = crowns(fire.intensity[s]!, fire.flameHeight[s]!, tall);
    out[o + 2] = chance < c.gone ? Crown.Gone : chance < c.gone + c.brown ? Crown.Brown : Crown.Green;
    out[o + 3] = scorchHeight(fire.intensity[s]!);
    reached++;
  }
  return reached;
}

const part = (v: number): number => v - Math.floor(v);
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
