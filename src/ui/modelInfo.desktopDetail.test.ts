/**
 * "How sure are we?" for a run made with a finer Desktop detail (0.9.0, D35): the owner's words come first in that section, in the warning
 * style, with what the run used and the one scenario that shows the grids disagree; the text export carries them; the planned fire cell is the
 * level's; and a card for the standard detail has none of it (it is the card 0.8.0 made).
 */
import { describe, expect, it } from 'vitest';
import { syntheticScenario } from '../sim/testing/scenarios';
import { applyDetail } from './desktopDetailChoice';
import { DETAIL_LABEL } from './desktopDetail';
import { cardToText, describeModel, VALIDATION_SUMMARY, type ModelCard } from './modelInfo';
import { DEFAULT_SETTINGS } from './settings';
import { buildRequest, defaultSetup } from './setupModel';

const settings = { ...DEFAULT_SETTINGS };
const sure = (c: ModelCard) => c.sections.find((s) => s.id === 'sure')!;
/** The warnings of the section that stand above the validation card (src/ui/validityCard.ts, which has its own and its own test). */
const warns = (c: ModelCard): string[] => sure(c).blocks.slice(0, sure(c).blocks.findIndex((b) => b.type === 'text' && b.text === VALIDATION_SUMMARY)).flatMap((b) => (b.type === 'text' && b.tone === 'warn' ? [b.text] : []));
const row = (c: ModelCard, id: string) => c.sections.find((s) => s.id === 'glance')!.blocks.flatMap((b) => (b.type === 'rows' ? b.rows : [])).find((r) => r.id === id)!;

describe('the model card of a run with a finer level', () => {
  /**
   * What:  the two warnings at the top of the section for a planned run at Finest: the label with what the run uses, then the slopes.
   * Why:   a person could plan a run on the finest grid and read that it is more accurate.
   * ELI18: A finer grid gives another result. The page must say so first.
   */
  it('describeModel puts the label and what the run uses before the slope warning when Setup has a finer level', () => {
    // Arrange
    const req = applyDetail(buildRequest({ ...defaultSetup(), where: 'demo', demoSiteId: 'katoomba' }, settings), 'finest');
    // Act
    const card = describeModel({ scenario: null, request: req, settings });
    const w = warns(card);
    // Assert
    expect(w).toHaveLength(2);
    expect(w[0]!.startsWith(DETAIL_LABEL)).toBe(true);
    expect(w[0]).toMatch(/finest detail: fire cells of 10.m instead of 30.m and up to 8,000 embers/);
    expect(w[0]).toMatch(/2,483 ha at 30.m and 2,738 ha at 10.m.*1,002 and 1,520 ha with embers off/);
    expect(w[0]).toMatch(/Compare runs made with the same detail\.$/);
    expect(w[1]).toMatch(/On slopes steeper than about/);
    // The planned grid is the level's, not 30 m.
    expect(row(card, 'fire').resolution).toMatch(/10.m/);
  });

  /**
   * What:  the warning of a finished run, on the page and in the copied text, names the cell of its own scenario.
   * Why:   a copied result would lose the words that say it is a different setting.
   * ELI18: When we copy the result, the warning must be in the copy.
   */
  it('describeModel gives the label with the cell of the run, also in the text export, when the scenario has a finer level', () => {
    // Arrange
    const sc = syntheticScenario({ extent: 3000, options: { desktopDetail: 'finer', maxEmbers: 8000, fireCellSize: 20 } });
    // Act
    const card = describeModel({ scenario: sc, settings });
    // Assert
    expect(warns(card)[0]).toMatch(new RegExp(`^${DETAIL_LABEL}\\. This run uses the desktop's finer detail: fire cells of ${sc.terrain.grid.cellSize}.m`));
    expect(cardToText(card)).toContain(DETAIL_LABEL);
  });

  /**
   * What:  the card of a planned run and of a finished run at the standard detail: only the slope warning, and the label nowhere.
   * Why:   every run would carry the warning, and people would stop reading it.
   * ELI18: A normal run must not have the warning for finer grids.
   */
  it('describeModel says nothing of a finer grid when the detail is the standard one', () => {
    // Arrange
    const req = buildRequest({ ...defaultSetup(), where: 'demo', demoSiteId: 'katoomba' }, settings);
    // Act
    const planned = describeModel({ scenario: null, request: req, settings });
    const run = describeModel({ scenario: syntheticScenario({ extent: 3000 }), settings });
    // Assert
    expect(warns(planned)).toHaveLength(1);
    expect(JSON.stringify([planned, run])).not.toMatch(/Finer grid/);
  });
});
