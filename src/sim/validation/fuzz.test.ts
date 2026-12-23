/**
 * Stress and fuzz (plan 15d idea 20; contract 0.10.0, 4.3 item 3): seeded random terrains, weather and ignitions, extremes included
 * (calm and gale, bone dry and saturated, 0 to 100 percent moisture, a 600 m and a 3 km domain, ignitions at the edge and the corner,
 * some starting later), run headless; every snapshot is held against the invariants of passMarks.json (`fuzz`): no NaN, no negative or
 * impossible area, no runaway growth, a burnt cell never un-burns, time never goes back. The cases come from `drawFuzz(seed)`
 * (fuzzCases.ts), so a failing seed printed here is the reproduction. The quick run takes 8 seeds from 1001, SLOW=1 takes 40 and four
 * standard-tier cases; for a long sweep set FUZZ_FROM and FUZZ_N
 * (for example FUZZ_FROM=3001 FUZZ_N=100), FUZZ_STD_FROM and FUZZ_STD_N (0 leaves a tier out), and make the result file with `validity-card.mjs --sweep`. A failure is a finding to
 * report, not something to fix in the solver.
 */
import { describe, expect, it } from 'vitest';
import { BurnState, type SimSnapshot } from '../../core/types';
import { Simulation } from '../simulation';
import { FuzzStream, drawFuzz, type FuzzCase } from './fuzzCases';
import { log, SLOW } from './harness';
import { record } from './propertyKit';

const FROM = Number(process.env['FUZZ_FROM'] ?? 1001);
const N = Number(process.env['FUZZ_N'] ?? (SLOW ? 40 : 8));
/** Where the checker's own test looks for its case: independent of FUZZ_FROM, so a sweep does not change it. */
const FROM_CHECKER = 1001;
const N_STANDARD = Number(process.env['FUZZ_STD_N'] ?? 4);
const FROM_STANDARD = Number(process.env['FUZZ_STD_FROM'] ?? 2001);

interface Outcome {
  seed: number;
  label: string;
  problems: string[];
  /** Known findings seen in the case (fuzzCases.ts, `FuzzStream.findings`). */
  findings: string[];
  snapshots: number;
  wallS: number;
}

/** One case, run to its end; a throw is a problem too (a crash on a legal scenario). */
function runCase(c: FuzzCase): Outcome {
  const stream = new FuzzStream(c);
  const c0 = performance.now();
  const hookM = c.moistureHookPct;
  const sim = new Simulation(c.scenario, {
    tier: c.tier,
    hooks: { snapshot: (s) => stream.push(s) },
    ...(hookM !== null ? { testHooks: { moisture: (m: Float32Array) => void m.fill(hookM) } } : {}),
  });
  try {
    sim.spinUp();
    sim.advance(c.durationS);
  } catch (e) {
    stream.problems.push(`crashed: ${(e as Error).message}`);
  }
  const problems = stream.finish();
  if (stream.snapshots === 0 && problems.length === 0) problems.push('no snapshot was produced');
  return { seed: c.seed, label: c.label, problems, findings: stream.findings, snapshots: stream.snapshots, wallS: (performance.now() - c0) / 1000 };
}

function sweep(from: number, count: number, tier: 'fast' | 'standard'): { failing: Outcome[]; known: number[]; snapshots: number; slowest: number } {
  const failing: Outcome[] = [];
  const known: number[] = [];
  let snapshots = 0;
  let slowest = 0;
  for (let seed = from; seed < from + count; seed++) {
    const o = runCase(drawFuzz(seed, tier));
    snapshots += o.snapshots;
    slowest = Math.max(slowest, o.wallS);
    log(`F-fuzz ${o.label}: ${o.snapshots} snapshots, ${o.wallS.toFixed(1)} s${o.problems.length ? `; PROBLEMS ${o.problems.join(' | ')}` : ''}${o.findings.length ? `; KNOWN FINDING ${o.findings[0]}` : ''}`);
    if (o.problems.length) failing.push(o);
    if (o.findings.length) known.push(o.seed);
  }
  return { failing, known, snapshots, slowest };
}

const message = (failing: Outcome[]): string => failing.map((o) => `[${o.label}] ${o.problems.join(' | ')}`).join('\n');

