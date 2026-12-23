/**
 * The sheet on which an NSW RFS instructor marks the app's safety sentences (docs/validity/safety-wording-review.md) is made by
 * scripts/safety-wording-sheet.mjs from the texts of the app (docs/plans/0.10.0/CONTRACT-0.10.0.md section 4.6 c). A failure
 * here means: run `npm run safety:sheet` and commit the sheet with the change of the text.
 */
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeAll, describe, expect, it } from 'vitest';
import { INSIGHT_KINDS } from '../../src/explain/registry';
import { CARD_TEXT, DOCTRINE, GENERAL_SUBS } from '../../src/explain/text';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));

interface Report {
  items: { n: number; texts: string[]; src: string; when: string }[];
  sheet: string;
  upToDate: boolean;
}

describe('safety-wording-sheet', () => {
  let report: Report;
  beforeAll(() => {
    // The script loads the app's TypeScript with Vite, so it runs in a process of its own.
    report = JSON.parse(execFileSync(process.execPath, [join(ROOT, 'scripts', 'safety-wording-sheet.mjs'), '--json'], { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 24 })) as Report;
  }, 120_000);

  /**
   * What:  the sheet in the repository against the sheet that the script makes now.
   * Why:   without it a sentence of the app can change after the sheet was made, and an instructor approves words that nobody sees.
   * ELI18: A script makes the sheet from the app. This test makes the sheet again. The two sheets must be the same.
   */
  it('safety-wording-sheet matches the sheet in the repository when the app texts have not changed since it was made (0.10.0 section 4.6 c)', () => {
    // Arrange
    const hint = 'docs/validity/safety-wording-review.md is out of date: run "npm run safety:sheet" and commit it';

    // Act
    const { upToDate } = report;

    // Assert
    expect(upToDate, hint).toBe(true);
  });

  /**
   * What:  the safety line of each card kind and each general note, read here from the app, against the lines quoted on the sheet.
   * Why:   without it a mistake in the script can drop the advice of a card, and that advice is never reviewed.
   * ELI18: Each card in the app gives advice. This test reads each card. The sheet must show the advice of each card.
   */
  it('safety-wording-sheet quotes the safety line of every card when the app has that kind of card (0.10.0 section 4.6 c)', () => {
    // Arrange: the app fills in some numbers ("?" when it has none), so they are compared as "#".
    const plain = (s: string) => s.replace(/\d+|\?(?= m)/g, '#');
    const quoted = new Set(report.items.flatMap((i) => i.texts.map(plain)));
    const cases = INSIGHT_KINDS.flatMap((kind) => (kind === 'general' ? GENERAL_SUBS : ['']).map((sub) => ({ kind, sub })));

    // Act
    const missing = cases
      .map(({ kind, sub }) => (CARD_TEXT[kind]({ key: 'k', x: 0, y: 0, score: 1, severity: 'info', values: sub ? { sub } : {} }).safety ?? `${kind} has no safety line`).replace(DOCTRINE, '').trim())
      .filter((line) => !quoted.has(plain(line)));

    // Assert
    expect(missing).toEqual([]);
  });

  /**
   * What:  the numbers of the sentences: 1, 2, 3 and so on down the sheet's list, each once.
   * Why:   without it two sentences can share a number, and an answer on paper goes to the wrong sentence.
   * ELI18: Each sentence has a number. A person writes the answer next to the number. Two sentences must not have the same number.
   */
  it('safety-wording-sheet gives each sentence its own number when it makes the sheet (0.10.0 section 4.6 c)', () => {
    // Arrange
    const headings = [...report.sheet.matchAll(/^#### (\d+)$/gm)].map((m) => Number(m[1]));

    // Act
    const distinct = new Set(headings);

    // Assert
    expect(distinct.size).toBe(headings.length);
  });

  /**
   * What:  the sheet's text, searched for values that the app fills in and that the script failed to fill.
   * Why:   without it the instructor can get a sentence with "NaN" or "undefined" where the app shows a number.
   * ELI18: Some sentences have a number that the app adds. The sheet shows an example number. This test finds a sentence with no number.
   */
  it('safety-wording-sheet shows a real example when the app fills in a value (0.10.0 section 4.6 c)', () => {
    // Arrange
    const unfilled = /\b(NaN|undefined|null)\b|\[object |\$\{/;

    // Act
    const lines = report.sheet.split('\n').filter((l) => unfilled.test(l));

    // Assert
    expect(lines).toEqual([]);
  });
});
