/**
 * The speeds, intensities and flame heights that the app shows stay at or below the solver's speed limit
 * (SPREAD_PARAMS.levelSet.rosMaxMs, 6 m/s) at the cells an ignition set alight too. The front itself was always held to it;
 * the rate stored at an ignition cell is the head rate of the fuel model and is not (fuzz case F1 of the 0.10.0 validity work).
 */
import { beforeAll, describe, expect, it } from 'vitest';
import { FuelType, type FireField, type SimSnapshot } from '../core/types';
import { cellAt } from '../core/grid';
import { SPREAD_PARAMS, type FireSpreadModel } from '../fire/spread';
import { Simulation } from './simulation';
import { synth } from './validation/harness';

const CAP = SPREAD_PARAMS.levelSet.rosMaxMs;

/** Dry heath on a 35° slope that rises to the east, a strong west wind, and a line lit along the contour. */
const scenario = synth({
  extent: 900,
  cellSize: 30,
  elevation: (x) => 800 + Math.tan((35 * Math.PI) / 180) * x,
  fuelType: FuelType.Heath,
  windKmh: 80,
  windFromDeg: 270,
  duration: 600,
  ignitions: [{ id: 'l', kind: 'line', points: [[-300, -200], [-300, 200]], time: 0, origin: 'observed' }],
  options: { embers: false, coupling: 0, seed: 3 },
});

/** The solver's own arrays, which are not held to the limit. */
const solverField = (sim: Simulation): FireField => (sim as unknown as { fire: FireSpreadModel }).fire.field;
const highest = (a: ArrayLike<number>): number => Array.from(a).reduce((m, v) => (v > m ? v : m), 0);

function run(): { sim: Simulation; snaps: SimSnapshot[] } {
  const snaps: SimSnapshot[] = [];
  const sim = new Simulation(scenario, { tier: 'fast', testHooks: { moisture: (m) => void m.fill(4) }, hooks: { snapshot: (s) => void snaps.push(s) } });
  sim.spinUp();
  for (let t = 60; t <= 300; t += 60) sim.advance(t);
  return { sim, snaps };
}

describe('Speeds shown at ignition cells', () => {
  let sim: Simulation;
  let snaps: SimSnapshot[];
  /** An ignition cell whose stored rate is above the limit, and its place. */
  let lit = -1;
  let at: [number, number] = [0, 0];

  beforeAll(() => {
    ({ sim, snaps } = run());
    lit = solverField(sim).ros.findIndex((r) => r > CAP);
    const g = scenario.terrain.grid;
    at = [g.x0 + (lit % g.nx) * g.cellSize, g.y0 + Math.floor(lit / g.nx) * g.cellSize];
  });

  /**
   * What:  the scenario of this file: the solver stores a rate above the limit at a cell that the ignition set alight.
   * Why:   the other tests here would pass without testing anything if the scenario stopped giving such a cell.
   * ELI18: The other tests need a very fast fire. This test makes sure that the fire is fast enough.
   */
  it('the solver stores a rate above the speed limit when a line is lit on steep ground in a strong wind', () => {
    // Arrange
    const f = solverField(sim);
    // Act
    const over = Array.from(f.ros.keys()).filter((k) => f.ros[k]! > CAP);
    // Assert
    expect([over.length > 0, over.every((k) => f.arrivalTime[k] === 0), cellAt(scenario.terrain.grid, at[0], at[1])]).toEqual([true, true, lit]);
  });

  /**
   * What:  the Head fire figure at every picture of a line lit on steep heath in a strong wind.
   * Why:   the tile would again show a speed that the fire in the model cannot have (28.2 m/s against 6 m/s in one case).
   * ELI18: The model has a speed limit for the fire. The Head fire tile must obey this limit. This test lights a very fast fire
   *        and reads the tile.
   */
  it('SimStats.headRos stays at or below the speed limit when a line is lit on steep ground in a strong wind (finding F1)', () => {
    // Arrange
    const pictures = snaps;
    // Act
    const heads = pictures.map((s) => s.stats.headRos);
    // Assert
    expect(Math.max(...heads)).toBeLessThanOrEqual(CAP);
  });

  /**
   * What:  the speed of every cell in every picture (the Spread rate map, the desktop link and the statistics read it).
   * Why:   the map would show a speed above the limit at the line that was lit.
   * ELI18: Each picture holds a speed for each cell. No speed in a picture can be above the limit.
   */
  it('SimSnapshot.fire.ros stays at or below the speed limit when a line is lit on steep ground in a strong wind', () => {
    // Arrange
    const pictures = snaps;
    // Act
    const fastest = pictures.map((s) => highest(s.fire.ros));
    // Assert
    expect(Math.max(...fastest)).toBeLessThanOrEqual(CAP);
  });

  /**
   * What:  the intensity shown at an ignition cell, against the solver's own value scaled to the speed limit.
   * Why:   the map and the Max intensity tile would show the heat of a speed that is no longer shown.
   * ELI18: A fast fire gives more heat than a slow fire. When the picture shows the limit speed, it must show the heat for the
   *        limit speed too.
   */
  it('SimSnapshot.fire.intensity is the intensity at the speed limit when the stored rate is above it', () => {
    // Arrange
    const f = solverField(sim);
    const atLimit = (f.intensity[lit]! * CAP) / f.ros[lit]!; // heath: the intensity is in proportion to the speed
    // Act
    const shown = snaps.at(-1)!.fire.intensity[lit]!;
    // Assert
    expect(shown / atLimit).toBeCloseTo(1, 5);
  });

  /**
   * What:  the speed that "Why here?" gives at an ignition cell.
   * Why:   the panel would name a speed above the limit, and disagree with the map and the tile.
   * ELI18: A person can tap the place where the fire started. The panel must not show a speed above the limit there.
   */
  it('Simulation.explain gives a rate at or below the speed limit when the place is an ignition cell', () => {
    // Arrange
    const [x, y] = at;
    // Act
    const why = sim.explain(x, y);
    // Assert
    expect(why.ros).toBe(CAP);
  });

  /**
   * What:  the product of the factors that "Why here?" lists at an ignition cell, against the speed it gives.
   * Why:   the factors would explain another speed than the one beside them.
   * ELI18: The panel shows a speed and the causes of the speed. The causes multiplied together must give that speed.
   */
  it('Simulation.explain gives factors that multiply to the rate it shows when the place is an ignition cell', () => {
    // Arrange
    const [x, y] = at;
    // Act
    const why = sim.explain(x, y);
    const f = why.factors;
    // Assert
    expect((f.base * f.wind * f.fuel * f.moisture * f.slope * f.terrain * f.direction!) / why.ros).toBeCloseTo(1, 4);
  });
});
