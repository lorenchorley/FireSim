/**
 * What one session is expected to need in memory, worked out from the scenario a page sends (0.9.0 contract 4.2, item 3). The engine's
 * worker thread asks it when an `init` has been decoded and before the simulation is built: a scenario that does not fit in
 * `--max-session-mib` is refused with the engine error {@link TOO_BIG_MESSAGE} and nothing is allocated for it.
 *
 * The figure is the repository's own memory model of the engine (src/scenario/memoryModel.ts: bytes per fire cell, per column of the 3-D
 * air, per ember, for the checkpoints and the ring of them, measured from real `Simulation` allocations and checked against
 * `Simulation.memoryReport()` by its test), for the heaviest tier (a page can raise the tier after the start), with the ring of
 * checkpoints full, times {@link MODEL_MARGIN}, plus the scenario twice (the frame as it arrived and the arrays decoded from it, which
 * are alive together while it is decoded). It is an estimate that is meant to be above the truth, not a meter: it is made from what the
 * scenario says (the size of the message, the fire grid, the extent, the ember budget, the 10 m terrain), once, at the start. A size that is there and is
 * not a positive finite number, and a 10 m terrain whose grid is not the length of its array, are "too big": an estimate of `Infinity`.
 */
import { atmosphereGrid, ENGINE_BYTES, RING_CHECKPOINT_GROWTH_BYTES } from '../src/scenario/memoryModel';
import { SIM_PARAMS } from '../src/sim/params';

/**
 * How far above the model the estimate is. The model is within a few per cent of a real session at 30 m and 20 m (lane H's runs, desktop/README.md,
 * "What it costs"), and below the plan's runs at 10 m (plan section 15e: a peak of 1.2 GB for 6 km and 1.9 GB over 9 km, whole processes with
 * their garbage after hours of a growing fire): 1.7 and 1.3 times what the model says for those grids plus the scenario twice. 2 puts the
 * estimate above all of them (sessionEstimate.test.ts).
 */
export const MODEL_MARGIN = 2;

/**
 * What a scenario says about its size. All of these are claims of the page, and the engine reads them with arithmetic that coerces (`'120000'` is
 * 120000, `[6e6]` is 6e6): so a claim that is there and is not a positive finite number is `Infinity`, "more than any limit", and only a claim that is
 * absent is 0. The sizes that cannot be told from the message's length (a grid says how many cells the engine allocates, whatever the arrays hold)
 * are the ones that matter.
 */
export interface SessionSize {
  /** Bytes of the message that carried the scenario (the host's own figure, not a claim). */
  frameBytes: number;
  /**
   * Fire cells: the larger of the terrain grid and the fuel grid (the engine's arrays follow the grid, not the length of the message). A domain is a
   * square, and a grid that is not is counted as the square of its longer side: the fire-induced wind keeps matrices of that size
   * (src/atmosphere/pyrogenic.ts), so a grid of 40,000 x 1 cells is not a small one.
   */
  fireCells: number;
  /**
   * Side of the domain (m): the air grid follows it (the claim, not the arrays: a short message cannot ask for a big air). The larger of the scenario's
   * `extent` and the span of its fire grid, max(nx, ny) x cellSize: the ember model builds an air-column table of its own from that span
   * (src/embers/EmberModel.ts), whatever `extent` says.
   */
  extentM: number;
  /** The ember budget (at least the tier default). */
  maxEmbers: number;
  /** Cells of the 10 m terrain (`terrainHiRes`), 0 when there is none; `Infinity` when its grid does not match the array that came with it. Absent: 0. */
  hiResCells?: number;
}

/** Bytes the engine allocates for each cell of the 10 m terrain while it is built (src/fire/terrainFeatures.ts `subCellSlopeStats`: the Horn slope, the owner of each cell and the values, 4 bytes each). */
export const HIRES_BYTES_PER_CELL = 12;

/** A number the scenario claims: absent (`undefined`) is 0, a positive finite number is itself, anything else that is there is `Infinity` (too big to believe). */
const claim = (x: unknown): number => (x === undefined ? 0 : typeof x === 'number' && Number.isFinite(x) && x > 0 ? x : Infinity);
/** A product in which a claim that is `Infinity` stays so (0 x Infinity is NaN). */
const times = (a: number, b: number): number => (a === Infinity || b === Infinity ? Infinity : a * b);
const isObject = (x: unknown): x is Record<string, unknown> => typeof x === 'object' && x !== null;

/** The smallest cell (m) that is believed: the finest grid the app builds has 10 m cells, and smaller ones make a short message span many of the engine's look-ups. */
export const MIN_CELL_M = 1;

