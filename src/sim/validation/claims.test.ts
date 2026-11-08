/**
 * The claims register (claims.json; plan 15d idea 2): a claim may only say what its checks allow. Every check it names is a real test
 * (a file that exists with a describe, it or test of that title), its status does not claim more than its checks allow, the register
 * covers every row of the model card, every open issue of the specification that the card quotes and every kind of insight card, every
 * pass mark of passMarks.json is used, and the two things made from it (docs/validity/claims.md and the card's data, card.json) are what
 * the register and the measured results produce today. Regenerate them with `node scripts/validity-card.mjs`.
 */
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { describeModel, SPEC_OPEN_ISSUES } from '../../ui/modelInfo';
import { DEFAULT_SETTINGS } from '../../ui/settings';
import { pointIgnition, syntheticScenario } from '../testing/scenarios';
import { buildCard, checkProblem, claimProblems, claimsMarkdown, goldenFiles, loadClaims, loadSources, rel, STATUSES } from './claimsKit';
import marksFile from './passMarks.json';

const claims = loadClaims();

describe('claims register: the entries are sound', () => {
  it('every claim has its fields, a known status, checks that exist, and no status that says more than the checks allow', () => {
    expect(claimProblems(claims, Object.keys(marksFile.marks))).toEqual([]);
  });

  it('a check that does not exist is found (the test of the test)', () => {
    expect(checkProblem({ file: 'src/sim/validation/properties.test.ts', title: 'P-rotation' })).toBeNull();
    expect(checkProblem({ file: 'src/sim/validation/properties.test.ts', title: 'a test nobody wrote' })).toMatch(/no describe, it or test/);
    expect(checkProblem({ file: 'src/sim/validation/nothing.test.ts', title: 'x' })).toMatch(/does not exist/);
    const bad = { ...claims, claims: [{ ...claims.claims[0]!, checks: [{ file: 'src/sim/validation/slope.test.ts', title: 'no such title' }] }] };
    expect(claimProblems(bad, Object.keys(marksFile.marks)).join(' ')).toMatch(/no describe, it or test/);
    const over = { ...claims, claims: [{ ...claims.claims[0]!, status: 'checked' as const, checks: [], measurements: [] }] };
    expect(claimProblems(over, Object.keys(marksFile.marks)).join(' ')).toMatch(/needs at least one test/);
  });

  it('the statuses are the four named and each is described', () => {
    expect(Object.keys(claims.statuses).sort()).toEqual([...STATUSES].sort());
    for (const c of claims.claims) expect(STATUSES).toContain(c.status);
  });

  it('a known gap that the card words has its plain-words line, and no claim is checked without a pass mark', () => {
    for (const c of claims.claims) {
      if (c.status === 'checked') expect(c.passMark.trim().length, c.id).toBeGreaterThan(0);
      if (c.cardLine) {
        expect(c.status, c.id).toBe('known gap');
        expect(c.cardLine, c.id).not.toMatch(/—|\{\{/);
      }
    }
  });

  it('every pass mark of passMarks.json is used by a claim (none is written and then forgotten)', () => {
    const used = new Set(claims.claims.flatMap((c) => c.passMarkId?.split('+') ?? []));
    for (const id of Object.keys(marksFile.marks)) expect(used.has(id), `passMarks.json ${id} is used by no claim`).toBe(true);
  });
});

describe('claims register: it covers what the app shows', () => {
  const sc = syntheticScenario({ ignitions: [pointIgnition('a', -300, 0, 0, 60)] });
  const card = describeModel({ scenario: sc, settings: DEFAULT_SETTINGS });

  it('every row of the model card (At a glance) is the subject of a claim', () => {
    const rows = card.sections.find((s) => s.id === 'glance')!.blocks.flatMap((b) => (b.type === 'rows' ? b.rows.map((r) => r.id) : []));
    expect(rows.length).toBeGreaterThanOrEqual(12);
    for (const id of rows) expect(claims.claims.some((c) => new RegExp(`row ${id}\\b`).test(c.shownIn)), `no claim shown in row ${id}`).toBe(true);
  });

  it('every open issue the card quotes (spec section 16) is in a claim', () => {
    const items = new Set(claims.claims.flatMap((c) => c.specItems ?? []));
    for (const i of SPEC_OPEN_ISSUES) expect(items.has(i.item), `section 16 item ${i.item}`).toBe(true);
  });

  it('every kind of insight card is in a claim', () => {
    const src = readFileSync(rel('src/core/types.ts'), 'utf8');
    const union = /export type InsightKind =([\s\S]*?);/.exec(src)![1]!;
    const kinds = [...union.matchAll(/'([a-z-]+)'/g)].map((m) => m[1]!);
    expect(kinds.length).toBeGreaterThanOrEqual(30);
    const covered = new Set(claims.claims.flatMap((c) => c.insightKinds ?? []));
    for (const k of kinds) expect(covered.has(k), `insight kind ${k}`).toBe(true);
    for (const k of covered) expect(kinds, `${k} is not an insight kind`).toContain(k);
  });

  it('the register says plainly what no check compares with a recorded fire', () => {
    const gaps = claims.claims.filter((c) => c.status === 'known gap' && /recorded fires/.test(c.cardLine ?? ''));
    expect(gaps.length).toBeGreaterThanOrEqual(1);
    expect(claims.claims.some((c) => /recorded fire/i.test(c.knownError))).toBe(true);
  });
});

describe('claims register: what is made from it is current', () => {
  it('docs/validity/claims.md is the page claims.json makes (node scripts/validity-card.mjs)', () => {
    expect(readFileSync(rel('docs/validity/claims.md'), 'utf8')).toBe(claimsMarkdown(claims, loadSources()));
  });

  it('card.json is the card the register and the measured results make (node scripts/validity-card.mjs)', () => {
    const src = loadSources();
    const ids = goldenFiles();
    const golden = ids.map((id) => JSON.parse(readFileSync(rel(`src/sim/validation/golden/${id}.json`), 'utf8')) as { tier: string });
    expect(JSON.parse(readFileSync(rel('src/sim/validation/card.json'), 'utf8'))).toEqual(JSON.parse(JSON.stringify(buildCard(claims, src, ids, golden))));
  });

  it('the run behind the figures names the tests the card counts, and every golden scenario', () => {
    const src = loadSources();
    const titles = src.run.tests.map((t) => t.title);
    for (const id of goldenFiles()) expect(src.run.tests.some((t) => t.fullName.includes('a run gives the stored summary and snapshot hash') && t.title.startsWith(`${id}:`)), `no golden test of ${id} in the run`).toBe(true);
      expect(src.run.tests.some((t) => t.fullName.includes('message loop') && t.title.startsWith(`${id}:`)), `no host-path control of ${id} in the run`).toBe(true);
    expect(src.run.tests.filter((t) => t.title.startsWith('P-')).length).toBeGreaterThanOrEqual(10);
    // The run is a full SLOW run: nothing the card counts was skipped.
    for (const t of src.run.tests.filter((x) => /golden\.test\.ts$|properties\.test\.ts$|convergence\.test\.ts$/.test(x.file) && x.title.startsWith('P-'))) expect(t.status, t.title).not.toBe('skipped');
  });
});
