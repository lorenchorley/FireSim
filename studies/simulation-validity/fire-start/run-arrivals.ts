/** The flat arrival test of METHOD.md section 3 (no mark): arrival times down the wind, and the whole arrival map. Loaded by run-arrivals.mjs. */
import { FuelType, type Ignition } from '../../../src/core/types';
import { line, runSim, synth } from '../../../src/sim/validation/harness';

const X0 = -1500;
const FIRES: Record<string, Ignition> = {
  point: line([[X0, 0], [X0, 0]]), // a line without length is lit exactly as a point
  line50: line([[X0, -25], [X0, 25]]),
  line200: line([[X0, -100], [X0, 100]]),
};
const FUELS: Record<string, { fuelType: FuelType; windKmh: number; until: number }> = {
  'grass 30 km/h': { fuelType: FuelType.Grassland, windKmh: 30, until: 3600 },
  'dry forest 15 km/h': { fuelType: FuelType.DryForestShrubby, windKmh: 15, until: 6 * 3600 },
  'dry forest 40 km/h': { fuelType: FuelType.DryForestShrubby, windKmh: 40, until: 3 * 3600 },
  'heath 25 km/h': { fuelType: FuelType.Heath, windKmh: 25, until: 3600 },
};

export function arrivals(): Record<string, { at: (number | null)[]; map: number[]; wallS: number }> {
  const out: Record<string, { at: (number | null)[]; map: number[]; wallS: number }> = {};
  for (const [fuel, o] of Object.entries(FUELS)) {
    for (const [name, ign] of Object.entries(FIRES)) {
      const scenario = synth({ extent: 4500, cellSize: 30, windKmh: o.windKmh, windFromDeg: 270, elevation: () => 50, sourceElevation: 50, duration: o.until, fuelType: o.fuelType, options: { fireCellSize: 30, embers: false }, ignitions: [ign] });
      const g = scenario.terrain.grid;
      const r = runSim(scenario, { until: o.until, moisturePct: 6, keepSnaps: false });
      const t = r.sim.snapshot().fire.arrivalTime;
      const row = Math.round(-g.y0 / g.cellSize) * g.nx;
      const at = [90, 300, 600, 1200, 2400].map((d) => {
        const a = t[row + Math.round((X0 + d - g.x0) / g.cellSize)]!;
        return Number.isFinite(a) ? Math.round(a) : null;
      });
      out[`${fuel}, ${name}`] = { at, map: Array.from(t, (a) => (Number.isFinite(a) ? Math.round(a * 10) / 10 : -1)), wallS: r.wallS };
    }
  }
  return out;
}
