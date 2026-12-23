/**
 * The memory bound of a session (0.9.0 contract 4.2, item 3): the estimate of what a scenario needs is above what real sessions held (lane H's
 * measurements, below) and above the plan's runs at 10 m, it follows what the scenario CLAIMS (a short message cannot ask for a big
 * session), it never throws on what is not a scenario, and the default of `--max-session-mib` is 60% of the memory shared by the sessions.
 */
import { describe, expect, it } from 'vitest';
import { Simulation } from '../src/sim/simulation';
import { syntheticScenario } from '../src/sim/testing/scenarios';
import { encodeMessage } from '../src/sim/remote/codec';
import { withoutContext } from '../src/sim/client';
import { availableMemory, defaultMaxSessionMib, MIB } from './memoryBound';
import { checkSession, checkSize, estimateSessionBytes, MODEL_MARGIN, sizeOfScenario, withMaxEmbers } from './sessionEstimate';

const size = (frameMiB: number, fireCells: number, extentM: number, maxEmbers = 4000) => ({ frameBytes: frameMiB * MIB, fireCells, extentM, maxEmbers });
const mib = (bytes: number): number => bytes / MIB;

/**
 * What real sessions held, measured by lane H on 2026-11-08 on this build machine: SimHost on a scenario in a process of its own (`node desktop/measure.mjs
 * EXTENT TIER RUN_TO_S [CELL_M]`, which runs `node --expose-gc` on desktop/measureSession.ts), `arrayBuffers + heapUsed` after a forced garbage collection
 * at the end of a run of 300 to 1800 s (the scenario counted once, no frame). The first nine are the Katoomba demo site (30 m, and 20 m for the high tier
 * up to 6 km); the last three are `syntheticScenario({ extent, cellSize: 10 })`, the fire cell of the finer detail of 0.9.0 (the tool's fourth argument),
 * which the tree can run whatever lane K's builder does. Label, extent (m), message (MiB), fire cells, measured (MiB).
 */
const MEASURED: [string, number, number, number, number][] = [
  ['3 km fast, 30 m', 3000, 1.7, 10_000, 22.5 + 19.3],
  ['6 km fast, 30 m', 6000, 6.5, 40_000, 76.6 + 19.9],
  ['9 km fast, 30 m', 9000, 14.5, 90_000, 156.7 + 18.7],
  ['3 km standard, 30 m', 3000, 1.7, 10_000, 28.8 + 19.6],
  ['6 km standard, 30 m', 6000, 6.5, 40_000, 89 + 20.2],
  ['9 km standard, 30 m', 9000, 14.5, 90_000, 165.6 + 18.6],
  ['3 km high, 20 m', 3000, 3.3, 22_500, 49.6 + 19.8],
  ['6 km high, 20 m', 6000, 12.8, 90_000, 192.2 + 18.9],
  ['9 km high (30 m: too big for 20 m)', 9000, 14.5, 90_000, 194.4 + 18.3],
  ['6 km fast, 10 m (synthetic), 1800 s', 6000, 29.9, 360_000, 549.6 + 17.9],
  ['6 km high, 10 m (synthetic), 900 s', 6000, 29.9, 360_000, 568.5 + 18.3],
  ['9 km fast, 10 m (synthetic), 1800 s', 9000, 67.2, 810_000, 1220.6 + 21.4],
];

