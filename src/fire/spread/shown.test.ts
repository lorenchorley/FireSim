/**
 * FireSpreadModel.shown(): the fire as it is shown and explained, held to the speed limit `levelSet.rosMaxMs` at the cells an
 * ignition set alight, and the solver's own arrays left alone (what the app shows from it: src/sim/headFireCap.test.ts).
 */
import { describe, expect, it } from 'vitest';
import { FuelType } from '../../core/types';
import { byramConvectiveNumber } from './math';
import { SPREAD_PARAMS } from './params';
import { makeScenario, runScenario, syntheticTerrain, uniformFuel, type Scenario } from './testing';

const CAP = SPREAD_PARAMS.levelSet.rosMaxMs;
const WIND_KMH = 80;

/** Dry heath on a slope that rises to the east, a west wind, and a point ignition; `steepDeg` 35 stores a rate above the limit. */
function lit(steepDeg: number): Scenario {
  const terrain = syntheticTerrain(900, 30, (x) => 800 + Math.tan((steepDeg * Math.PI) / 180) * x);
  const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.Heath), { windKmh: WIND_KMH, windFromDeg: 270, moisturePct: 4 });
  s.model.ignite({ id: 'p', kind: 'point', points: [[-300, 0]], time: 0, radius: 60, origin: 'observed' });
  return s;
}

const over = (s: Scenario): number[] => Array.from(s.model.field.ros.keys()).filter((k) => s.model.field.ros[k]! > CAP);

describe('FireSpreadModel.shown', () => {
  /**
   * What:  the arrays that shown() gives when no stored rate is above the limit.
   * Why:   each picture and each run of the explanations would copy three arrays for nothing.
   * ELI18: Most fires stay below the limit. Then nothing changes and nothing is copied.
   */
  it('shown() gives the solver field itself when no stored rate is above the speed limit', () => {
    // Arrange
    const s = lit(0);
    runScenario(s, 60);
    // Act
    const { field } = s.model.shown();
    // Assert
    expect(field).toBe(s.model.field);
  });

  /**
   * What:  the solver's stored rates before and after shown() is called.
   * Why:   the embers and the fire breaks read them, so a changed value would change the fire.
   * ELI18: The display gets its own copy. The values that the model uses to calculate the fire stay the same.
   */
  it('shown() leaves the stored rates as they are when some are above the speed limit', () => {
    // Arrange
    const s = lit(35);
    runScenario(s, 60);
    const before = s.model.field.ros.slice();
    // Act
    s.model.shown();
    // Assert
    expect(s.model.field.ros).toEqual(before);
  });

  /**
   * What:  the convective number that shown() gives at a front cell whose stored rate is above the limit.
   * Why:   the Convective number tile and the smoke column cards would compare the wind with a speed the fire does not have.
   * ELI18: The convective number compares the heat of the fire with the wind. It uses the speed of the fire. It must use the
   *        speed that the app shows.
   */
  it('shown() gives the convective number of the speed limit when a front cell has a stored rate above it', () => {
    // Arrange
    const s = lit(35);
    runScenario(s, 12);
    const { field, aux } = s.model.shown();
    const front = new Set(aux.front);
    const k = over(s).find((c) => front.has(c))!;
    const az = (field.spreadDir[k]! * Math.PI) / 180;
    const along = s.env.windU[k]! * Math.sin(az) + s.env.windV[k]! * Math.cos(az);
    const expected = byramConvectiveNumber(field.intensity[k]!, along, CAP, s.env.airRho[k]!, s.env.airT[k]!);
    // Act
    const nc = aux.nc[k]!;
    // Assert
    expect(nc / expected).toBeCloseTo(1, 4);
  });

  /**
   * What:  shown() on a model restored from a checkpoint, against the model that made the checkpoint.
   * Why:   after a jump back in time the speed above the limit would come back.
   * ELI18: The app saves the state of the fire. When a person goes back in time, the app loads that state. The speeds shown must
   *        be the same as before.
   */
  it('shown() gives the same rates when the model is restored from a checkpoint', () => {
    // Arrange
    const s = lit(35);
    runScenario(s, 60);
    const cp = s.model.checkpoint();
    const before = s.model.shown().field.ros.slice();
    const fresh = lit(35);
    // Act
    fresh.model.restore(cp);
    // Assert
    expect(fresh.model.shown().field.ros).toEqual(before);
  });
});
