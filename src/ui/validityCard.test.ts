/**
 * The per-release validation card in "How sure are we?" (0.10.0; src/ui/validityCard.ts, data in src/sim/validation/card.json): every figure on it is
 * a figure of the data, the words say what the checks compare with and never that the simulation is validated, plural and singular read right, a
 * known finding and a difference between engines are said, what is not recorded yet is said, and the card is part of the model card and of its "Copy as text".
 */
import { describe, expect, it } from 'vitest';
import type { CardData } from '../sim/validation/cardData';
import realCard from '../sim/validation/card.json';
import { pointIgnition, syntheticScenario } from '../sim/testing/scenarios';
import { cardToText, describeModel, type CardBlock } from './modelInfo';
import { DEFAULT_SETTINGS } from './settings';
import { validityBlocks } from './validityCard';

/** Made-up figures: none of them is a result. */
const base = {
  release: '0.10.0',
  run: { ranAt: '2026-11-08T09:30:00.000Z', node: 'v24.0.0', platform: 'linux x64' },
  claims: { total: 56, checked: 14, partly: 28, unchecked: 2, knownGap: 12 },
  properties: { total: 14, hold: 13, findings: 1 },
  goldens: { total: 6, hold: 6, tiers: ['fast', 'standard'] },
  fuzz: { cases: 44, findings: 3 },
  engines: { same: true, scenariosIdentical: 6, scenarios: 6, marks: 19, browser: 'Chromium 143.0', maxRelativePct: 0 },
  convergence: [
    { site: 'Katoomba', embers: true, cellsM: [30, 10], hours: 4, areaPct: 10, blocksPct: 82 },
    { site: 'Katoomba', embers: false, cellsM: [30, 10], hours: 4, areaPct: -52, blocksPct: 67 },
  ],
  tiers: { headline: 'A sentence about the tiers.' },
  fires: [] as string[],
  studies: [] as string[],
  knownGaps: ['Not validated against recorded fires.', 'Another gap.'],
} satisfies CardData;
const pending: CardData = { ...base, release: null, run: null, properties: null, goldens: null, fuzz: null, engines: null };

const strings = (v: unknown, out: string[] = []): string[] => {
  if (typeof v === 'string') out.push(v);
  else if (Array.isArray(v)) v.forEach((x) => strings(x, out));
  else if (v && typeof v === 'object') Object.values(v).forEach((x) => strings(x, out));
  return out;
};
const plain = (s: string): string => s.replace(/\u00a0/g, ' ');
const facts = (b: CardBlock[]): Record<string, { value: string; note: string }> =>
  Object.fromEntries(b.flatMap((x) => (x.type === 'facts' ? x.facts.map((f) => [f.id, { value: plain(f.value), note: plain(f.note ?? '') }]) : [])));
const bullets = (b: CardBlock[], title: string): string[] => b.flatMap((x) => (x.type === 'bullets' && x.title === title ? x.bullets.map((y) => plain(y.text)) : []));
const texts = (b: CardBlock[]): string[] => b.flatMap((x) => (x.type === 'text' ? [plain(x.text)] : []));
const last = (b: CardBlock[]): string => texts(b).at(-1)!;

