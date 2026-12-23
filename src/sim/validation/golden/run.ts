/**
 * Runs a golden scenario (specs.ts) headless and summarises it: burnt area and head rate of spread at the marks, arrival-time and ember
 * landing percentiles, and the snapshot hash at each mark. Used by golden.test.ts, by `npm run golden:update` (scripts/golden-update.mjs,
 * through Vite) and, for the scenario and the hash only, by the cross-engine e2e (e2e/validity-engines.spec.ts). Not imported by application code.
 */
import type { SimSnapshot } from '../../../core/types';
import { Simulation } from '../../simulation';
import { snapshotHash } from '../../testing/hash';
import { quantile } from '../harness';
import marksFile from '../passMarks.json';
import type { GoldenSpec } from './specs';

/**
 * What the hash leaves out: the wall-clock field, the insights since the last picture and the ember landing layer (they describe the display
 * window, not the physics: a coalesced or a run-end snapshot differs there), and, always, the engine info (snapshotHash).
 */
export const GOLDEN_HASH_SKIP: readonly string[] = ['stats.msPerSimMinute', 'insights', 'layers.landing'];

/** The JavaScript engine that made a record. The hash is only exact on the same one: another V8 may round exp, pow or sin differently in the last digit. */
export interface Engine {
  /** One line a person can compare: Node major version, V8 major and minor, platform, processor (`engineKey`). */
  key: string;
  node: string;
  v8: string;
  platform: string;
  arch: string;
}

/** "Node 24, V8 13.6, linux x64": what must be equal for the hashes to be compared. */
export function engineKey(e: Omit<Engine, 'key'>): string {
  return `Node ${e.node.replace(/^v/, '').split('.')[0]}, V8 ${e.v8.split('.').slice(0, 2).join('.')}, ${e.platform} ${e.arch}`;
}

/** The engine running now. */
export function thisEngine(): Engine {
  const e = { node: process.version, v8: process.versions.v8, platform: process.platform as string, arch: process.arch as string };
  return { key: engineKey(e), ...e };
}

export interface Tolerance {
  /** Relative tolerance on every summary number on the engine that recorded the file: 0, identical (passMarks.json `golden`). */
  sameEngine: number;
  /** The same on any other engine, where the hashes are not compared (passMarks.json `golden`, toleranceCrossEngine, and its revisions). */
  crossEngine: number;
}

/** What a new file states: the pass marks written before the first recording. */
export const DEFAULT_TOLERANCE: Tolerance = { sameEngine: marksFile.marks.golden.toleranceSameEngine, crossEngine: marksFile.marks.golden.toleranceCrossEngine };

export interface GoldenRecord {
  id: string;
  title: string;
  tier: string;
  recordedWith: Engine;
  until: number;
  marks: number[];
  /** Burnt area (ha) at each mark. */
  burntAreaHa: number[];
  /** The "Head fire" figure (SimStats.headRos, km/h) at each mark, and its largest value over the run. */
  headRosKmh: number[];
  headRosKmhMax: number;
  /** Arrival time (s from the start) of the burnt cells at the end: the cell count and the percentiles. */
  arrival: { cells: number; p10: number; p25: number; p50: number; p75: number; p90: number };
  /** Weighted travel distance (m) of the ember landings in the domain: the count, the total weight and the percentiles (null when there were none). */
  emberLanding: { count: number; weight: number; p50: number | null; p90: number | null; p99: number | null };
  /** snapshotHash (leaving out GOLDEN_HASH_SKIP) at each mark. */
  hashes: number[];
  hash: number;
  tolerance: Tolerance;
}

const weighted = (ev: { d: number; w: number }[], q: number): number | null => {
  if (!ev.length) return null;
  const s = [...ev].sort((a, b) => a.d - b.d);
  const total = s.reduce((a, b) => a + b.w, 0);
  let c = 0;
  for (const x of s) {
    c += x.w;
    if (c >= q * total) return x.d;
  }
  return s[s.length - 1]!.d;
};

