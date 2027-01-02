/** H18: where the wind has something to move, from the map of fuels and the simulated fire. Pure. */
import type { FireField, FuelMap } from '../../../../../src/core/types';
import { Country, countryOf } from './country';

/** For each cell of the map of fuels: open grass, trees that can lose leaves, dry open ground; 0 to 255, and a fourth value without use. Nothing of them is left where the fire has been. */
export function windPlaces(fuel: FuelMap, fire: FireField | null, time: number): Uint8Array<ArrayBuffer> {
  const { nx, ny, cellSize, x0, y0 } = fuel.grid;
  const out = new Uint8Array(nx * ny * 4);
  const f = fire?.grid;
  for (let k = 0; k < nx * ny; k++) {
    if (f) {
      const i = Math.round((x0 + (k % nx) * cellSize - f.x0) / f.cellSize);
      const j = Math.round((y0 + Math.floor(k / nx) * cellSize - f.y0) / f.cellSize);
      if (i >= 0 && j >= 0 && i < f.nx && j < f.ny && fire.arrivalTime[j * f.nx + i]! <= time) continue;
    }
    const country = countryOf(fuel.type[k]!);
    if (country === Country.Other) continue;
    const cover = Math.min(1, Math.max(0, fuel.canopyCover[k]!));
    const open = (country === Country.Grass ? 1 : country === Country.Heath ? 0.35 : country === Country.Dry ? 0.5 : 0) * (1 - cover);
    const dust = country === Country.Wet ? 0 : (1 - cover) * (country === Country.Heath ? 0.4 : 0.9);
    out.set([open * 255, Math.min(1, cover * 1.6) * 255, dust * 255, 255], k * 4);
  }
  return out;
}
