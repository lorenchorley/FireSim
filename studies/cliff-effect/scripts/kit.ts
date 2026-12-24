/**
 * Shared parts of the cliff-effect study: the scenario of a site, the three cliff treatments and the wind.
 * Not built, not type-checked, not shipped. Loaded by launch.mjs. Nothing in src/ is changed or imports from here.
 */
import { demoScenario } from '../../../src/sim/testing/scenarios';
import { buildFuelMap, type BuildFuelArgs, type FuelMapExt } from '../../../src/fuel/fuelMap';
import { computeTerrainFeatures } from '../../../src/fire/terrainFeatures';
import { buildTerrain, terrainDerived } from '../../../src/terrain/analysis';
import { slopeDegOf } from '../../../src/scenario/terrain';
import { FuelType, Landform, type QualityTier, type ScenarioData, type Terrain } from '../../../src/core/types';

export const SITES = ['katoomba', 'kanangra', 'grose'] as const;
export type Treatment = 'A' | 'B' | 'C' | 'D' | 'E';
export const TREATMENTS: readonly Treatment[] = ['A', 'B', 'C'];
export const EXTENT = 6000;
export const START: [number, number, number, number] = [2025, 12, 20, 11];
/**
 * D and E come from the evidence study (EVIDENCE.md). Both keep today's walls and open some of them. They are not in TREATMENTS,
 * so the first study is unchanged.
 *   D: a wall with canopy cover of 0.7 or more opens if its slope is at most 60 degrees and less than 30 % of it is steeper than 60.
 *   E: a wall with canopy cover of 0.7 or more opens, however steep.
 */
export const OPEN = { cover: 0.7, slopeMaxDeg: 60, cliffFraction: 0.3 } as const;
/** The wind direction the preset has before its change (degrees, from). */
export const PRESET_DIR = 310;

/** Rule C: the numbers of spike S6 (CONFIG in tests/spikes/rockEstimators.spike.test.ts), estimator E2. */
export const ROCK = { slopeDeg: 55, wall: 0.5, chuteRock: 0.2, chuteTrench: 0.3 } as const;

export interface TreatedSite {
  scenario: ScenarioData;
  /** The wall mask the spread model gets (TerrainFeatures.cliff). */
  wall: Uint8Array;
  /** 1 where fire can never burn: a wall, or a cell whose fuel is NonFuel or Water. */
  blocked: Uint8Array;
}

export interface Site {
  id: string;
  terrain: Terrain;
  treated: Record<Treatment, TreatedSite>;
  /** Bare-rock value of rule C per cell, and the cells rule C leaves open as chutes. */
  rock: Float32Array;
  chute: Uint8Array;
  canopyValidShare: number;
  fuelRebuildIdentical: boolean;
  mappedNonFuel: number;
  inferredCells: number;
}

/** Share of the 10 m sub-cells at `deg` or more, per fire cell. */
function steepShare(s: ScenarioData, deg: number): Float32Array {
  const hi = s.terrainHiRes!;
  const g = s.terrain.grid;
  const b = Math.round(g.cellSize / hi.grid.cellSize);
  const sl = slopeDegOf(hi.grid, hi.elevation);
  const out = new Float32Array(g.nx * g.ny);
  for (let j = 0; j < g.ny; j++)
    for (let i = 0; i < g.nx; i++) {
      let c = 0;
      for (let bj = 0; bj < b; bj++) for (let bi = 0; bi < b; bi++) if (sl[(j * b + bj) * hi.grid.nx + i * b + bi]! >= deg) c++;
      out[j * g.nx + i] = c / (b * b);
    }
  return out;
}

/** The terrain with every cliff sign taken away; `wall` cells (rule C) get cliffFraction 1, which makes them walls again. */
function terrainWithWalls(t: Terrain, wall: Uint8Array | null): Terrain {
  const n = t.elevation.length;
  // The landform a cell has when nothing is called a cliff (the app's own classifier with the cliff slope out of reach).
  const plain = buildTerrain(t.grid, t.elevation, t.source, { thresholds: { cliffSlopeDeg: 91 } }).landform;
  const landform = t.landform.slice();
  for (let k = 0; k < n; k++) if (landform[k] === Landform.Cliff) landform[k] = plain[k]!;
  const cliffFraction = new Float32Array(n);
  if (wall) for (let k = 0; k < n; k++) cliffFraction[k] = wall[k] ? 1 : 0;
  // Present and zero, not absent: when it is absent the features are computed again from the 10 m grid.
  return { ...t, landform, cliffFraction, slopeP90Deg: new Float32Array(n) };
}

/** Today's terrain with the cliff signs taken away on the cells of `open` only. */
function terrainOpened(t: Terrain, open: Uint8Array): Terrain {
  const plain = buildTerrain(t.grid, t.elevation, t.source, { thresholds: { cliffSlopeDeg: 91 } }).landform;
  const landform = t.landform.slice();
  const cliffFraction = t.cliffFraction!.slice();
  const slopeP90Deg = t.slopeP90Deg!.slice();
  for (let k = 0; k < open.length; k++) {
    if (!open[k]) continue;
    if (landform[k] === Landform.Cliff) landform[k] = plain[k]!;
    cliffFraction[k] = 0;
    slopeP90Deg[k] = 0;
  }
  return { ...t, landform, cliffFraction, slopeP90Deg };
}

function openWalls(base: ScenarioData, args: BuildFuelArgs, open: Uint8Array): TreatedSite {
  const terrain = terrainOpened(base.terrain, open);
  const fuel = buildFuelMap({ ...args, terrain, derived: terrainDerived(terrain) });
  return finish({ ...base, terrain, fuel }, open.length);
}

