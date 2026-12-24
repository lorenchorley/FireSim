/**
 * The claims register (claims.json; plan 15d idea 2): a claim may only say what its checks allow. Every check it names is a real test
 * (a file that exists with a describe, it or test of that title), its status does not claim more than its checks allow, the register
 * covers every row of the model card, every open issue of the specification that the card quotes and every kind of insight card, every
 * pass mark of passMarks.json is used, and the two things made from it (docs/validity/claims.md and the card's data, card.json) are what
 * the register and the measured results produce today. Regenerate them with `node scripts/validity-card.mjs`.
 */
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { version } from '../../../package.json';
import { describeModel, SPEC_OPEN_ISSUES } from '../../ui/modelInfo';
import { DEFAULT_SETTINGS } from '../../ui/settings';
import { pointIgnition, syntheticScenario } from '../testing/scenarios';
import { buildCard, checkProblem, claimProblems, claimsMarkdown, fill, goldenFiles, loadClaims, cliffMeasures, grassMeasures, loadSources, PENDING_SENTENCE, rel, STATUSES, type Claim, type Sources, tierSpan } from './claimsKit';
import { GOLDEN_SPECS } from './golden/specs';
import marksFile from './passMarks.json';

const claims = loadClaims();
const markIds = Object.keys(marksFile.marks);
const sources = loadSources();
/** Whether the package is still before the release that needs the recorded run. */
const BEFORE_0_10 = /^0\.[0-9]\./.test(version);