describe('the estimate of a session', () => {
  it('is above what real sessions held, at every extent, tier and fire cell measured (30 m, 20 m and 10 m), and not more than four times above it', () => {
    for (const [label, extent, frame, cells, held] of MEASURED) {
      const est = mib(estimateSessionBytes(size(frame, cells, extent)));
      expect(est, `${label}: ${est.toFixed(0)} MiB estimated, ${held.toFixed(0)} held`).toBeGreaterThan(held);
      expect(est, label).toBeLessThan(held * 4);
    }
  });

  it("is above the plan's runs at 10 m: a peak of 1.2 GB for 6 km and 1.9 GB over 9 km (plan 15e; whole processes), and so a scenario of that size is allowed by the default on a 16 GB computer and refused on a small one", () => {
    // the messages are lane K's figures for the Katoomba demo site at 10 m cells (6 km: 46.5 MiB, 9 km: 104.8 MiB, 82% of the default frame cap)
    const six = estimateSessionBytes(size(46.5, 360_000, 6000));
    const nine = estimateSessionBytes(size(104.8, 810_000, 9000));
    expect(mib(six)).toBeGreaterThan(1200);
    expect(mib(nine)).toBeGreaterThan(1900);
    const sixteenGiB = defaultMaxSessionMib(16 * 1024 * MIB, 3) * MIB;
    expect(nine).toBeLessThan(sixteenGiB);
    const eightGiB = defaultMaxSessionMib(8 * 1024 * MIB, 3) * MIB;
    expect(nine).toBeGreaterThan(eightGiB);
  });

  it('is above a real simulation of a small scenario of this tree, counting what Simulation.memoryReport() says it holds', () => {
    const scenario = syntheticScenario({ extent: 2400, options: { tier: 'standard', maxEmbers: 1000 } });
    const frame = encodeMessage({ type: 'init', scenario: withoutContext(scenario) }).byteLength;
    const sim = new Simulation(scenario, { tier: 'standard' });
    const held = sim.memoryReport().totalBytes;
    const claimed = sizeOfScenario(frame, scenario);
    expect(claimed.fireCells).toBe(scenario.terrain.grid.nx * scenario.terrain.grid.ny);
    expect(claimed.extentM).toBe(2400);
    expect(estimateSessionBytes(claimed)).toBeGreaterThan(held);
  });

  it('grows with each thing the scenario claims, and only with those: the message, the fire cells, the extent, the ember budget', () => {
    const base = estimateSessionBytes(size(10, 40_000, 6000));
    expect(estimateSessionBytes(size(20, 40_000, 6000))).toBeGreaterThan(base);
    expect(estimateSessionBytes(size(10, 80_000, 6000))).toBeGreaterThan(base);
    expect(estimateSessionBytes(size(10, 40_000, 30_000))).toBeGreaterThan(base);
    expect(estimateSessionBytes(size(10, 40_000, 6000, 32_000))).toBeGreaterThan(base);
    expect(estimateSessionBytes(size(10, 40_000, 6000))).toBe(base);
  });

  it('is made from what the scenario SAYS, not from how long the message is: a small message that claims a big grid or a big extent is a big session', () => {
    const limit = 2048 * MIB;
    expect(estimateSessionBytes(size(1, 100_000_000, 6000))).toBeGreaterThan(limit); // 10^8 fire cells in a 1 MiB message
    expect(estimateSessionBytes(size(1, 40_000, 5_000_000))).toBeGreaterThan(limit); // an air grid of 5000 km
    expect(estimateSessionBytes(size(1, 40_000, 6000, 100_000_000))).toBeGreaterThan(limit); // 10^8 embers
    expect(estimateSessionBytes(size(1, 40_000, 6000))).toBeLessThan(limit);
  });

  /**
   * What:  the sizes read from a decoded scenario.
   * Why:   a wrong grid or ember budget would make the memory estimate too low.
   * ELI18: The host reads how large a scenario says it is.
   */
  it('reads the claims of a decoded scenario: the larger of the terrain and the fuel grid, the extent, the ember budget (at least the tier default)', () => {
    // Arrange
    const s = { extent: 9000, terrain: { grid: { nx: 300, ny: 300 } }, fuel: { grid: { nx: 600, ny: 600 } }, options: { maxEmbers: 32_000 } };
    // Assert
    // Act
    expect(sizeOfScenario(5 * MIB, s)).toEqual({ frameBytes: 5 * MIB, fireCells: 360_000, extentM: 9000, maxEmbers: 32_000, hiResCells: 0 });
    expect(sizeOfScenario(1, { ...s, options: { maxEmbers: 10 } }).maxEmbers).toBe(4000);
    expect(sizeOfScenario(1, { ...s, options: {} }).maxEmbers).toBe(4000);
  });

  /**
   * What:  absent fields, and values that are not a scenario.
   * Why:   junk would give an estimate that is not a number, or stop the host.
   * ELI18: A scenario with missing parts counts as nothing. The engine says what is wrong.
   */
  it('counts a field that is absent as nothing, and what is not a scenario at all as nothing (the engine says what is wrong with it); the host\'s own frame size is never a claim', () => {
    // Arrange
    const junk: unknown[] = [undefined, null, 5, 'x', [], [1, 2], {}, { terrain: 5 }, { terrain: null }, { terrain: { grid: 'g' } }, { terrain: { grid: null } }, { options: null }, { options: {} }, { terrainHiRes: null }];
    // Act
    for (const j of junk) {
      const claimed = sizeOfScenario(1000, j);
    // Assert
      expect(claimed.fireCells, String(JSON.stringify(j))).toBe(0);
      expect(claimed.extentM).toBe(0);
      expect(claimed.maxEmbers).toBe(4000);
      expect(claimed.hiResCells).toBe(0);
      expect(Number.isFinite(estimateSessionBytes(claimed))).toBe(true);
    }
    expect(sizeOfScenario(NaN, {}).frameBytes).toBe(0);
    expect(sizeOfScenario(-1, {}).frameBytes).toBe(0);
  });

  // The engine takes these fields with arithmetic, which coerces: '120000' is 120000, [6e6] is 6e6, null is 0. A claim that is there but is not a
  // positive finite number cannot be trusted to be small, so it is the largest size there is (0.9.0 verifier, finding 1).
  const VALID = (): Record<string, any> => ({ extent: 6000, terrain: { grid: { nx: 200, ny: 200, cellSize: 30 } }, fuel: { grid: { nx: 200, ny: 200, cellSize: 30 } }, options: { maxEmbers: 4000 } });
  const LIMIT = 3 * 1024 * MIB;

  /**
   * What:  the valid scenario that the other cases spoil.
   * Why:   those cases could pass because the base scenario is refused already.
   * ELI18: The good example is accepted.
   */
  it('accepts the valid scenario that the cases below spoil', () => {
    // Arrange
    const scenario = VALID();
    // Act
    const verdict = checkSession(7 * MIB, scenario, LIMIT);
    // Assert
    expect(verdict.ok).toBe(true);
  });

  /**
   * What:  each size field with each value that is not a positive finite number.
   * Why:   the memory guard would accept a scenario that takes all the memory.
   * ELI18: A size that makes no sense counts as too large.
   */
  it('counts a size that is present and is not a positive finite number as too big: a string, 0, a negative, null, NaN, Infinity, an array, an object, a boolean', () => {
    // Arrange
    const bad: unknown[] = ['120000', '2000000', '6000', '', 0, -6000, null, NaN, Infinity, -Infinity, [120000], { n: 1 }, true];
    const where: [string, (s: Record<string, any>, v: unknown) => void][] = [
      ['extent', (s, v) => (s.extent = v)],
      ['terrain nx', (s, v) => (s.terrain.grid.nx = v)],
      ['terrain ny', (s, v) => (s.terrain.grid.ny = v)],
      ['terrain cellSize', (s, v) => (s.terrain.grid.cellSize = v)],
      ['fuel nx', (s, v) => (s.fuel.grid.nx = v)],
      ['fuel cellSize', (s, v) => (s.fuel.grid.cellSize = v)],
      ['maxEmbers', (s, v) => (s.options.maxEmbers = v)],
    ];
    // Act
    for (const [name, put] of where) {
      for (const v of bad) {
        const s = VALID();
        put(s, v);
    // Assert
        expect(checkSession(7 * MIB, s, LIMIT).ok, `${name} = ${JSON.stringify(v)}`).toBe(false);
      }
    }
  });

  /**
   * What:  a host with no memory limit.
   * Why:   the guard would refuse scenarios although the owner set no limit.
   * ELI18: With no limit, each scenario fits.
   */
  it('keeps "no limit" as always fits, even for a size that is too big', () => {
    // Arrange
    const s = VALID();
    s.extent = '120000';
    // Act
    const verdict = checkSession(7 * MIB, s, undefined);
    // Assert
    expect(verdict.ok).toBe(true);
  });

  /**
   * What:  the scenarios that the verifier used to get past the memory guard.
   * Why:   the same attacks would work again.
   * ELI18: The host refuses the four inputs that filled its memory before.
   */
  it('refuses the verifier\'s reproductions: extent "120000" (was 49 MiB), "2000000" (took the host to 10.6 GB), a cell size of 3e4, a hi-res grid of 20000 x 20000 with 4 elevations', () => {
    // Arrange
    const asString = VALID();
    asString.extent = '120000';
    // Assert
    // Act
    expect(mib(checkSession(7 * MIB, asString, LIMIT).estimate)).toBe(Infinity);
    // what the same extent as a number says: the figure the string must not be allowed to hide
    const asNumber = VALID();
    asNumber.extent = 120_000;
    expect(mib(checkSession(7 * MIB, asNumber, undefined).estimate)).toBeGreaterThan(5900);

    const wide = VALID();
    wide.extent = '2000000';
    expect(checkSession(7 * MIB, wide, LIMIT).ok).toBe(false);

    const coarse = VALID();
    coarse.terrain.grid.cellSize = 3e4;
    coarse.fuel.grid.cellSize = 3e4;
    expect(checkSession(7 * MIB, coarse, LIMIT).ok).toBe(false);

    const hi = VALID();
    hi.terrainHiRes = { grid: { nx: 20_000, ny: 20_000, cellSize: 10 }, elevation: new Float32Array(4) };
    expect(checkSession(7 * MIB, hi, LIMIT).ok).toBe(false);
  });

  /**
   * What:  the size of the air grid when the fire grid is wider than the extent.
   * Why:   the ember model would take more memory than the estimate.
   * ELI18: The host uses the larger of two widths.
   */
  it('sizes the air by the larger of the extent and the fire grid\'s span (the ember model\'s own air table follows max(nx, ny) x cellSize)', () => {
    // Arrange
    const s = VALID();
    // Assert
    // Act
    expect(sizeOfScenario(1, s).extentM).toBe(6000); // 200 x 30 = 6000: the same
    s.terrain.grid.cellSize = 60;
    expect(sizeOfScenario(1, s).extentM).toBe(12_000);
    s.extent = 20_000;
    expect(sizeOfScenario(1, s).extentM).toBe(20_000);
    s.terrain.grid.nx = 400; // not square: the larger side
    s.terrain.grid.ny = 100;
    s.terrain.grid.cellSize = 100;
    expect(sizeOfScenario(1, s).extentM).toBe(40_000);
  });

  /**
   * What:  the 10 m terrain in the estimate, and a grid that does not match its array.
   * Why:   a large or false terrain would pass the guard.
   * ELI18: The fine terrain counts. A false one is refused.
   */
  it('counts the 10 m terrain and refuses one whose grid does not match its array', () => {
    // Arrange
    const s = VALID();
    const base = estimateSessionBytes(sizeOfScenario(7 * MIB, s));
    s.terrainHiRes = { grid: { nx: 600, ny: 600, cellSize: 10 }, elevation: new Float32Array(360_000) };
    // Act
    const claimed = sizeOfScenario(7 * MIB, s);
    // Assert
    expect(claimed.hiResCells).toBe(360_000);
    expect(estimateSessionBytes(claimed)).toBeGreaterThan(base);
    expect(estimateSessionBytes(claimed)).toBe(base + MODEL_MARGIN * 12 * 360_000);
    expect(checkSession(7 * MIB, s, LIMIT).ok).toBe(true);
    for (const wrong of [new Float32Array(359_999), new Float32Array(360_001), new Float32Array(0), [1, 2, 3], 'x', null, undefined, 5]) {
      const t = VALID();
      t.terrainHiRes = { grid: { nx: 600, ny: 600, cellSize: 10 }, elevation: wrong };
      expect(checkSession(7 * MIB, t, LIMIT).ok, String(wrong)).toBe(false);
    }
    const noGrid = VALID();
    noGrid.terrainHiRes = { elevation: new Float32Array(4) };
    expect(checkSession(7 * MIB, noGrid, LIMIT).ok).toBe(false);
    const stringGrid = VALID();
    stringGrid.terrainHiRes = { grid: { nx: '600', ny: 600, cellSize: 10 }, elevation: new Float32Array(360_000) };
    expect(checkSession(7 * MIB, stringGrid, LIMIT).ok).toBe(false);
    expect(sizeOfScenario(1, { ...VALID(), terrainHiRes: undefined }).hiResCells).toBe(0);
    expect(sizeOfScenario(1, { ...VALID(), terrainHiRes: null }).hiResCells).toBe(0); // the engine treats null as none
  });

  /**
   * What:  the estimates for the scenario shapes that the app sends.
   * Why:   a fix of the guard could refuse scenarios that worked before.
   * ELI18: Normal scenarios get the same figures as before.
   */
  it('takes the scenarios of the app exactly as before: the same estimates for the shapes of the plan (30 m, 20 m and 10 m cells over 3 to 9 km), and Finest over 9 km still fits a 16 GB computer with 3 sessions', () => {
    // Arrange
    // figures from the code of 0.9.0 before this fix, for a scenario of this shape (a square, extent = n x cell) and no 10 m terrain array
    const before: [number, number, number, number][] = [
      [3000, 30, 1.7, 97_191_956],
      [6000, 30, 6.5, 364_965_786],
      [9000, 30, 14.5, 547_291_242],
      [6000, 10, 46.5, 1_348_638_106],
      [9000, 10, 104.8, 2_694_632_068],
      [6000, 20, 12.8, 543_726_084],
    ];
    // Act and assert, one shape at a time
    for (const [ext, cell, frameMiB, estimate] of before) {
      const n = Math.round(ext / cell);
      const grid = { nx: n, ny: n, cellSize: cell };
      const s = { extent: ext, terrain: { grid }, fuel: { grid }, options: { maxEmbers: 1000 } };
      expect(checkSession(frameMiB * MIB, s, undefined).estimate, `${ext} m at ${cell} m`).toBe(estimate);
    }
    // Arrange: the largest shape, with its 10 m terrain
    // with the 10 m terrain the real builder sends (src/scenario/build.ts), over 9 km at 10 m: the 12 bytes a cell make it 18.5 MiB more
    const n = 900;
    const grid = { nx: n, ny: n, cellSize: 10 };
    const nine = { extent: 9000, terrain: { grid }, fuel: { grid }, terrainHiRes: { grid, elevation: new Float32Array(n * n) }, options: { maxEmbers: 32_000 } };
    // Act
    const verdict = checkSession(104.8 * MIB, nine, defaultMaxSessionMib(16 * 1024 * MIB, 3) * MIB);
    // Assert
    expect(verdict.ok).toBe(true);
    expect(mib(verdict.estimate)).toBeLessThan(3000);
  });

  it('checks a scenario against a limit: fits, does not fit, and always fits when there is no limit', () => {
    const scenario = { extent: 6000, terrain: { grid: { nx: 200, ny: 200 } }, fuel: { grid: { nx: 200, ny: 200 } }, options: {} };
    const need = checkSession(7 * MIB, scenario, undefined);
    expect(need.ok).toBe(true);
    expect(need.limit).toBe(Infinity);
    expect(need.estimate).toBe(estimateSessionBytes(sizeOfScenario(7 * MIB, scenario)));
    expect(checkSession(7 * MIB, scenario, need.estimate).ok).toBe(true); // exactly at the limit
    const over = checkSession(7 * MIB, scenario, need.estimate - 1);
    expect(over).toMatchObject({ ok: false, estimate: need.estimate, limit: need.estimate - 1 });
  });

  it('keeps the margin it says it has: the model is the repository\'s own and the margin is a whole 2', () => {
    expect(MODEL_MARGIN).toBe(2);
  });
});