export async function runGolden(spec: GoldenSpec, tolerance: Tolerance = DEFAULT_TOLERANCE): Promise<GoldenRecord> {
  const scenario = await spec.build();
  const marks = new Set(spec.marks);
  const at = new Map<number, { area: number; head: number; hash: number }>();
  let headMax = 0;
  const landings: { d: number; w: number }[] = [];
  const sim = new Simulation(scenario, {
    tier: spec.tier,
    hooks: {
      snapshot: (s: SimSnapshot) => {
        headMax = Math.max(headMax, s.stats.headRos * 3.6);
        if (marks.has(s.time)) at.set(s.time, { area: s.stats.burntAreaHa, head: s.stats.headRos * 3.6, hash: snapshotHash(s, [...GOLDEN_HASH_SKIP]) });
      },
    },
    testHooks: { emberLanding: (ev) => landings.push({ d: ev.travel, w: ev.weight }) },
  });
  sim.spinUp();
  sim.advance(spec.until);
  const arr: number[] = [];
  for (const t of sim.stateView().fire.arrivalTime) if (t <= spec.until) arr.push(t);
  const rows = spec.marks.map((m) => {
    const r = at.get(m);
    if (!r) throw new Error(`${spec.id}: no snapshot at the mark ${m} s`);
    return r;
  });
  return {
    id: spec.id,
    title: spec.title,
    tier: spec.tier,
    recordedWith: thisEngine(),
    until: spec.until,
    marks: [...spec.marks],
    burntAreaHa: rows.map((r) => r.area),
    headRosKmh: rows.map((r) => r.head),
    headRosKmhMax: headMax,
    arrival: { cells: arr.length, p10: quantile(arr, 0.1), p25: quantile(arr, 0.25), p50: quantile(arr, 0.5), p75: quantile(arr, 0.75), p90: quantile(arr, 0.9) },
    emberLanding: { count: landings.length, weight: landings.reduce((a, b) => a + b.w, 0), p50: weighted(landings, 0.5), p90: weighted(landings, 0.9), p99: weighted(landings, 0.99) },
    hashes: rows.map((r) => r.hash),
    hash: rows[rows.length - 1]!.hash,
    tolerance,
  };
}

/** The summary numbers of a record as a flat list (name, value), for comparison and for the diff the update script prints. */
export function summaryOf(r: GoldenRecord): [string, number | null][] {
  return [
    ...r.marks.map((m, i): [string, number] => [`burntAreaHa@${m}s`, r.burntAreaHa[i]!]),
    ...r.marks.map((m, i): [string, number] => [`headRosKmh@${m}s`, r.headRosKmh[i]!]),
    ['headRosKmhMax', r.headRosKmhMax],
    ['arrival.cells', r.arrival.cells],
    ['arrival.p10', r.arrival.p10],
    ['arrival.p25', r.arrival.p25],
    ['arrival.p50', r.arrival.p50],
    ['arrival.p75', r.arrival.p75],
    ['arrival.p90', r.arrival.p90],
    ['emberLanding.count', r.emberLanding.count],
    ['emberLanding.weight', r.emberLanding.weight],
    ['emberLanding.p50', r.emberLanding.p50],
    ['emberLanding.p90', r.emberLanding.p90],
    ['emberLanding.p99', r.emberLanding.p99],
  ];
}

/** Whether two records were made by the same engine (their hashes are then expected to be identical, not just close). */
export const sameEngine = (a: GoldenRecord, b: GoldenRecord): boolean => engineKey(a.recordedWith) === engineKey(b.recordedWith);

/**
 * What differs between a stored and a fresh record. On the engine that recorded the file: every hash, and every summary number beyond
 * `tolerance.sameEngine`. On another engine: the summary numbers beyond `tolerance.crossEngine`; the hashes say nothing there.
 */
export function differences(stored: GoldenRecord, fresh: GoldenRecord): string[] {
  const same = sameEngine(stored, fresh);
  const tolerance = same ? stored.tolerance.sameEngine : stored.tolerance.crossEngine;
  const out: string[] = [];
  const a = summaryOf(stored);
  const b = summaryOf(fresh);
  if (a.length !== b.length) out.push(`the summary has ${b.length} entries, the stored one ${a.length}`);
  for (let i = 0; i < Math.min(a.length, b.length); i++) {
    const [name, x] = a[i]!;
    const y = b[i]![1];
    if (x === y) continue;
    if (x === null || y === null) {
      out.push(`${name}: ${x} stored, ${y} now`);
      continue;
    }
    const rel = Math.abs(y - x) / Math.max(Math.abs(x), 1e-12);
    if (rel > tolerance) out.push(`${name}: ${x} stored, ${y} now (${(100 * (y - x) / (x || 1)).toFixed(4)} percent, tolerance ${100 * tolerance} percent)`);
  }
  if (same) stored.hashes.forEach((h, i) => h !== fresh.hashes[i] && out.push(`snapshot hash at ${stored.marks[i]} s: ${h} stored, ${fresh.hashes[i]} now`));
  return out;
}