describe('claims register: the entries are sound', () => {
  /**
   * What:  every entry of claims.json against the rules of claimProblems (fields, status, checks that exist).
   * Why:   the register could name a check nobody wrote, or say "checked" with nothing behind it.
   * ELI18: Each line of the list must be complete and true.
   */
  it('claimProblems finds nothing when it reads the register', () => {
    // Arrange
    const file = claims;
    // Act
    const problems = claimProblems(file, markIds);
    // Assert
    expect(problems).toEqual([]);
  });

  const lookups: { name: string; file: string; title: string; says: RegExp | null }[] = [
    { name: 'the test exists', file: 'src/sim/validation/properties.test.ts', title: 'P-rotation', says: null },
    { name: 'no test has the title', file: 'src/sim/validation/properties.test.ts', title: 'a test nobody wrote', says: /no describe, it or test/ },
    { name: 'only a comment has the words', file: 'src/sim/validation/golden/engines.test.ts', title: 'the page\'s fingerprint code, which is source text', says: /no describe, it or test/ },
    { name: 'the file does not exist', file: 'src/sim/validation/nothing.test.ts', title: 'x', says: /does not exist/ },
  ];
  for (const l of lookups) {
    /**
     * What:  the search for a named check in its file.
     * Why:   a search that always says yes would let any claim name any check.
     * ELI18: We ask for a test by its name. The answer must be right.
     */
    it(`checkProblem ${l.says ? 'reports it' : 'is quiet'} when ${l.name}`, () => {
      // Arrange
      const check = { file: l.file, title: l.title };
      // Act
      const problem = checkProblem(check);
      // Assert
      if (l.says) expect(problem).toMatch(l.says);
      else expect(problem).toBeNull();
    });
  }

  const bad: { name: string; change: Partial<Claim>; says: RegExp }[] = [
    { name: 'a check does not exist', change: { checks: [{ file: 'src/sim/validation/slope.test.ts', title: 'no such title' }] }, says: /no describe, it or test/ },
    { name: 'a claim is checked without a test', change: { status: 'checked', checks: [], measurements: [] }, says: /needs at least one test/ },
    { name: 'a claim has no known error', change: { knownError: ' ' }, says: /empty knownError/ },
    { name: 'a pass mark is not in passMarks.json', change: { passMarkId: 'nothing' }, says: /pass mark nothing is not in passMarks.json/ },
    { name: 'a claim that is no known gap has a gap line for the card', change: { status: 'checked', cardLine: 'x' }, says: /cardLine is for a known gap/ },
    { name: 'a known gap has a result for the card', change: { status: 'known gap', cardFires: 'x' }, says: /a known gap has no result/ },
  ];
  for (const b of bad) {
    /**
     * What:  one entry damaged on purpose is reported.
     * Why:   the rule could be written and never applied.
     * ELI18: We break one line of the list. The check must see it.
     */
    it(`claimProblems reports it when ${b.name}`, () => {
      // Arrange
      const file = { ...claims, claims: [{ ...claims.claims[0]!, ...b.change }] };
      // Act
      const problems = claimProblems(file, markIds);
      // Assert
      expect(problems.join(' ')).toMatch(b.says);
    });
  }

  /**
   * What:  the statuses described in the register are the four the code knows.
   * Why:   a reader would meet a status that nothing explains.
   * ELI18: Each label must have its meaning on the page.
   */
  it('the register describes each status when it is read', () => {
    // Arrange
    const known = [...STATUSES].sort();
    // Act
    const described = Object.keys(claims.statuses).sort();
    // Assert
    expect(described).toEqual(known);
  });

  /**
   * What:  the lines written for the card hold no placeholder and no em dash.
   * Why:   a person would read "{{run:…}}" on the screen.
   * ELI18: The lines for the screen must be normal sentences.
   */
  it('the lines for the card are plain sentences when a claim has one', () => {
    // Arrange
    const lines = claims.claims.flatMap((c) => [c.cardLine, c.cardFires, c.cardStudy].filter((l): l is string => !!l).map((l) => fill(l, sources)));
    // Act
    const broken = lines.filter((l) => /—|\{\{/.test(l));
    // Assert
    expect(broken).toEqual([]);
  });

  /**
   * What:  each pass mark of passMarks.json is used by a claim.
   * Why:   a mark could be written first, missed, and then forgotten.
   * ELI18: We wrote the limits before the tests. Each limit must be used.
   */
  it('the register uses every pass mark when passMarks.json has one', () => {
    // Arrange
    const used = new Set(claims.claims.flatMap((c) => c.passMarkId?.split('+') ?? []));
    // Act
    const forgotten = markIds.filter((id) => !used.has(id));
    // Assert
    expect(forgotten).toEqual([]);
  });
});

describe('claims register: it covers what the app shows', () => {
  /**
   * What:  each row of the model card ("At a glance") has a claim.
   * Why:   the card could gain a statement with no source and no check.
   * ELI18: Each line on the screen must be in the list.
   */
  it('the register has a claim for every row when the model card is built', () => {
    // Arrange
    const sc = syntheticScenario({ ignitions: [pointIgnition('a', -300, 0, 0, 60)] });
    const card = describeModel({ scenario: sc, settings: DEFAULT_SETTINGS });
    // Act
    const rows = card.sections.find((s) => s.id === 'glance')!.blocks.flatMap((b) => (b.type === 'rows' ? b.rows.map((r) => r.id) : []));
    const missing = rows.filter((id) => !claims.claims.some((c) => new RegExp(`row ${id}\\b`).test(c.shownIn)));
    // Assert
    expect(rows.length).toBeGreaterThanOrEqual(12);
    expect(missing).toEqual([]);
  });

  /**
   * What:  each open issue of the specification that the card quotes is in a claim.
   * Why:   an issue the app admits could be missing from the list of what is not sure.
   * ELI18: The app says what is not sure. The list must say it too.
   */
  it('the register names every open issue when the card quotes it (spec section 16)', () => {
    // Arrange
    const items = new Set(claims.claims.flatMap((c) => c.specItems ?? []));
    // Act
    const missing = SPEC_OPEN_ISSUES.filter((i) => !items.has(i.item)).map((i) => i.item);
    // Assert
    expect(missing).toEqual([]);
  });

  /**
   * What:  the kinds of insight card in the register are those of the type InsightKind.
   * Why:   a new kind of card could appear with no claim, or the register name one that is gone.
   * ELI18: Each type of card must be in the list, and no other.
   */
  it('the register names the same kinds of insight card when compared with InsightKind', () => {
    // Arrange
    const src = readFileSync(rel('src/core/types.ts'), 'utf8');
    const union = /export type InsightKind =([\s\S]*?);/.exec(src)![1]!;
    // Act
    const kinds = [...union.matchAll(/'([a-z-]+)'/g)].map((m) => m[1]!).sort();
    const covered = [...new Set(claims.claims.flatMap((c) => c.insightKinds ?? []))].sort();
    // Assert
    expect(kinds.length).toBeGreaterThanOrEqual(30);
    expect(covered).toEqual(kinds);
  });

  /**
   * What:  the known gap "not validated against recorded bushfires" has its line for the card.
   * Why:   the most important limit of the app could go from the screen without a decision.
   * ELI18: The app must say that nobody compared it with a real bushfire.
   */
  it('the register keeps the line on recorded bushfires when it lists the known gaps', () => {
    // Arrange
    const gaps = claims.claims.filter((c) => c.status === 'known gap');
    // Act
    const said = gaps.filter((c) => /recorded bushfires/.test(c.cardLine ?? ''));
    // Assert
    expect(said.map((c) => c.id)).toContain('C-NOT-VALIDATED');
  });

  /**
   * What:  the safety wording is a known gap that says no instructor has reviewed it.
   * Why:   the review sheet alone could be taken for the review.
   * ELI18: No instructor has read the safety lines. The app must say so.
   */
  it('C-CARDS-SAFETY says "not reviewed" when no instructor has answered (contract 0.10.0, 4.6 c)', () => {
    // Arrange
    const c = claims.claims.find((x) => x.id === 'C-CARDS-SAFETY')!;
    // Act
    const said = `${c.status}: ${c.cardLine}`;
    // Assert
    expect(said).toMatch(/^known gap: .*not been reviewed by instructors/);
  });
});

describe('the comparison with measured grass fires (contract 0.10.0, 4.6 a)', () => {
  /**
   * What:  the slow start of a new fire is the first known gap on the card, and it says not to judge the time by it.
   * Why:   the error is on the unsafe side; lower in a list of ten, nobody would read it.
   * ELI18: New fires here are too slow. This is dangerous to believe. The card must say it first.
   */
  it('buildCard puts the slow start first when it lists the known gaps', () => {
    // Arrange
    const src = sources;
    // Act
    const first = buildCard(claims, { ...src, run: null, engines: null }, [], []).knownGaps[0];
    // Assert
    expect(first).toMatch(/^The first minutes of a fire are too slow\..*Do not use this app to judge how much time you have\.$/);
  });

  const rows = [
    ['**Formula, observed speed', sources.grass.formula],
    ["Formula, authors' steady speed |", sources.grass.formulaSteady],
    ['**Grass state chosen by FireSim from the load**, observed speed', sources.grass.formulaOwnState],
    ['**10 m cells', sources.grass.run],
    ['30 m cells', sources.grass.run30],
    ['*Diagnosis:* 10 m cells, slow start taken out | 120 | 34', sources.grass.runNoSlowStart],
  ] as const;
  for (const [row, m] of rows) {
    /**
     * What:  the measures computed from the tables of the study against the row of its result page.
     * Why:   the card could say another figure than the study it names.
     * ELI18: Two pages give the same number. The two numbers must agree.
     */
    it(`grassMeasures gives the figures of RESULTS.md when it reads the row "${row.replace(/\*/g, '')}"`, () => {
      // Arrange
      const page = readFileSync(rel('studies/simulation-validity/annaburroo/RESULTS.md'), 'utf8').split('\n');
      const line = page.find((l) => l.startsWith(`| ${row}`))!;
      // Act
      const written = line.split('|').slice(2, 6).map((x) => Number(x.replace(/[*+ ]/g, '').replace('−', '-')));
      // Assert
      expect([m.fires, m.mape, m.bias, m.within35].map((x) => Math.round(x * 10) / 10)).toEqual(written);
    });
  }

  /**
   * What:  a table without the asked column is an error.
   * Why:   the figure would become NaN on the card.
   * ELI18: If the column is not there, the program must stop.
   */
  it('grassMeasures throws when a column is missing', () => {
    // Arrange
    const csv = 'fire,a\nA,1';
    // Act
    const act = (): unknown => grassMeasures(csv, 'a', 'b');
    // Assert
    expect(act).toThrow(/a or b is missing/);
  });
});

describe('the comparison of the rules for cliffs (contract 0.10.0, 4.6 b)', () => {
  /**
   * What:  the line on cliffs is the second known gap on the card, after the slow start, and it warns about the plateau.
   * Why:   a learner could take an unburnt plateau for a safe place; low in the list nobody would read the warning.
   * ELI18: In the app, fire does not climb cliffs. Real fire can do it. The card must say it near the top.
   */
  it('buildCard puts the cliffs second when it lists the known gaps', () => {
    // Arrange
    const src = { ...sources, run: null, engines: null };
    // Act
    const second = buildCard(claims, src, [], []).knownGaps[1];
    // Assert
    expect(second).toMatch(/^In this app a cliff is a wall.*our assumption.*is not a sign of safety\.$/);
  });

  /**
   * What:  the measures computed from the tables of the study against the sentences of its result page.
   * Why:   the card could say another figure than the study it names.
   * ELI18: Two pages give the same numbers. The numbers must agree.
   */
  it('cliffMeasures gives the figures of RESULTS.md when it reads the groups of the study', () => {
    // Arrange
    const page = readFileSync(rel('studies/cliff-effect/RESULTS.md'), 'utf8');
    // Act
    const m = sources.cliffs;
    const said = [`${m.runs} runs, 2026`, `matters in **${m.groupsThatMatter} of ${m.groups}** groups`, `After ${m.hours} hours the fire in C is **${m.areaRatioMin.toFixed(1)} to ${m.areaRatioMax.toFixed(0)} times** as large`];
    // Assert
    expect(said.filter((s) => !page.includes(s))).toEqual([]);
  });

  /**
   * What:  a study without any group with embers on is an error.
   * Why:   the card would show "Infinity times".
   * ELI18: If there is no data, the program must stop.
   */
  it('cliffMeasures throws when no group has embers on', () => {
    // Arrange
    const study = { runs: 1, hours: 2, rows: [{ embers: false, A: { areaHa: 1 }, C: { areaHa: 2 }, AC: { any: true } }] };
    // Act
    const act = (): unknown => cliffMeasures(study);
    // Assert
    expect(act).toThrow(/no group with embers on/);
  });
});

describe('tierSpan: how far the settings differ', () => {
  const pairs = (b2: number): { a: string; areaRatioBoverA: Record<string, number>; meetsMark?: unknown }[] => [
    { a: 'F30', areaRatioBoverA: { '1': 3, '2': b2 }, meetsMark: {} },
    { a: 'F20', areaRatioBoverA: { '1': 9, '2': 9 }, meetsMark: {} },
    { a: 'F30', areaRatioBoverA: { '1': 9, '2': 9 } },
  ];

  /**
   * What:  the count and the range use the end of the run, and only the comparisons with Fast that have a pass mark.
   * Why:   another hour or another pair would give a wrong range on the card.
   * ELI18: The program must take the last hour and the right pairs.
   */
  it('tierSpan gives the range at the end of the run when a site has several hours and pairs', () => {
    // Arrange
    const file = { sites: { x: { noembers: { pairs: pairs(0.9) }, embers: { pairs: pairs(1.5) } } } };
    // Act
    const span = tierSpan(file);
    // Assert
    expect(span).toEqual({ compared: 2, leastPct: 10, mostPct: 50 });
  });
});

describe('fill: the figures in a known error', () => {
  const none: Sources = { ...sources, run: null, engines: null };
  const pairs = sources.conv['kat6']!.pairs[0]!;

  /**
   * What:  a figure whose file exists is written in the sentence.
   * Why:   the page could show the name of a figure in place of the figure.
   * ELI18: The number must be in the sentence.
   */
  it('fill writes the figure when its file is recorded', () => {
    // Arrange
    const text = `Blocks: {{conv:kat6.${pairs.a}-${pairs.b}.jaccardPct}}.`;
    // Act
    const said = fill(text, none);
    // Assert
    expect(said).toBe(`Blocks: ${Math.round(pairs.jaccard * 100)}.`);
  });

  /**
   * What:  a sentence whose figure is not recorded yet is replaced as a whole, once, and the others stay.
   * Why:   half a sentence without its figure would read as a result.
   * ELI18: We do not have the number yet. The page must say that.
   */
  it('fill says that the figures are not recorded when the run of the release is missing', () => {
    // Arrange
    const text = 'No violation in {{run:P-x.cases}} cases. Nor in {{run:P-y.cases}}. Not compared with fires.';
    // Act
    const said = fill(text, none);
    // Assert
    expect(said).toBe(`${PENDING_SENTENCE} Not compared with fires.`);
  });

  /**
   * What:  a figure that does not exist in a recorded file is an error.
   * Why:   the page would say "undefined" in the middle of a known error.
   * ELI18: If the number does not exist, the program must stop.
   */
  it('fill throws when the file is there and the figure is not', () => {
    // Arrange
    const text = '{{tiers:nothing}}';
    // Act
    const act = (): string => fill(text, none);
    // Assert
    expect(act).toThrow(/no figure for/);
  });
});

describe('buildCard: the figures of the card', () => {
  const properties = 'src/sim/validation/properties.test.ts';
  const stored = 'golden scenarios: a run gives the stored summary and snapshot hash';
  /** A made-up run: two properties hold, one fails, one is a known finding, one was skipped; one fixed scenario of two is unchanged. */
  const madeUp = (failingSeeds: number[]): Sources => ({
    ...sources,
    engines: null,
    run: {
      release: '0.10.0',
      ranAt: '2026-01-02T00:00:00.000Z',
      node: 'v24.0.0',
      platform: 'linux x64',
      command: '',
      tests: [
        { file: properties, title: 'P-a: x', fullName: 'P-a: x', status: 'passed' },
        { file: properties, title: 'P-b: x', fullName: 'P-b: x', status: 'passed' },
        { file: properties, title: 'P-c: x', fullName: 'P-c: x', status: 'failed' },
        { file: properties, title: 'P-d: x [known finding F9]', fullName: 'P-d', status: 'passed' },
        { file: properties, title: 'P-e: x', fullName: 'P-e: x', status: 'skipped' },
        { file: 'src/sim/validation/golden/golden.test.ts', title: 'one: x', fullName: `${stored} one: x`, status: 'passed' },
        { file: 'src/sim/validation/golden/golden.test.ts', title: 'two: x', fullName: `${stored} two: x`, status: 'failed' },
      ],
      measures: { 'F-fuzz-fast': { from: 1001, cases: 40, failingSeeds, knownFindingF3Seeds: [1027] } },
    },
  });

  /**
   * What:  the properties and fixed scenarios of a made-up run, counted: held, failed, known finding, skipped.
   * Why:   the card could count a failed or a skipped check as one that holds.
   * ELI18: We know the right count. The card must give the same count.
   */
  it('buildCard counts only what passed as holding when a run has failures, findings and skipped tests', () => {
    // Arrange
    const src = madeUp([]);
    // Act
    const card = buildCard(claims, src, ['one', 'two'], [{ tier: 'fast' }, { tier: 'fast' }]);
    // Assert
    expect({ properties: card.properties, goldens: card.goldens }).toEqual({ properties: { total: 4, hold: 2, findings: 1 }, goldens: { total: 2, hold: 1, tiers: ['fast'] } });
  });

  /**
   * What:  a run in which a stress case broke an invariant makes no card.
   * Why:   the words of the card say that no number went wrong; they would be false.
   * ELI18: If a test fire gives an impossible number, we must not write "all is well".
   */
  it('buildCard throws when a stress case of the run broke an invariant', () => {
    // Arrange
    const src = madeUp([1003]);
    // Act
    const act = (): unknown => buildCard(claims, src, [], []);
    // Assert
    expect(act).toThrow(/seeds 1003/);
  });
});

describe('claims register: what is made from it is current', () => {
  /**
   * What:  docs/validity/claims.md is the page that claims.json makes now.
   * Why:   the page people read would differ from the register the tests hold.
   * ELI18: We changed the list. The page must be made again.
   */
  it('docs/validity/claims.md is current when the register is read (node scripts/validity-card.mjs)', () => {
    // Arrange
    const page = readFileSync(rel('docs/validity/claims.md'), 'utf8').replace(/\r\n/g, '\n');
    // Act
    const made = claimsMarkdown(claims, sources);
    // Assert
    expect(page).toBe(made);
  });

  /**
   * What:  card.json is the card that the register and the recorded results make now.
   * Why:   the app would show old figures.
   * ELI18: The card on the screen must have the last results.
   */
  it('card.json is current when the register and the results are read (node scripts/validity-card.mjs)', () => {
    // Arrange
    const ids = goldenFiles();
    const golden = ids.map((id) => JSON.parse(readFileSync(rel(`src/sim/validation/golden/${id}.json`), 'utf8')) as { tier: string });
    // Act
    const made = JSON.parse(JSON.stringify(buildCard(claims, sources, ids, golden))) as unknown;
    // Assert
    expect(JSON.parse(readFileSync(rel('src/sim/validation/card.json'), 'utf8'))).toEqual(made);
  });

  /**
   * What:  the recorded run, the cross-engine result and the long sweep exist, and the run is that of the minor release in package.json.
   * Why:   a release could go out with a card that says "not recorded yet", or with the results of the release before.
   * ELI18: Each release must have its own results.
   */
  it.skipIf(BEFORE_0_10)('the run on the card is that of this release when the version is 0.10.0 or later', () => {
    // Arrange
    const minor = version.split('.').slice(0, 2).join('.');
    // Act
    const of = sources.run?.release.split('.').slice(0, 2).join('.');
    // Assert
    expect({ run: of, engines: sources.engines !== null, sweep: sources.sweep !== null }).toEqual({ run: minor, engines: true, sweep: true });
  });

  /**
   * What:  the recorded run holds a passed result, never a skipped one, for each property and each fixed scenario.
   * Why:   a quick run could be recorded, and the card would count fewer checks without saying it.
   * ELI18: The results must come from the full test, not from the short one.
   */
  it.skipIf(sources.run === null)('the recorded run is a full one when the card counts its tests', () => {
    // Arrange
    const tests = sources.run!.tests;
    // Act
    const properties = tests.filter((t) => t.title.startsWith('P-'));
    const missing = GOLDEN_SPECS.flatMap((s) =>
      ['a run gives the stored summary and snapshot hash', 'message loop'].filter((group) => !tests.some((t) => t.fullName.includes(group) && t.title.startsWith(`${s.id}:`) && t.status !== 'skipped')).map((group) => `${s.id}: ${group}`),
    );
    // Assert
    expect(missing).toEqual([]);
    expect(properties.length).toBeGreaterThanOrEqual(10);
    expect(properties.filter((t) => t.status === 'skipped').map((t) => t.title)).toEqual([]);
  });
});