describe('the default of --max-session-mib', () => {
  it('is 60% of the computer\'s memory divided by the sessions that may run at once, in MiB', () => {
    expect(defaultMaxSessionMib(16 * 1024 * MIB, 3)).toBe(3276); // 0.6 x 16384 / 3
    expect(defaultMaxSessionMib(16 * 1024 * MIB, 1)).toBe(9830);
    expect(defaultMaxSessionMib(8 * 1024 * MIB, 4)).toBe(1228);
    expect(defaultMaxSessionMib(64 * 1024 * MIB, 4)).toBe(9830);
  });

  it('is at least 256 MiB, so a small computer can run the small scenarios, and copes with a session count of 0 or a fraction', () => {
    expect(defaultMaxSessionMib(1024 * MIB, 4)).toBe(256);
    expect(defaultMaxSessionMib(0, 3)).toBe(256);
    expect(defaultMaxSessionMib(16 * 1024 * MIB, 0)).toBe(9830);
    expect(defaultMaxSessionMib(16 * 1024 * MIB, 2.9)).toBe(4915);
  });

  it('counts on the limit of the container or control group when it is lower than the computer\'s memory, and on the computer\'s when there is none (0, a huge figure or nothing)', () => {
    const total = 16 * 1024 * MIB;
    expect(availableMemory(total, 4 * 1024 * MIB)).toBe(4 * 1024 * MIB);
    for (const none of [undefined, 0, -1, total, total * 4, 2 ** 63]) expect(availableMemory(total, none), String(none)).toBe(total);
    expect(defaultMaxSessionMib(availableMemory(total, 4 * 1024 * MIB), 2)).toBe(1228);
  });

  it('lets every session use its share at once without the sessions together passing 60% of the memory', () => {
    for (const [total, sessions] of [[16, 3], [8, 4], [32, 4], [4, 1]] as const) expect(defaultMaxSessionMib(total * 1024 * MIB, sessions) * sessions).toBeLessThanOrEqual(0.6 * total * 1024 + 1);
  });
});