describe('F-fuzz: random terrains, weather and ignitions never break the invariants', () => {
  /**
   * What:  every snapshot of the seeded Fast-tier cases against the invariants (no NaN, no impossible area, no runaway growth, no cell that un-burns).
   * Why:   an extreme but legal setup could give nonsense on the screen, and no ordinary scenario would show it.
   * ELI18: We try many strange fires. No number may be impossible.
   */
  it.skipIf(N === 0)(`F-fuzz: no invariant breaks when ${N} seeded fast-tier cases run from seed ${FROM}`, () => {
    // Arrange
    const none: number[] = [];
    // Act
    const r = sweep(FROM, N, 'fast');
    record('F-fuzz-fast', { from: FROM, cases: N, snapshots: r.snapshots, failingSeeds: r.failing.map((o) => o.seed), knownFindingF3Seeds: r.known, slowestS: r.slowest });
    // Assert
    expect(r.failing.map((o) => o.seed), `fuzz invariants broke (a finding to report with these seeds, not to fix in the solver):\n${message(r.failing)}`).toEqual(none);
  }, 3600000);

  /**
   * What:  the same invariants with the 3-D air (Standard tier) on small domains.
   * Why:   the 3-D air could blow up in a gale or on a cliff, and the Fast-tier cases would not show it.
   * ELI18: We try strange fires with the full air model. No number may be impossible.
   */
  it.skipIf(!SLOW || N_STANDARD === 0)('F-fuzz: no invariant breaks when seeded standard-tier cases run on a small domain with the 3-D air (four, FUZZ_STD_N for more) [SLOW]', () => {
    // Arrange
    const none: number[] = [];
    // Act
    const r = sweep(FROM_STANDARD, N_STANDARD, 'standard');
    record('F-fuzz-standard', { from: FROM_STANDARD, cases: N_STANDARD, snapshots: r.snapshots, failingSeeds: r.failing.map((o) => o.seed), knownFindingF3Seeds: r.known, slowestS: r.slowest });
    // Assert
    expect(r.failing.map((o) => o.seed), `fuzz invariants broke in the standard tier (a finding to report with these seeds):\n${message(r.failing)}`).toEqual(none);
  }, 3600000);
});

