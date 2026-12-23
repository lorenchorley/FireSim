/**
 * Level 2 of METHOD.md: one fire of fires.csv as a whole run (`Simulation`) on flat, open grass. Loaded by compare-runs.mjs
 * through the repository's own Vite. Nothing under src/ is changed or imports from here.
 */
import { FuelType } from '../../../src/core/types';
import { fuelParamsAt } from '../../../src/fuel/fuelMap';
import { uniformFuel } from '../../../src/fire/spread/testing';
import { line, localWindKmh, runSim, synth } from '../../../src/sim/validation/harness';

export interface FlatRun {
  fire: string;
  cell: number;
  windMs: number;
  moisture: number;
  curing: number;
  /** Grass load given to the run (t/ha); FireSim takes the grass state from it. */
  loadTha: number;
  tempC: number;
  rh: number;
  lineM: number;
  tEndS: number;
}

/** Share of the grass load in the surface layer: the split of the app's own Grassland row (1.0 of 5.1 t/ha). */
const SURFACE_SHARE = 1 / 5.1;

export function runFlat(o: FlatRun): Record<string, number | string> {
  const x0 = -900; // the ignition line, across a wind from the west
  const scenario = synth({
    extent: 3000, cellSize: o.cell, windKmh: o.windMs * 3.6, windFromDeg: 270, temperature: o.tempC, rh: o.rh, elevation: () => 50, sourceElevation: 50, duration: 3600,
    fuel: (terrain) => {
      const fuel = uniformFuel(terrain.grid, FuelType.Grassland);
      fuel.curing.fill(o.curing);
      fuel.surfaceLoad.fill(o.loadTha * SURFACE_SHARE);
      fuel.nearSurfaceLoad.fill(o.loadTha * (1 - SURFACE_SHARE));
      return fuel;
    },
    options: { fireCellSize: o.cell, embers: false },
    ignitions: [line([[x0, -o.lineM / 2], [x0, o.lineM / 2]])],
  });
  const g = scenario.terrain.grid;
  const edge = 0.75 * o.cell; // the strip that FireSim lights on each side of the line
  const row = Math.round(-g.y0 / g.cellSize) * g.nx;
  const r = runSim(scenario, { until: o.tEndS, moisturePct: o.moisture, keepSnaps: false });
  // Go on until one more cell of the centre row has burnt: its arrival time is needed to interpolate. Going on in pieces never changes a result.
  let tArr = r.sim.snapshot().fire.arrivalTime;
  const lastArrival = (): number => {
    let t = 0;
    for (let i = 0; i < g.nx; i++) if (g.x0 + i * g.cellSize - x0 > edge && Number.isFinite(tArr[row + i]!)) t = Math.max(t, tArr[row + i]!);
    return t;
  };
  while (lastArrival() <= o.tEndS && r.sim.time < o.tEndS + 1800) {
    r.sim.advance(r.sim.time + 30);
    tArr = r.sim.snapshot().fire.arrivalTime;
  }
  /** Advance (m) of the front on the centre row from the lit edge, at time t (s): linear between the arrivals at cell centres. */
  const advance = (t: number): number => {
    let dA = edge;
    let tA = 0;
    for (let i = 0; i < g.nx; i++) {
      const d = g.x0 + i * g.cellSize - x0;
      if (d <= edge) continue;
      const a = tArr[row + i]!;
      if (!Number.isFinite(a)) break;
      if (a > t) return dA - edge + ((t - tA) / (a - tA)) * (d - dA);
      dA = d;
      tA = a;
    }
    throw new Error(`${o.fire}: the front did not reach a cell after ${t} s`);
  };
  const half = o.tEndS / 2;
  return {
    fire: o.fire, cell: o.cell, state: fuelParamsAt(r.sim.fuel, 0).grassState,
    advanceM: advance(o.tEndS), meanMs: advance(o.tEndS) / o.tEndS, lateMs: (advance(o.tEndS) - advance(half)) / half,
    windMs: localWindKmh(r, x0, x0 + 300, 0) / 3.6, wallS: r.wallS,
  };
}