describe('validityBlocks', () => {
  /**
   * What:  the value of each of the five facts against the data.
   * Why:   the card could show a figure that no run gave.
   * ELI18: The numbers on the card must be the numbers of the test.
   */
  it('validityBlocks shows the figures of the data when a run is recorded', () => {
    // Arrange
    const data = base;
    // Act
    const f = facts(validityBlocks(data));
    // Assert
    expect(Object.fromEntries(Object.entries(f).map(([k, v]) => [k, v.value]))).toEqual({
      'val-properties': '13 of 14 hold',
      'val-golden': '6 of 6 unchanged',
      'val-stress': '44 run',
      'val-engines': 'Identical',
      'val-claims': '56',
    });
  });

  /**
   * What:  the note under the claims says how many are checked, partly checked, not checked and known gaps.
   * Why:   the total alone would look like that many proofs.
   * ELI18: The card must say how many claims nobody tested.
   */
  it('validityBlocks says how many claims are not checked when it gives their number', () => {
    // Arrange
    const data = base;
    // Act
    const note = facts(validityBlocks(data))['val-claims']!.note;
    // Assert
    expect(note).toContain('14 checked, 28 partly, 2 not checked, 12 known gaps');
  });

  /**
   * What:  the title of the facts holds the date of the run.
   * Why:   a person could not tell an old run from a new one.
   * ELI18: The card must say when we made the test.
   */
  it('validityBlocks names the day of the run when a run is recorded', () => {
    // Arrange
    const data = base;
    // Act
    const block = validityBlocks(data).find((b) => b.type === 'facts')!;
    // Assert
    expect('title' in block && block.title).toBe('Checked for each release (the run of 2026-11-08)');
  });

  /**
   * What:  before the run of a release: one line names what is not recorded, and only the claims have a figure.
   * Why:   the card would show zeros, or the figures of another release, as results.
   * ELI18: We did not make the test yet. The card must say that, and give no number.
   */
  it('validityBlocks says what is not recorded yet when the release has no run', () => {
    // Arrange
    const data = pending;
    // Act
    const blocks = validityBlocks(data);
    // Assert
    expect(texts(blocks)[0]).toBe('Not recorded yet for this release: the properties that must hold, the fixed scenarios and the random stress cases; the same scenarios in a browser.');
    expect(Object.keys(facts(blocks))).toEqual(['val-claims']);
  });

  /**
   * What:  each line of the grid study: cells, more or less area, blocks burnt in both.
   * Why:   "52 % more" and "52 % less" differ by one sign, and nobody would see it.
   * ELI18: The card must say if smaller squares burn more or less.
   */
  it('validityBlocks says "more" or "less" area when finer cells change the burnt area', () => {
    // Arrange
    const data = base;
    // Act
    const grid = bullets(validityBlocks(data), 'How far a finer grid changes the answer');
    // Assert
    expect(grid.slice(0, 2)).toEqual([
      'Katoomba, 4 hours, with embers: 10 m cells burn 10 % more area than 30 m cells, and 82 % of the 60 m blocks that either run burnt are burnt in both.',
      'Katoomba, 4 hours, without embers: 10 m cells burn 52 % less area than 30 m cells, and 67 % of the 60 m blocks that either run burnt are burnt in both.',
    ]);
  });

  /**
   * What:  every known gap of the data is on the card.
   * Why:   the app would hide what it does not know.
   * ELI18: The card must say all that we do not know.
   */
  it('validityBlocks lists every known gap when the register has some', () => {
    // Arrange
    const data = base;
    // Act
    const gaps = bullets(validityBlocks(data), 'Not known, or known to be wrong');
    // Assert
    expect(gaps).toEqual(data.knownGaps);
  });

  /**
   * What:  the last line of the card when nothing was compared with a measured fire.
   * Why:   a list of passed checks would read as "validated".
   * ELI18: The card must say that we did not compare with a real fire.
   */
  it('validityBlocks ends with the warning that nothing was compared with a recorded fire when there is no such comparison', () => {
    // Arrange
    const data = base;
    // Act
    const end = last(validityBlocks(data));
    // Assert
    expect(end).toMatch(/None of it compares it with a recorded fire\.$/);
  });

  /**
   * What:  the result of a comparison with measured fires has its own block, and the last line changes with it.
   * Why:   the card would show a comparison and deny it four lines later.
   * ELI18: Now we compared some fires. The last line must agree with that.
   */
  it('validityBlocks names the comparison and keeps the limit when there is one with measured fires', () => {
    // Arrange
    const data = { ...base, fires: ['A result on grass fires.'] };
    // Act
    const blocks = validityBlocks(data);
    // Assert
    expect(bullets(blocks, 'Compared with measured fires')).toEqual(['A result on grass fires.']);
    expect(last(blocks)).toMatch(/^Apart from what is named.*No recorded bushfire has been compared\.$/);
  });

  /**
   * What:  the result of a measurement of the simulation itself has its own block.
   * Why:   the measurement of the cliffs would be made and never shown.
   * ELI18: We measured something. The card must say what we found.
   */
  it('validityBlocks shows what a measurement found when the register has one', () => {
    // Arrange
    const data = { ...base, studies: ['A result on cliffs.'] };
    // Act
    const said = bullets(validityBlocks(data), 'What other measurements found');
    // Assert
    expect(said).toEqual(['A result on cliffs.']);
  });

  /**
   * What:  the notes with a count of one.
   * Why:   "1 cases" looks careless on a card about care.
   * ELI18: One case, two cases. The words must be right.
   */
  it('validityBlocks uses the singular when a count is one', () => {
    // Arrange
    const data = { ...base, goldens: { total: 1, hold: 1, tiers: ['fast'] }, fuzz: { cases: 1, findings: 1 } };
    // Act
    const f = facts(validityBlocks(data));
    // Assert
    expect([f['val-properties']!.note, f['val-golden']!.note, f['val-stress']!.note].join(' | ')).toMatch(/; 1 case came out .* and is kept as a known finding.*\| 1 scenario \(flat.*in the Fast tier\).*\|.*in 1 case the Head fire speed stayed .* \(below\)/);
  });

  /**
   * What:  the fact on the browser when some scenarios differ.
   * Why:   a difference between two computers would be hidden behind the word "identical".
   * ELI18: If the browser gives another result, the card must say it.
   */
  it('validityBlocks says how many scenarios are identical and how far the others are when the engines differ', () => {
    // Arrange
    const data = { ...base, engines: { ...base.engines, same: false, scenariosIdentical: 4, maxRelativePct: 0.12 } };
    // Act
    const e = facts(validityBlocks(data))['val-engines']!;
    // Assert
    expect(`${e.value}. ${e.note}`).toMatch(/^4 of 6 identical\. .*4 gave the same result at every mark, the others are not identical \(.* agree within 0\.12 %\)/);
  });

  /**
   * What:  the fact on the browser when the scenarios differ too little to show in the summary numbers.
   * Why:   "agree within 0 %" would say that they are equal, and they are not.
   * ELI18: The two results are almost equal. The card must not say that they are equal.
   */
  it('validityBlocks names the smallest difference it can show when the engines differ by less than that', () => {
    // Arrange
    const data = { ...base, engines: { ...base.engines, same: false, scenariosIdentical: 5, maxRelativePct: 0 } };
    // Act
    const e = facts(validityBlocks(data))['val-engines']!;
    // Assert
    expect(e.note).toMatch(/the others are not identical \(.* show no difference above 0\.01 %\)/);
  });

  /**
   * What:  a run without any finding does not speak of one.
   * Why:   the card would admit a problem that is solved.
   * ELI18: No problem was found. The card must not speak of a problem.
   */
  it('validityBlocks speaks of no finding when the run has none', () => {
    // Arrange
    const data = { ...base, properties: { total: 14, hold: 14, findings: 0 }, fuzz: { cases: 44, findings: 0 } };
    // Act
    const f = facts(validityBlocks(data));
    // Assert
    expect(f['val-properties']!.note + f['val-stress']!.note).not.toMatch(/finding|below/);
  });

  for (const [name, data] of [['a run is recorded', base], ['the release has no run', pending], ['the data are those of this tree', realCard as unknown as CardData]] as const) {
    /**
     * What:  every string of the card: not empty, no "undefined" or NaN, no em dash, and "validated" only after "not".
     * Why:   the card could claim that the simulation is validated, or show a broken figure.
     * ELI18: The card must never say that the program is proven right.
     */
    it(`validityBlocks never calls the simulation validated and prints nothing broken when ${name}`, () => {
      // Arrange
      const all = strings(validityBlocks(data));
      // Act
      const broken = all.filter((s) => !s.trim() || /undefined|NaN|\bnull\b|\[object|—|(?<!not )\bvalidated\b/i.test(s));
      // Assert
      expect(broken).toEqual([]);
    });
  }
});

describe('describeModel: the validation card in "How sure are we?"', () => {
  const sc = syntheticScenario({ ignitions: [pointIgnition('a', -300, 0, 0, 60)] });

  /**
   * What:  the blocks of card.json stand right after the validation summary in the section.
   * Why:   the card could be made and never shown, or be shown with other data.
   * ELI18: The card must be on the page, in its place.
   */
  it('describeModel puts the blocks of card.json after the validation summary when it builds the section', () => {
    // Arrange
    const expected = validityBlocks(realCard as unknown as CardData);
    // Act
    const sure = describeModel({ scenario: sc, settings: DEFAULT_SETTINGS }).sections.find((s) => s.id === 'sure')!;
    const summary = sure.blocks.findIndex((b) => b.type === 'text' && b.text.startsWith('The validation scenarios of the specification'));
    // Assert
    expect(summary).toBeGreaterThan(0);
    expect(sure.blocks.slice(summary + 1, summary + 1 + expected.length)).toEqual(expected);
  });

  /**
   * What:  the text export of the model card holds the titles and the closing warning of the validation card.
   * Why:   a copied text would leave out what is not known.
   * ELI18: When we copy the page, the card must be in the copy.
   */
  it('cardToText holds the validation card when the model card is copied', () => {
    // Arrange
    const card = describeModel({ scenario: sc, settings: DEFAULT_SETTINGS });
    // Act
    const text = cardToText(card);
    // Assert
    for (const s of ['Claims in the register:', 'How far a finer grid changes the answer', 'Not known, or known to be wrong', 'with itself turned or changed.']) expect(text).toContain(s);
  });
});

describe('card.json', () => {
  /**
   * What:  the parts of the count of claims add up to the total.
   * Why:   a status could be left out of the card without a trace.
   * ELI18: The parts together must make the whole.
   */
  it('card.json counts every claim once when the statuses are added', () => {
    // Arrange
    const c = realCard.claims;
    // Act
    const sum = c.checked + c.partly + c.unchecked + c.knownGap;
    // Assert
    expect(sum).toBe(c.total);
  });
});
