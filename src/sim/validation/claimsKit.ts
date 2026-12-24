/**
 * The claims register as data (claims.json) and what is made from it: the page docs/validity/claims.md, the figures filled into known errors,
 * the per-release card (card.json) and the checks that a register entry says something true about its checks. Pure functions over plain
 * data, shared by claims.test.ts and scripts/validity-card.mjs. Not imported by application code.
 */
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { CardData } from './cardData';

export const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../../..');
export const rel = (...p: string[]): string => resolve(ROOT, ...p);

export type ClaimStatus = 'checked' | 'partly' | 'unchecked' | 'known gap';
export const STATUSES: readonly ClaimStatus[] = ['checked', 'partly', 'unchecked', 'known gap'];

export interface Check {
  file: string;
  /** A fragment of the title of a describe, it or test in the file. */
  title: string;
}

export interface Claim {
  id: string;
  area: string;
  claim: string;
  shownIn: string;
  source: string;
  comparedWith: string;
  checks: Check[];
  /** A measurement stored in a file (not a test that re-runs). */
  measurements: { file: string; what: string }[];
  passMark: string;
  passMarkSet: 'with the existing check' | 'before the check ran' | 'after measuring' | 'none';
  /** The pass mark(s) of passMarks.json this claim's check was held to; several joined with '+'. */
  passMarkId?: string;
  /** The committed page that holds a pass mark written before the runs of a study (in place of passMarkId). */
  passMarkFile?: string;
  knownError: string;
  status: ClaimStatus;
  note: string;
  /** The plain words the card shows for a known gap. */
  cardLine?: string;
  /** What a comparison with measured fires found, in plain words for the card (not for a known gap). */
  cardFires?: string;
  /** What a measurement of the simulation itself found, in plain words for the card (not for a known gap). */
  cardStudy?: string;
  insightKinds?: string[];
  specItems?: number[];
}

export interface ClaimsFile {
  about: string;
  scope: string;
  statuses: Record<ClaimStatus, string>;
  claims: Claim[];
}

const readJson = <T>(...p: string[]): T => JSON.parse(readFileSync(rel(...p), 'utf8')) as T;

export const loadClaims = (): ClaimsFile => readJson<ClaimsFile>('src/sim/validation/claims.json');

// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// The data files a known error or the card reads
// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────

export interface RunFile {
  /** The release the run was made for ("0.10.0"). */
  release: string;
  ranAt: string;
  node: string;
  platform: string;
  command: string;
  /** The tests of the run (from the vitest JSON report). */
  tests: { file: string; title: string; fullName: string; status: 'passed' | 'failed' | 'skipped' }[];
  /** What the checks measured (FIRESIM_VALIDITY_OUT): by record id; an id recorded more than once is a list. */
  measures: Record<string, Record<string, unknown> | Record<string, unknown>[]>;
}

export interface TiersFile {
  headline: string;
  sites: Record<string, Record<'noembers' | 'embers', { pairs: { a: string; areaRatioBoverA: Record<string, number>; meetsMark?: unknown }[] }>>;
  [k: string]: unknown;
}

/** How far the 3-D tiers are from the Fast tier in burnt area at the end of the run (percent, without sign), over every comparison that has a pass mark. */
export function tierSpan(t: Pick<TiersFile, 'sites'>): CardData['tiers'] {
  const off = Object.values(t.sites)
    .flatMap((s) => [...s.noembers.pairs, ...s.embers.pairs])
    .filter((p) => p.a === 'F30' && p.meetsMark)
    .map((p) => Math.round(Math.abs(p.areaRatioBoverA[String(Math.max(...Object.keys(p.areaRatioBoverA).map(Number)))]! - 1) * 100));
  if (!off.length || off.some((x) => !Number.isFinite(x))) throw new Error('tierSpan: no comparison with the Fast tier');
  return { compared: off.length, leastPct: Math.min(...off), mostPct: Math.max(...off) };
}

export interface CrossEngineFile {
  summary: string;
  [k: string]: unknown;
}

