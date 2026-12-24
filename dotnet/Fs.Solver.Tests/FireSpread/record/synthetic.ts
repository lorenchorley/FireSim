/**
 * The synthetic cases of the TypeScript tests of the fire model (model, mountain, state, validation, shown), run for record.ts.
 * They reach what the recorded sites do not: lee-slope vorticity, gullies, junctions, rolling debris, fire breaks, line and
 * area ignitions, a fuel edit and the speed limit.
 */
import { FuelType } from '../../../../src/core/types';
import { windToUV } from '../../../../src/core/units';
import { makeScenario, runScenario, syntheticTerrain, uniformFuel, type Scenario } from '../../../../src/fire/spread/testing';

const DEG = Math.PI / 180;
const point = (x: number, y: number, time = 0) => ({ id: 'p', kind: 'point' as const, points: [[x, y]] as [number, number][], time, origin: 'observed' as const });
const line = (id: string, points: [number, number][], time = 0) => ({ id, kind: 'line' as const, points, time, origin: 'observed' as const });

/** Runs and takes the debris and breach lists after each step, as the simulation does. */
function run(s: Scenario, seconds: number, dtA: number, leeBlend = false): void {
  runScenario(s, seconds, {
    dtA,
    leeBlend,
    onStep: () => {
      s.model.takeDebrisIgnitions();
      s.model.takeBreachEvents();
      const n = s.terrain.grid.nx * s.terrain.grid.ny;
      s.model.headCells(new Uint8Array(n), new Float32Array(n), new Float32Array(n));
    },
  });
}

function busy(): ReturnType<typeof make> {
  return make();
  function make() {
    const H = 250;
    const terrain = syntheticTerrain(1800, 30, (x) => 400 + Math.max(0, x < 0 ? H + x * Math.tan(20 * DEG) : H - x * Math.tan(30 * DEG)));
    const fuel = uniformFuel(terrain.grid, FuelType.DryForestShrubby);
    fuel.barkHazard.fill(3.5);
    const g = terrain.grid;
    const bw = new Float32Array(g.nx * g.ny);
    const ib = Math.round((-450 - g.x0) / g.cellSize);
    for (let j = 0; j < g.ny; j++) bw[j * g.nx + ib] = 3;
    fuel.breakWidth = bw;
    const s = makeScenario(terrain, fuel, { windKmh: 35, windFromDeg: 270, moisturePct: 6, droughtFactor: 10, mountainPhenomena: true, uRidge: 'crest' });
    s.model.ignite(line('l', [[-700, -200], [-700, 200]]));
    s.model.ignite({ id: 's', kind: 'point', points: [[-600, 400]], time: 0, origin: 'spot' });
    return s;
  }
}

