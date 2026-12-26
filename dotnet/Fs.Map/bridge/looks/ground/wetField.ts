/**
 * How wet the rain has made burnt ground, 0 to 1, out of the simulation (J13). Pure.
 * The moisture model leaves a burnt cell at the value it had when the fire came, so it says nothing about burnt ground. Its rain falls
 * evenly on the whole map: the mean of the cells that have not burnt says how much of it has reached the ground, and it dries as the
 * model says. Dry air, night and dew move this moisture only so far; what lies above WET_FROM comes from rain.
 */
import type { FireField } from '../../../../../src/core/types';

/** Mean moisture of the dead fuel (%) from which wet ground shows, and at which it is fully wet. */
export const WET_FROM = 32;
export const WET_FULL = 60;

export function wetness(fire: FireField, moisture: ArrayLike<number>, time: number): number {
  let sum = 0;
  let n = 0;
  for (let k = 0; k < moisture.length; k++) {
    // Water, rock and houses have no fuel and the moisture 0.
    if (!(moisture[k]! > 0) || fire.arrivalTime[k]! <= time) continue;
    sum += moisture[k]!;
    n++;
  }
  return n > 0 ? Math.min(1, Math.max(0, (sum / n - WET_FROM) / (WET_FULL - WET_FROM))) : 0;
}