export interface Sources {
  /** null until the run of this release is recorded (scripts/validity-card.mjs --merge). */
  run: RunFile | null;
  conv: Record<string, { pairs: { a: string; b: string; areaRatioAtEnd: number; jaccard: number; arrivalErrorMinAbs: { p50: number; p90: number } }[] }>;
  tiers: TiersFile;
  /** null until the cross-engine check of this release is recorded (e2e/validity-engines.spec.ts). */
  engines: CrossEngineFile | null;
  /** null until the long sweep of this release is recorded (scripts/validity-card.mjs --sweep). */
  sweep: { fast: SweepPart; standard: SweepPart } | null;
  /** The comparison with the Annaburroo grass fires, computed from the study's tables. */
  grass: Record<'formula' | 'formulaSteady' | 'formulaOwnState' | 'run' | 'run30' | 'runNoSlowStart', GrassMeasures>;
  /** What another rule for cliffs changes, computed from the tables of studies/cliff-effect. */
  cliffs: CliffMeasures;
}

/** Today's rule for cliffs (every cliff is a wall) against "only bare rock stops the fire", in the groups with embers on. */
export interface CliffMeasures {
  /** All runs of the study. */
  runs: number;
  hours: number;
  groups: number;
  /** Groups where the change is over the decision rule of the study. */
  groupsThatMatter: number;
  /** Smallest and largest of the groups: mean burnt area with the other rule over the mean with today's. */
  areaRatioMin: number;
  areaRatioMax: number;
}

/** The part of results/groups.json that the measures need. */
export interface CliffGroups {
  runs: number;
  hours: number;
  rows: { embers: boolean; A: { areaHa: number }; C: { areaHa: number }; AC: { any: boolean } }[];
}

export function cliffMeasures(study: CliffGroups): CliffMeasures {
  const rows = study.rows.filter((r) => r.embers);
  const ratios = rows.map((r) => r.C.areaHa / r.A.areaHa);
  if (!rows.length || ratios.some((x) => !Number.isFinite(x))) throw new Error('cliffMeasures: no group with embers on, or a group without an area');
  return { runs: study.runs, hours: study.hours, groups: rows.length, groupsThatMatter: rows.filter((r) => r.AC.any).length, areaRatioMin: Math.min(...ratios), areaRatioMax: Math.max(...ratios) };
}

/** How a set of speeds agrees with the measured ones: the measures of studies/simulation-validity/annaburroo/METHOD.md, section 8, in percent. */
export interface GrassMeasures {
  fires: number;
  mape: number;
  /** Sum of (FireSim - measured) over the sum of the measured. */
  bias: number;
  /** The same without its sign, for "x percent too low". */
  biasSize: number;
  within35: number;
  /** Middle value of FireSim / measured. */
  medianShare: number;
}

/** The measures of one column of a table of the study against the measured speed in another. */
export function grassMeasures(csv: string, measured: string, predicted: string): GrassMeasures {
  const [head, ...rows] = csv.trim().split(/\r?\n/).map((l) => l.split(','));
  const [o, p] = [head!.indexOf(measured), head!.indexOf(predicted)];
  const pairs = rows.map((r) => [Number(r[p]), Number(r[o])] as const);
  if (o < 0 || p < 0 || !pairs.length || pairs.some(([x, y]) => !Number.isFinite(x) || !(y > 0))) throw new Error(`grassMeasures: ${measured} or ${predicted} is missing`);
  const n = pairs.length;
  const sum = (f: (x: number, y: number) => number): number => pairs.reduce((a, [x, y]) => a + f(x, y), 0);
  const share = pairs.map(([x, y]) => x / y).sort((a, b) => a - b);
  const bias = (100 * sum((x, y) => x - y)) / sum((_, y) => y);
  return {
    fires: n,
    mape: (100 * sum((x, y) => Math.abs(x - y) / y)) / n,
    bias,
    biasSize: Math.abs(bias),
    within35: (100 * sum((x, y) => (Math.abs(x - y) <= 0.35 * y ? 1 : 0))) / n,
    medianShare: 50 * (share[Math.floor((n - 1) / 2)]! + share[Math.ceil((n - 1) / 2)]!),
  };
}