export const SYNTHETIC: Record<string, () => Scenario['model']> = {
  busy: () => {
    const s = busy();
    run(s, 2400, 12);
    return s.model;
  },
  vls: () => {
    const H = 250;
    const terrain = syntheticTerrain(2400, 30, (x) => 400 + Math.max(0, x < 0 ? H + x * Math.tan(15 * DEG) : H - x * Math.tan(28 * DEG)));
    const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.DryForestShrubby), {
      windKmh: 40, windFromDeg: 270, moisturePct: 6, droughtFactor: 10, mountainPhenomena: true, uRidge: 'crest',
    });
    s.model.ignite(line('l', [[-800, -300], [-800, 300]]));
    run(s, 3600, 12, true);
    return s.model;
  },
  gully: () => {
    const t30 = Math.tan(30 * DEG);
    const t25 = Math.tan(25 * DEG);
    const wall = 60 / t25;
    const terrain = syntheticTerrain(1600, 10, (x, y) => 500 + t30 * y + (Math.abs(x + 300) < wall ? t25 * Math.abs(x + 300) - 60 : 0));
    const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.DryForestShrubby), { windKmh: 0, moisturePct: 8, droughtFactor: 10, mountainPhenomena: true });
    s.model.ignite(point(-300, -600));
    s.model.ignite(point(400, -600));
    run(s, 2.5 * 3600, 60);
    return s.model;
  },
  junction: () => {
    const terrain = syntheticTerrain(1400, 10, () => 500);
    const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.Heath), { windKmh: 0, moisturePct: 8, droughtFactor: 10 });
    const sx = 500 * Math.sin(15 * DEG);
    const sy = 500 * Math.cos(15 * DEG);
    s.model.ignite(line('v', [[-sx, sy - 300], [0, -300], [sx, sy - 300]]));
    run(s, 2400, 30);
    return s.model;
  },
  debris: () => {
    const trench = (_x: number, y: number) => 600 + Math.tan(35 * DEG) * Math.max(-300, y) + (Math.abs(y - 50) < 5 ? -20 : 0);
    const terrain = syntheticTerrain(1200, 20, trench);
    const fuel = uniformFuel(terrain.grid, FuelType.DryForestShrubby);
    fuel.barkHazard.fill(3.5);
    const s = makeScenario(terrain, fuel, { windKmh: 10, windFromDeg: 180, moisturePct: 5, droughtFactor: 10, mountainPhenomena: true });
    s.model.ignite(line('l', [[-300, 100], [300, 100]]));
    run(s, 3600, 12);
    return s.model;
  },
  // Line and area ignitions, then a fuel strip that is edited to forest (refreshFuel).
  edit: () => {
    const terrain = syntheticTerrain(1800, 30, () => 500);
    const g = terrain.grid;
    const fuel = uniformFuel(g, FuelType.DryForestShrubby, (x) => (x >= 0 && x < 60 ? FuelType.NonFuel : x > 500 ? FuelType.Water : null));
    const s = makeScenario(terrain, fuel, { windKmh: 20, windFromDeg: 270, moisturePct: 8, droughtFactor: 10 });
    s.model.ignite(line('l', [[-600, -400], [-600, 400]], 100));
    s.model.ignite({ id: 'a', kind: 'area', points: [[-400, 100], [-200, 100], [-200, 300], [-400, 300]], time: 100, origin: 'observed' });
    s.model.setTime(100);
    run(s, 3 * 3600, 12);
    const cells: number[] = [];
    for (let k = 0; k < g.nx * g.ny; k++) {
      const x = g.x0 + (k % g.nx) * g.cellSize;
      if (x >= 0 && x < 60) {
        cells.push(k);
        fuel.type[k] = FuelType.DryForestShrubby;
      }
    }
    s.model.refreshFuel(cells);
    run(s, 3600, 12);
    return s.model;
  },
  // Stored rates above the speed limit at the ignition cells; a wind change; a spot and a sub-step of fixed length.
  cap: () => {
    const terrain = syntheticTerrain(900, 30, (x) => 800 + Math.tan(35 * DEG) * x);
    const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.Heath), { windKmh: 80, windFromDeg: 270, moisturePct: 4 });
    s.model.ignite({ id: 'p', kind: 'point', points: [[-300, 0]], time: 0, radius: 60, origin: 'observed' });
    run(s, 60, 12);
    const [u, v] = windToUV(20 / 3.6, 180);
    s.env.windU.fill(u);
    s.env.windV.fill(v);
    s.env.weather = { ...s.env.weather, windDir10: 180 };
    s.model.igniteAt(-100, 200, s.model.time);
    s.model.igniteAt(-100, 200, s.model.time);
    run(s, 300, 12);
    s.model.prepare(s.env);
    s.model.stepFixed(s.model.maxStableDt(), s.env);
    run(s, 120, 12);
    return s.model;
  },
  // Calm air over flat ground with long steps.
  calm: () => {
    const terrain = syntheticTerrain(800, 10, () => 500);
    const s = makeScenario(terrain, uniformFuel(terrain.grid, FuelType.DryForestShrubby), { windKmh: 0, moisturePct: 8, droughtFactor: 10 });
    s.model.ignite(point(0, 0));
    run(s, 6 * 3600, 300);
    return s.model;
  },
};
