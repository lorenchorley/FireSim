// Stands in for src/fuel/fuelMap in the golden build of fuelCache.ts: the parameters of each cell are given as data.
import type { CellFuelParams, FuelMap } from '../../../../src/core/types';

export const makeCellFuelParams = (): CellFuelParams => ({}) as CellFuelParams;
export const fuelParamsInto = (fuel: FuelMap, k: number, out: CellFuelParams): CellFuelParams =>
  Object.assign(out, (fuel as unknown as { params: CellFuelParams[] }).params[k]);