export interface SweepPart {
  from: number;
  cases: number;
  snapshots: number;
  casesWithProblems: number;
  /** Finding F3: a head rate is still shown when the fire has stopped (FuzzStream). */
  f3Count: number;
  f3Seeds: number[];
}

const readIfThere = <T>(p: string): T | null => (existsSync(rel(p)) ? readJson<T>(p) : null);

export function loadSources(): Sources {
  const table = (n: number): string => readFileSync(rel(`studies/simulation-validity/annaburroo/level${n}.csv`), 'utf8');
  return {
    cliffs: cliffMeasures(readJson<CliffGroups>('studies/cliff-effect/results/groups.json')),
    grass: {
      formula: grassMeasures(table(1), 'ros_ms', 'formula_ms'),
      formulaSteady: grassMeasures(table(1), 'rss_ms', 'formula_ms'),
      formulaOwnState: grassMeasures(table(1), 'ros_ms', 'formula_own_state_ms'),
      run: grassMeasures(table(2), 'whole_fire_ms', 'main_ms'),
      run30: grassMeasures(table(2), 'whole_fire_ms', 'cell30_ms'),
      runNoSlowStart: grassMeasures(table(2), 'whole_fire_ms', 'nobuild_ms'),
    },
    run: readIfThere<RunFile>('src/sim/validation/results/validity-run.json'),
    conv: readJson<Sources['conv']>('studies/desktop-simulation/01-cost-vs-detail/data/convergence-diff.json'),
    tiers: readJson<TiersFile>('studies/simulation-validity/tiers/summary.json'),
    engines: readIfThere<CrossEngineFile>('src/sim/validation/results/cross-engine.json'),
    sweep: readIfThere<NonNullable<Sources['sweep']>>('src/sim/validation/results/fuzz-sweep.json'),
  };
}

const pick = (obj: unknown, path: string[]): unknown => path.reduce<unknown>((o, k) => (o && typeof o === 'object' ? (o as Record<string, unknown>)[k] : undefined), obj);

/** One placeholder's value: `run:ID.field`, `conv:set.A-B.areaPct|jaccardPct`, `tiers:path`, `engines:path`, `sweep:path`, `grass:set.measure`, `cliffs:measure`; a format after `|` (`pct`, `d2`). */
export function figure(ref: string, src: Sources): string {
  const [spec, fmt] = ref.split('|');
  const [kind, path] = [spec!.slice(0, spec!.indexOf(':')), spec!.slice(spec!.indexOf(':') + 1)];
  let v: unknown;
  if (kind === 'run') {
    const dot = path.indexOf('.');
    const rec = src.run?.measures[path.slice(0, dot)];
    v = Array.isArray(rec) ? rec.map((r) => pick(r, path.slice(dot + 1).split('.'))) : pick(rec, path.slice(dot + 1).split('.'));
  } else if (kind === 'conv') {
    const [set, pair, what] = path.split('.');
    const [a, b] = pair!.split('-');
    const p = src.conv[set!]?.pairs.find((x) => x.a === a && x.b === b);
    if (!p) throw new Error(`no pair ${pair} in ${set}`);
    v = what === 'areaPct' ? Math.round((p.areaRatioAtEnd - 1) * 100) : what === 'jaccardPct' ? Math.round(p.jaccard * 100) : undefined;
  } else if (kind === 'tiers') v = pick(src.tiers, path.split('.'));
  else if (kind === 'engines') v = pick(src.engines, path.split('.'));
  else if (kind === 'sweep') v = pick(src.sweep, path.split('.'));
  else if (kind === 'grass') v = pick(src.grass, path.split('.'));
  else if (kind === 'cliffs') v = pick(src.cliffs, path.split('.'));
  if (v === undefined || v === null) throw new Error(`no figure for {{${ref}}}`);
  if (typeof v === 'number') {
    if (fmt === 'pct') return `${v >= 0 ? '+' : ''}${(v * 100).toFixed(1)} percent`;
    if (fmt?.startsWith('d')) return v.toFixed(Number(fmt.slice(1)));
    return String(v);
  }
  return String(v);
}