function treat(base: ScenarioData, args: BuildFuelArgs, terrain: Terrain): TreatedSite {
  const n = terrain.elevation.length;
  // Fuel: the same inputs, without the slope part of the inference rule. A wall of rule C has cliffFraction 1, so it is
  // still inferred as bare ground. Cells whose vegetation is mapped keep their mapped class in every treatment.
  const params = { ...(args.params ?? {}), inferCliffSlopeDeg: 91 };
  const fuel = buildFuelMap({ ...args, terrain, derived: terrainDerived(terrain), params });
  const scenario: ScenarioData = { ...base, terrain, fuel };
  return finish(scenario, n);
}

function finish(scenario: ScenarioData, n: number): TreatedSite {
  const f = computeTerrainFeatures(scenario.terrain, terrainDerived(scenario.terrain), scenario.terrainHiRes);
  const wall = f.cliff.slice();
  const blocked = new Uint8Array(n);
  for (let k = 0; k < n; k++) {
    const ty = scenario.fuel.type[k];
    blocked[k] = wall[k] || ty === FuelType.NonFuel || ty === FuelType.Water ? 1 : 0;
  }
  return { scenario, wall, blocked };
}

const sameBytes = (a: ArrayBufferView, b: ArrayBufferView): boolean =>
  Buffer.compare(Buffer.from(a.buffer, a.byteOffset, a.byteLength), Buffer.from(b.buffer, b.byteOffset, b.byteLength)) === 0;

export async function loadSite(id: string, tier: QualityTier): Promise<Site> {
  const base = await demoScenario({ site: id, preset: 'hot-nw-sw-change', startCivil: START, duration: 4 * 3600, extent: EXTENT, tier, options: { fireCellSize: 30 } });
  const args = (globalThis as { __cliffStudyFuelArgs?: BuildFuelArgs }).__cliffStudyFuelArgs;
  if (!args || args.terrain !== base.terrain) throw new Error('the fuel arguments of this scenario were not kept');
  const t = base.terrain;
  const n = t.elevation.length;

  // Check of the method: the same arguments give the same fuel map as the scenario has.
  const again = buildFuelMap(args) as FuelMapExt as unknown as Record<string, unknown>;
  const had = base.fuel as unknown as Record<string, unknown>;
  let same = true;
  for (const [key, v] of Object.entries(had)) if (ArrayBuffer.isView(v) && !sameBytes(v, again[key] as ArrayBufferView)) same = false;

  // Rule C.
  const steep = steepShare(base, ROCK.slopeDeg);
  const features = computeTerrainFeatures(t, terrainDerived(t), base.terrainHiRes);
  const cover = args.canopy?.cover;
  const valid = args.canopy?.valid;
  const rock = new Float32Array(n);
  const chute = new Uint8Array(n);
  const wallC = new Uint8Array(n);
  let nValid = 0;
  for (let k = 0; k < n; k++) {
    const ok = !!valid && valid[k] === 1 && Number.isFinite(cover![k]);
    if (ok) nValid++;
    // S6, recommendation 5: without canopy data, today's mask stays.
    if (!ok) {
      wallC[k] = features.cliff[k]!;
      rock[k] = NaN;
      continue;
    }
    rock[k] = steep[k]! * (1 - Math.min(1, Math.max(0, cover![k]!)));
    chute[k] = features.drainage[k] === 1 && features.trench[k]! >= ROCK.chuteTrench && rock[k]! >= ROCK.chuteRock ? 1 : 0;
    wallC[k] = rock[k]! >= ROCK.wall && !chute[k] ? 1 : 0;
  }

  // Rules D and E of the evidence study.
  const openD = new Uint8Array(n);
  const openE = new Uint8Array(n);
  for (let k = 0; k < n; k++) {
    if (!features.cliff[k] || !valid || valid[k] !== 1 || !(cover![k]! >= OPEN.cover)) continue;
    openE[k] = 1;
    openD[k] = t.slopeDeg[k]! <= OPEN.slopeMaxDeg && t.cliffFraction![k]! < OPEN.cliffFraction ? 1 : 0;
  }

  let mappedNonFuel = 0;
  let inferredCells = 0;
  for (let k = 0; k < n; k++) {
    if (args.classId[k] === 255) inferredCells++;
    else if (base.fuel.type[k] === FuelType.NonFuel) mappedNonFuel++;
  }
  return {
    id,
    terrain: t,
    rock,
    chute,
    canopyValidShare: nValid / n,
    fuelRebuildIdentical: same,
    mappedNonFuel,
    inferredCells,
    treated: { A: finish(base, n), B: treat(base, args, terrainWithWalls(t, null)), C: treat(base, args, terrainWithWalls(t, wallC)), D: openWalls(base, args, openD), E: openWalls(base, args, openE) },
  };
}

/** The scenario with every wind of the forecast (surface and upper levels) turned by the same angle, so that it blows FROM `fromDeg`. */
export function withWindFrom(s: ScenarioData, fromDeg: number): ScenarioData {
  const turn = (d: number): number => (((d + fromDeg - PRESET_DIR) % 360) + 360) % 360;
  const hours = s.weather.hours.map((h) => ({
    ...h,
    windDir10: turn(h.windDir10),
    ...(h.pressureLevels ? { pressureLevels: h.pressureLevels.map((p) => ({ ...p, windDir: turn(p.windDir) })) } : {}),
  }));
  return { ...s, weather: { ...s.weather, hours } };
}