describe('sizes that are not what they look like', () => {
  const grid = (nx: number, ny: number, cellSize: number): unknown => ({ extent: 3000, terrain: { grid: { nx, ny, cellSize } }, fuel: { grid: { nx, ny, cellSize } } });

  /**
   * What:  the fire cells counted for grids of 40,000 x 1, 1 x 40,000 and 100 x 100.
   * Why:   a grid of few cells but one very long side would pass the limit and then take gigabytes for the fire-induced wind.
   * ELI18: A grid is very long and very thin. The engine needs memory for a full square. The host counts the full square.
   */
  it('sizeOfScenario counts the square of the longer side when a grid is long and thin', () => {
    // Arrange
    const shapes = [grid(40_000, 1, 1), grid(1, 40_000, 1), grid(100, 100, 30)];
    // Act
    const cells = shapes.map((x) => sizeOfScenario(0, x).fireCells);
    // Assert
    expect(cells).toEqual([1.6e9, 1.6e9, 10_000]);
  });

  /**
   * What:  the estimate for cells of a millimetre and for the 10 m cells of the Finest level.
   * Why:   a tiny cell makes each look-up of the engine cover a huge number of cells, whatever the grid holds.
   * ELI18: No real map has cells of one millimetre. The host refuses such a map. It accepts the finest map of the app.
   */
  it('estimateSessionBytes believes no size when the cells are smaller than a metre', () => {
    // Arrange
    const tiny = sizeOfScenario(0, grid(100, 100, 0.001));
    const finest = sizeOfScenario(0, grid(600, 600, 10));
    // Act
    const bytes = [estimateSessionBytes(tiny), estimateSessionBytes(finest)];
    // Assert
    expect(bytes[0]).toBe(Infinity);
    expect(bytes[1]).toBeLessThan(2 ** 31);
  });

  /**
   * What:  ember budgets asked for during a run, against a limit of one and a half times the scenario.
   * Why:   one small message during a run could allocate the memory that the scenario itself was refused.
   * ELI18: A run is in progress. A client asks for a very large number of embers. The host refuses the request.
   */
  it('withMaxEmbers fits the limit only when the budget is a number that fits', () => {
    // Arrange
    const size = sizeOfScenario(0, grid(100, 100, 30));
    const limit = 1.5 * estimateSessionBytes(size);
    const refused = [4e6, '4000000', [4e6], NaN, Infinity, -1, null, undefined, true];
    // Act
    const fits = [8000, ...refused].map((v) => checkSize(withMaxEmbers(size, v), limit).ok);
    // Assert
    expect(fits).toEqual([true, ...refused.map(() => false)]);
  });
});