describe('FuzzStream: the checker behind the sweep', () => {
  /** The last two snapshots of a short real case (embers off), as copies a test may damage. */
  const pair = (): { c: FuzzCase; a: SimSnapshot; b: SimSnapshot } => {
    const c = Array.from({ length: 40 }, (_, i) => drawFuzz(FROM_CHECKER + i)).find((x) => !x.embers && x.ignitions.some((g) => g.time === 0))!;
    const snaps: SimSnapshot[] = [];
    const sim = new Simulation(c.scenario, { tier: c.tier, hooks: { snapshot: (s) => snaps.push(s) } });
    sim.spinUp();
    sim.advance(600);
    return { c, a: structuredClone(snaps[snaps.length - 2]!), b: structuredClone(snaps[snaps.length - 1]!) };
  };
  const burnt = (s: SimSnapshot): number => s.fire.arrivalTime.findIndex((t) => Number.isFinite(t));

  /**
   * What:  two snapshots of an ordinary run, untouched, give no problem.
   * Why:   a checker that always complains would be switched off, and the sweep with it.
   * ELI18: A good fire must pass the check.
   */
  it('FuzzStream reports nothing when the snapshots are as the engine made them', () => {
    // Arrange
    const { c, a, b } = pair();
    const stream = new FuzzStream(c);
    // Act
    stream.push(a);
    stream.push(b);
    // Assert
    expect(stream.finish()).toEqual([]);
  });

  /** The findings when a head rate of 5 m/s is shown with no cell burning, and the last snapshot comes 600 s later with the area times `growth`. */
  const alone = (growth: number): string[] => {
    const { c, a, b } = pair();
    a.stats.headRos = 5;
    a.stats.burningCells = 0;
    b.time = a.time + 600;
    b.stats.burntAreaHa = a.stats.burntAreaHa * growth;
    const stream = new FuzzStream(c);
    stream.push(a);
    stream.push(b);
    return stream.findings;
  };

  /**
   * What:  a head rate that stays on the screen after the fire has stopped is counted as finding F3.
   * Why:   the count on the validation card would be zero while the tile is wrong.
   * ELI18: The fire has stopped, but the screen still shows a speed. The check must see it.
   */
  it('FuzzStream counts finding F3 when a head rate is shown, no cell burns and the fire does not grow', () => {
    // Arrange
    const growth = 1;
    // Act
    const found = alone(growth);
    // Assert
    expect(found.join(' | ')).toMatch(/^F3: head fire of 5 m\/s shown/);
  });

  /**
   * What:  a head rate shown while the front is still moving is not counted, also when no cell is marked as burning.
   * Why:   the first version of the count did so in more than half of the cases, and the card would have said it.
   * ELI18: The fire still moves. The speed on the screen is good. The check must stay quiet.
   */
  it('FuzzStream does not count finding F3 when the fire still grows', () => {
    // Arrange
    const growth = 1.5;
    // Act
    const found = alone(growth);
    // Assert
    expect(found).toEqual([]);
  });

  /** Each way to damage the second snapshot, and the words of the problem it must raise. */
  const damages: { name: string; says: RegExp; damage: (a: SimSnapshot, b: SimSnapshot, c: FuzzCase) => void }[] = [
    { name: 'an arrival time is NaN', says: /NaN in arrivalTime/, damage: (_a, b) => void (b.fire.arrivalTime[0] = NaN) },
    { name: 'a rate of spread is NaN', says: /NaN in ros/, damage: (_a, b) => void (b.fire.ros[0] = NaN) },
    { name: 'a statistic is not finite', says: /non-finite stat perimeterKm/, damage: (_a, b) => void (b.stats.perimeterKm = Infinity) },
    { name: 'the burnt area is negative', says: /negative burnt area/, damage: (_a, b) => void (b.stats.burntAreaHa = -1) },
    { name: 'the burnt area is larger than the domain', says: /burnt area above the domain/, damage: (_a, b) => void (b.stats.burntAreaHa = 1e9) },
    { name: 'the burnt area falls', says: /burnt area decreased/, damage: (a, b) => void (b.stats.burntAreaHa = a.stats.burntAreaHa / 2) },
    { name: 'a burnt cell loses its arrival time', says: /changed its arrival time/, damage: (a, b) => void (b.fire.arrivalTime[burnt(a)] = Infinity) },
    { name: 'a burnt cell is unburnt again', says: /went back to an earlier state/, damage: (a, b) => void (b.fire.burnState[burnt(a)] = BurnState.Unburnt) },
    { name: 'the largest rate of spread is above the cap', says: /rate of spread above the cap/, damage: (_a, b) => void (b.stats.maxRos = 7) },
    { name: 'the head rate of spread is above the cap', says: /head rate of spread above the cap/, damage: (_a, b) => void (b.stats.headRos = 7) },
    { name: 'the time goes back', says: /time went back/, damage: (a, b) => void (b.time = a.time - 60) },
    { name: 'a far corner burns at once', says: /runaway growth/, damage: (_a, b) => void (b.fire.arrivalTime[farCell(b)] = 1) },
  ];
  /** The unburnt cell farthest from the burnt ones. */
  const farCell = (s: SimSnapshot): number => {
    const n = Math.round(Math.sqrt(s.fire.arrivalTime.length));
    const k0 = burnt(s);
    let best = 0;
    let at = 0;
    for (let k = 0; k < n * n; k++) {
      const d = Math.hypot((k % n) - (k0 % n), Math.floor(k / n) - Math.floor(k0 / n));
      if (d > best && !Number.isFinite(s.fire.arrivalTime[k]!)) {
        best = d;
        at = k;
      }
    }
    return at;
  };

  for (const d of damages) {
    /**
     * What:  one damaged value in the second of two real snapshots is named by the checker.
     * Why:   the sweep could pass because it looks at nothing.
     * ELI18: We break one number on purpose. The check must see it.
     */
    it(`FuzzStream names the problem when ${d.name}`, () => {
      // Arrange
      const { c, a, b } = pair();
      d.damage(a, b, c);
      const stream = new FuzzStream(c);
      // Act
      stream.push(a);
      stream.push(b);
      // Assert
      expect(stream.finish().join(' | ')).toMatch(d.says);
    });
  }
});