/** What stands in for a sentence whose figure this release has not recorded yet. */
export const PENDING_SENTENCE = 'The figures of this release are not recorded yet.';

const isPending = (ref: string, src: Sources): boolean => (ref.startsWith('run:') && src.run === null) || (ref.startsWith('engines:') && src.engines === null) || (ref.startsWith('sweep:') && src.sweep === null);

/** Fills `{{ref}}` placeholders. A sentence that needs a file not recorded yet is replaced as a whole: half a sentence would read as a result. */
export function fill(text: string, src: Sources): string {
  const refs = (s: string): string[] => [...s.matchAll(/\{\{([^}]+)\}\}/g)].map((m) => m[1]!);
  const out: string[] = [];
  for (const sentence of text.split(/(?<=[.?!]|\}\})\s+(?=[A-Z{])/)) {
    const pending = refs(sentence).some((x) => isPending(x, src));
    const said = pending ? PENDING_SENTENCE : sentence.replace(/\{\{([^}]+)\}\}/g, (_, ref: string) => figure(ref, src));
    if (said !== PENDING_SENTENCE || !out.includes(said)) out.push(said);
  }
  return out.join(' ');
}

// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// Does what a claim says about its checks hold?
// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────

/** Whether a check names a real test: the file exists and a describe, it or test call in it has the title fragment. */
export function checkProblem(c: Check): string | null {
  const path = rel(c.file);
  if (!existsSync(path)) return `${c.file} does not exist`;
  if (!c.title) return `${c.file}: no title`;
  // The line must begin with the call: a comment that says the words is not a test, and neither is one that never runs (.skip, .todo).
  const lines = readFileSync(path, 'utf8').split('\n').map((l) => l.trim());
  const found = lines.some((l) => /^(describe|it|test)[.(]/.test(l) && !/^(describe|it|test)\.(skip|todo)\(/.test(l) && l.includes(c.title));
  return found ? null : `${c.file}: no describe, it or test with the title fragment "${c.title}"`;
}

export function claimProblems(f: ClaimsFile, passMarkIds: string[]): string[] {
  const out: string[] = [];
  const ids = new Set<string>();
  for (const c of f.claims) {
    const at = (m: string): void => void out.push(`${c.id}: ${m}`);
    if (ids.has(c.id)) at('duplicate id');
    ids.add(c.id);
    for (const k of ['area', 'claim', 'shownIn', 'source', 'comparedWith', 'passMark', 'knownError'] as const) if (!c[k]?.trim()) at(`empty ${k}`);
    if (!STATUSES.includes(c.status)) at(`unknown status ${c.status}`);
    for (const k of c.checks) {
      const p = checkProblem(k);
      if (p) at(p);
    }
    for (const m of c.measurements) if (!existsSync(rel(m.file))) at(`measurement ${m.file} does not exist`);
    const evidence = c.checks.length + c.measurements.length;
    if (c.status === 'checked' && c.checks.length === 0) at('status checked needs at least one test');
    if (c.status === 'partly' && evidence === 0) at('status partly needs a test or a measurement');
    if (c.status === 'unchecked' && evidence > 0) at('status unchecked but it names checks');
    if (c.checks.length === 0 && c.passMarkSet !== 'none' && c.measurements.length === 0) at('no check, so no pass mark can have been set');
    for (const id of c.passMarkId?.split('+') ?? []) if (!passMarkIds.includes(id)) at(`pass mark ${id} is not in passMarks.json`);
    if (c.passMarkSet === 'before the check ran' && !c.passMarkId && !c.passMarkFile) at('a pre-registered pass mark must name its id in passMarks.json, or the page that holds it');
    if (c.passMarkFile && !existsSync(rel(c.passMarkFile))) at(`pass mark page ${c.passMarkFile} does not exist`);
    if (c.cardLine && c.status !== 'known gap') at('cardLine is for a known gap');
    if ((c.cardFires || c.cardStudy) && c.status === 'known gap') at('a known gap has no result for the card');
    if ((c.cardFires || c.cardStudy) && evidence === 0) at('a result for the card needs a test or a measurement');
    if (c.status === 'known gap' && !c.note.trim() && !c.knownError.trim()) at('a known gap says what is not known');
  }
  return out;
}

// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// The page docs/validity/claims.md
// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────

const cell = (s: string): string => s.replace(/\|/g, '\\|').replace(/\n/g, ' ');

export function claimsMarkdown(f: ClaimsFile, src: Sources): string {
  const count = (s: ClaimStatus): number => f.claims.filter((c) => c.status === s).length;
  const lines: string[] = [
    '# Claims register',
    '',
    '<!-- Generated by scripts/validity-card.mjs from src/sim/validation/claims.json. Do not edit by hand: edit the JSON and run the script. -->',
    '',
    fill(f.about, src),
    '',
    `**Scope.** ${f.scope}`,
    '',
    `**${f.claims.length} claims:** ${count('checked')} checked, ${count('partly')} partly, ${count('unchecked')} unchecked, ${count('known gap')} known gaps. ${f.claims.some((c) => c.cardFires) ? `**Compared with measured fires: ${f.claims.filter((c) => c.cardFires).map((c) => c.id).join(', ')}, and nothing else.**` : '**Nothing in this register has been compared with a recorded fire.**'} Every "checked" is a check against a formula, a published rule of thumb or a property; \`comparedWith\` says which.`,
    '',
    '## What the statuses mean',
    '',
    ...STATUSES.map((s) => `- **${s}**: ${f.statuses[s]}`),
    '',
    '## The register',
    '',
    '| Id | Status | Claim | Shown in | Source | Compared with | Check (a test: file, title) | Pass mark (when set) | Known error |',
    '|---|---|---|---|---|---|---|---|---|',
  ];
  for (const c of f.claims) {
    const checks = [...c.checks.map((k) => `\`${k.file}\`: ${k.title || '(the file)'}`), ...c.measurements.map((m) => `measurement \`${m.file}\`: ${m.what}`)];
    lines.push(
      `| ${c.id} | ${c.status} | ${cell(c.claim)} | ${cell(c.shownIn)} | ${cell(c.source)} | ${cell(c.comparedWith)} | ${checks.length ? cell(checks.join('<br>')) : '**none**'} | ${cell(c.passMark)} (${c.passMarkSet}${c.passMarkId ? `: passMarks.json ${c.passMarkId}` : ''}${c.passMarkFile ? `: \`${c.passMarkFile}\`` : ''}) | ${cell(fill(c.knownError, src))}${c.note ? ` ${cell(fill(c.note, src))}` : ''} |`,
    );
  }
  const kinds = f.claims.flatMap((c) => c.insightKinds ?? []);
  lines.push('', '## Insight card kinds covered', '', kinds.length ? kinds.map((k) => `\`${k}\``).join(', ') : 'none', '', '## Open issues of the specification covered (section 16)', '', f.claims.flatMap((c) => c.specItems ?? []).join(', '), '');
  return `${lines.join('\n')}\n`;
}

// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// The per-release card (card.json): the words are code (src/ui/validityCard.ts), the figures are here
// ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────

export type { CardData };

const PROPERTY_FILES = ['src/sim/validation/properties.test.ts', 'src/sim/validation/convergence.test.ts'];
const FINDING = '[known finding';

export function buildCard(f: ClaimsFile, src: Sources, goldenIds: string[], golden: { tier: string }[]): CardData {
  const t = src.run?.tests ?? [];
  const props = t.filter((x) => PROPERTY_FILES.includes(x.file) && x.title.startsWith('P-') && x.status !== 'skipped');
  const findings = props.filter((x) => x.title.includes(FINDING)).length;
  const gt = t.filter((x) => x.file.endsWith('golden/golden.test.ts') && x.fullName.includes('a run gives the stored summary and snapshot hash') && goldenIds.some((id) => x.title.startsWith(`${id}:`)) && x.status !== 'skipped');
  const count = (s: ClaimStatus): number => f.claims.filter((c) => c.status === s).length;
  const fz = [src.run?.measures['F-fuzz-fast'], src.run?.measures['F-fuzz-standard']].flatMap((r) => (r && !Array.isArray(r) ? [r] : []));
  // The SLOW run's fast cases (1001 to 1040) and the long sweep's (3001 to 3500) are different seeds; the sweep's standard seeds (2001 to 2020) include the run's four.
  const runFast = fz.find((r) => r['from'] === 1001);
  const cases = Number(runFast?.['cases'] ?? 0) + (src.sweep?.fast.cases ?? 0) + (src.sweep?.standard.cases ?? 0);
  const failing = [...fz.flatMap((r) => (r['failingSeeds'] as number[] | undefined) ?? [])];
  if (failing.length || src.sweep?.fast.casesWithProblems || src.sweep?.standard.casesWithProblems) throw new Error(`the stress cases broke an invariant (seeds ${failing.join(', ')}): the words of the card (src/ui/validityCard.ts) do not say that yet`);
  const f3 = ((runFast?.['knownFindingF3Seeds'] as number[] | undefined)?.length ?? 0) + (src.sweep?.fast.f3Count ?? 0) + (src.sweep?.standard.f3Count ?? 0);
  const ce = src.engines as unknown as { same: boolean; scenariosIdentical: number; scenarios: number; marks: number; browser: string; maxRelative: number } | null;
  const pair = (set: string, a: string, b: string): { areaPct: number; blocksPct: number } => {
    const p = src.conv[set]?.pairs.find((x) => x.a === a && x.b === b);
    if (!p) throw new Error(`no pair ${a}-${b} in ${set}`);
    return { areaPct: Math.round((p.areaRatioAtEnd - 1) * 100), blocksPct: Math.round(p.jaccard * 100) };
  };
  return {
    release: src.run?.release ?? null,
    run: src.run && { ranAt: src.run.ranAt, node: src.run.node, platform: src.run.platform },
    claims: { total: f.claims.length, checked: count('checked'), partly: count('partly'), unchecked: count('unchecked'), knownGap: count('known gap') },
    properties: src.run && { total: props.length, hold: props.filter((x) => x.status === 'passed' && !x.title.includes(FINDING)).length, findings },
    goldens: src.run && { total: gt.length, hold: gt.filter((x) => x.status === 'passed').length, tiers: [...new Set(golden.map((g) => g.tier))] },
    fuzz: src.run && src.sweep && { cases, findings: f3 },
    engines: ce && { same: !!ce.same, scenariosIdentical: Number(ce.scenariosIdentical), scenarios: Number(ce.scenarios), marks: Number(ce.marks), browser: String(ce.browser), maxRelativePct: Math.round(Number(ce.maxRelative) * 1e4) / 100 },
    convergence: [
      { site: 'Katoomba', embers: true, cellsM: [30, 10], hours: 4, ...pair('kat6', 'L30', 'L10') },
      { site: 'Katoomba', embers: false, cellsM: [30, 10], hours: 4, ...pair('kat6NoEmbers', 'LN30', 'LN10') },
      { site: 'Warrumbungles', embers: true, cellsM: [30, 10], hours: 2, ...pair('war6', 'W30', 'W10') },
    ],
    tiers: tierSpan(src.tiers),
    fires: f.claims.flatMap((c) => (c.cardFires ? [fill(c.cardFires, src)] : [])),
    studies: f.claims.flatMap((c) => (c.cardStudy ? [fill(c.cardStudy, src)] : [])),
    knownGaps: f.claims.filter((c) => c.status === 'known gap' && c.cardLine).map((c) => fill(c.cardLine!, src)),
  };
}

export const goldenFiles = (): string[] => readdirSync(rel('src/sim/validation/golden')).filter((n) => n.endsWith('.json')).map((n) => n.replace(/\.json$/, ''));
