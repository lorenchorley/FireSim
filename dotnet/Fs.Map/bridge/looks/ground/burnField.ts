/**
 * What the fire left in each cell, as numbers from 0 to 1 that the ground shader reads: how much of the cell is seen from above
 * as brown crowns and as green crowns, how much fuel is gone, and whether the simulation still counts it as burning.
 * Only the fire field and the fuel map go in. Pure: no drawing, no write to either.
 */
import { HEAT_YIELD_KJ_PER_KG } from '../../../../../src/core/physics';
import { BurnState, type FireField, type FuelMap } from '../../../../../src/core/types';

/** Fuel gone that counts as 1 (kg/m2): 30 t/ha, more than any fuel type of the model loses. */
const MOST_FUEL = 3;
/** The lower edge of a crown, as a part of the height of the tree. The fuel map does not have it: an assumption. */
const CROWN_BASE = 0.5;

export interface BurnField {
  /** For each cell of the fire grid: brown crowns, green crowns, fuel gone, still burning (0 to 255 for 0 to 1). */
  data: Uint8Array<ArrayBuffer>;
  /** Today's bytes for the trees (fields.ts, fireAuxTexture), with the crown state of `crowns` in place of the phase of the spread model. */
  aux: Uint8Array<ArrayBuffer>;
  burnt: number;
  burning: number;
}

const clamp01 = (v: number): number => (v < 0 ? 0 : v > 1 ? 1 : v);
const smooth = (a: number, b: number, v: number): number => {
  const t = clamp01((v - a) / (b - a));
  return t * t * (3 - 2 * t);
};

/** Fuel that the fire took (kg/m2), from Byram: intensity = heat yield x fuel x spread rate. */
export function fuelGone(intensity: number, ros: number): number {
  return intensity > 0 && ros > 0 ? intensity / (HEAT_YIELD_KJ_PER_KG * ros) : 0;
}

/** Height (m) up to which the heat kills leaves: Van Wagner (1973), the 2/3 power of the intensity, for still air of about 25 degrees. */
export function scorchHeight(intensity: number): number {
  return 0.148 * Math.pow(Math.max(intensity, 0), 2 / 3);
}

/** Parts of the crowns (sum 1) that are gone, brown and green. Flames as tall as the tree take the crown; heat alone turns it brown. */
export function crowns(intensity: number, flameHeight: number, treeHeight: number): { gone: number; brown: number; green: number } {
  const gone = smooth(0.7, 1.3, flameHeight / treeHeight);
  const low = CROWN_BASE * treeHeight;
  const killed = clamp01((scorchHeight(intensity) - low) / (treeHeight - low));
  return { gone, brown: (1 - gone) * killed, green: (1 - gone) * (1 - killed) };
}

export function burnField(fire: FireField, fuel: FuelMap | null, time: number): BurnField {
  const { nx, ny } = fire.grid;
  const n = nx * ny;
  const data = new Uint8Array(n * 4);
  const aux = new Uint8Array(n * 4);
  const known = fuel !== null && fuel.grid.nx === nx && fuel.grid.ny === ny;
  let burnt = 0;
  let burning = 0;
  for (let k = 0; k < n; k++) {
    const o = k * 4;
    aux[o] = fire.burnState[k]!;
    aux[o + 1] = fire.phase[k]!;
    aux[o + 2] = fire.driver[k]!;
    aux[o + 3] = Math.min(255, Math.round(fire.flameHeight[k]! * 4));
    if (!(fire.arrivalTime[k]! <= time)) continue;
    burnt++;
    const tall = known ? fuel.canopyHeight[k]! : 0;
    if (tall > 2) {
      const c = crowns(fire.intensity[k]!, fire.flameHeight[k]!, tall);
      const cover = clamp01(fuel!.canopyCover[k]!);
      data[o] = Math.round(255 * cover * c.brown);
      data[o + 1] = Math.round(255 * cover * c.green);
      // The trees of today know three states: bare (3), brown (2), half brown (1).
      aux[o + 1] = c.gone > 0.5 ? 3 : c.brown > c.green ? 2 : 1;
    }
    data[o + 2] = Math.round(255 * clamp01(fuelGone(fire.intensity[k]!, fire.ros[k]!) / MOST_FUEL));
    if (fire.burnState[k] === BurnState.Burning) {
      data[o + 3] = 255;
      burning++;
    }
  }
  spreadEdge(data, fire, time, nx, ny);
  return { data, aux, burnt, burning };
}

/** The card blends neighbours. A cell beside the burnt ones takes the values of one of them, so that no edge is blended with zeros. */
function spreadEdge(data: Uint8Array, fire: FireField, time: number, nx: number, ny: number): void {
  const reached = (k: number): boolean => fire.arrivalTime[k]! <= time;
  for (let j = 0; j < ny; j++) {
    for (let i = 0; i < nx; i++) {
      const k = j * nx + i;
      if (reached(k)) continue;
      search: for (let dj = -1; dj <= 1; dj++) {
        for (let di = -1; di <= 1; di++) {
          if (i + di < 0 || j + dj < 0 || i + di >= nx || j + dj >= ny || !reached(k + dj * nx + di)) continue;
          data.copyWithin(k * 4, (k + dj * nx + di) * 4, (k + dj * nx + di) * 4 + 4);
          break search;
        }
      }
    }
  }
}