/** The cells and the span (m) of a fire grid: nothing for what is not a grid, `Infinity` for a number of it that is there and is not a size. */
function gridClaim(grid: unknown): { cells: number; span: number } {
  if (!isObject(grid)) return { cells: 0, span: 0 };
  const side = Math.max(claim(grid.nx), claim(grid.ny));
  const cell = claim(grid.cellSize);
  return { cells: times(side, side), span: grid.cellSize !== undefined && cell < MIN_CELL_M ? Infinity : times(side, cell) };
}

/** Cells of the 10 m terrain: its grid's, and `Infinity` (refused) when that is not the length of its elevation array. */
function hiResClaim(hi: unknown): number {
  if (hi === undefined || hi === null) return 0; // the engine takes null as none
  if (!isObject(hi)) return Infinity;
  const cells = isObject(hi.grid) ? times(claim(hi.grid.nx), claim(hi.grid.ny)) : 0;
  const e = hi.elevation;
  const length = ArrayBuffer.isView(e) && !(e instanceof DataView) ? (e as unknown as { length: number }).length : -1;
  return cells > 0 && cells === length ? cells : Infinity;
}

/** The size a decoded `init` scenario claims (never throws: whatever is not a scenario counts as nothing, and the engine will say what is wrong with it). */
export function sizeOfScenario(frameBytes: number, scenario: unknown): SessionSize {
  const s = isObject(scenario) ? scenario : {};
  const terrain = gridClaim(isObject(s.terrain) ? s.terrain.grid : undefined);
  const fuel = gridClaim(isObject(s.fuel) ? s.fuel.grid : undefined);
  const claimed = claim(isObject(s.options) ? s.options.maxEmbers : undefined);
  return {
    frameBytes: Number.isFinite(frameBytes) && frameBytes > 0 ? frameBytes : 0,
    fireCells: Math.max(terrain.cells, fuel.cells),
    extentM: Math.max(claim(s.extent), terrain.span, fuel.span),
    maxEmbers: Math.max(SIM_PARAMS.maxEmbersByTier.high, Math.floor(claimed)),
    hiResCells: hiResClaim(s.terrainHiRes),
  };
}

/** Bytes a session with this size is expected to need at most (see the file header). `Infinity` for a size that is not one. */
export function estimateSessionBytes(size: SessionSize): number {
  const hiResCells = size.hiResCells ?? 0;
  if (![size.frameBytes, size.fireCells, size.extentM, size.maxEmbers, hiResCells].every(Number.isFinite)) return Infinity;
  const E = ENGINE_BYTES.high;
  const atm = atmosphereGrid(size.extentM, 'high');
  const part = (c: { perCell: number; perColumn: number; perEmber: number; fixed: number }): number => c.perCell * size.fireCells + c.perColumn * atm.columns + c.perEmber * size.maxEmbers + c.fixed;
  const engine = part(E.fire) + part(E.explain) + part(E.moisture) + part(E.fuel) + part(E.rasters) + part(E.atmosphere) + part(E.embers) + HIRES_BYTES_PER_CELL * hiResCells;
  const cp0 = part(E.checkpoint);
  const ring = Math.min(SIM_PARAMS.checkpointMaxBytes, SIM_PARAMS.checkpointRing * (cp0 + RING_CHECKPOINT_GROWTH_BYTES));
  return Math.round(MODEL_MARGIN * (engine + cp0 + ring) + 2 * size.frameBytes);
}

export interface SessionVerdict {
  ok: boolean;
  /** The estimate (bytes). */
  estimate: number;
  /** What was allowed (bytes). */
  limit: number;
}

/** Whether a session of this size fits in `limitBytes` (no limit, or Infinity: always). */
export function checkSize(size: SessionSize, limitBytes: number | undefined): SessionVerdict {
  const estimate = estimateSessionBytes(size);
  const limit = limitBytes ?? Infinity;
  return { ok: estimate <= limit, estimate, limit };
}

/** Whether a scenario of this message size fits in `limitBytes`. */
export const checkSession = (frameBytes: number, scenario: unknown, limitBytes: number | undefined): SessionVerdict => checkSize(sizeOfScenario(frameBytes, scenario), limitBytes);

/** The size of a running session after `setOption('maxEmbers', value)`: the engine allocates the new budget at once, so it is a claim like the scenario's own. */
export const withMaxEmbers = (size: SessionSize, value: unknown): SessionSize => ({ ...size, maxEmbers: Math.max(SIM_PARAMS.maxEmbersByTier.high, Math.floor(value === undefined ? Infinity : claim(value))) });
