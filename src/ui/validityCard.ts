/**
 * The per-release validation card in "How sure are we?" (0.10.0; plan 15d idea 23), pure (no DOM). The words are here; every figure comes
 * from card.json (src/sim/validation/card.json), which scripts/validity-card.mjs makes from the claims register, the golden files and the
 * measured run, so nothing on the card is typed by hand. It says what was checked, what the checks compare with, how far finer cells
 * change the answer, and what is not known or wrong, in the words of the register (that block stands at the top of the section). It never says the simulation is validated. What this release
 * has not recorded yet is said in one line, never shown as a zero or an old figure.
 */
import type { CardData } from '../sim/validation/cardData';
import type { CardBlock, CardBullet, CardFact } from './modelInfo';

const NB = ' ';
const day = (iso: string): string => iso.slice(0, 10);
const n = (v: number, one: string, many: string): string => `${v} ${v === 1 ? one : many}`;

/** "10 % more" or "52 % less": how much more area the finer cells burn. */
function moreOrLess(pct: number): string {
  return pct === 0 ? 'the same area' : `${Math.abs(pct)}${NB}% ${pct > 0 ? 'more' : 'less'} area`;
}

/** What is not known or known to be wrong: it stands at the top of "How sure are we?", right after the slope warning, before anything that reassures. */
export function knownFaults(c: CardData): CardBlock {
  return { type: 'bullets', title: 'Not known, or known to be wrong', bullets: c.knownGaps.map((text) => ({ kind: 'issue', text })) };
}

/** The other blocks of the card for "How sure are we?": what the checks did, the measured fires, the grid study, the tiers. */
export function validityBlocks(c: CardData): CardBlock[] {
  const p = c.properties;
  const g = c.goldens;
  const e = c.engines;
  const facts: CardFact[] = [];
  // The results of the fixed scenarios were first stored in 0.10.0.
  const firstRecording = !!c.release?.startsWith('0.10.');
  const fixed = g ? `${n(g.total, 'scenario', 'scenarios')} (flat, slope, ridge, wind change, Katoomba in the ${g.tiers.length > 1 ? 'Fast and Standard tiers' : 'Fast tier'})` : '';
  if (p)
    facts.push({
      id: 'val-properties',
      key: 'Properties that must hold',
      value: `${p.hold} of ${p.total} hold`,
      note:
        'Turn the map, add wind, add moisture, put in a firebreak, change something later, refine the grid or the step: the result must change the way it should. ' +
        `Run on random made-up terrains and on two real places${p.findings > 0 ? `; ${n(p.findings, 'case', 'cases')} came out just outside the band set beforehand and ${p.findings === 1 ? 'is' : 'are'} kept as a known finding` : ''}.`,
    });
  if (g)
    facts.push({
      id: 'val-golden',
      key: 'Fixed scenarios',
      value: `${g.hold} of ${g.total} ${firstRecording ? 'recorded' : 'unchanged'}`,
      note: firstRecording
        ? `${fixed} were recorded for the first time in this release, so there is no earlier result to compare with. A second run gave the same results. From the next release on, a change in results is noticed and explained.`
        : `${fixed} are run at each release and compared with the stored results, so a change in results is noticed and explained.`,
    });
  if (c.fuzz)
    facts.push({
      id: 'val-stress',
      key: 'Random stress cases',
      value: `${c.fuzz.cases} run`,
      note: `Gale and calm, bone dry and saturated, steep and flat, ignitions at an edge or a corner. No number went wrong, no area was impossible, no burnt cell un-burnt${c.fuzz.findings > 0 ? `; in ${n(c.fuzz.findings, 'case', 'cases')} the Head fire speed stayed on the screen after the fire had stopped (above)` : ''}.`,
    });
  if (e)
    facts.push({
      id: 'val-engines',
      key: 'Same result in a browser',
      value: e.same ? 'Identical' : `${e.scenariosIdentical} of ${e.scenarios} identical`,
      note: e.same
        ? `${n(e.scenarios, 'scenario', 'scenarios')} run in Node and in a browser worker (${e.browser}) gave the same result at all ${e.marks} marks. No phone was tried.`
        : `${n(e.scenarios, 'scenario', 'scenarios')} run in Node and in a browser worker (${e.browser}); ${e.scenariosIdentical} gave the same result at every mark, the others are not identical (burnt area, head rate and arrival times ${e.maxRelativePct === 0 ? 'show no difference above 0.01' : `agree within ${e.maxRelativePct}`}${NB}%). No phone was tried.`,
    });
  facts.push({
    id: 'val-claims',
    key: 'Claims in the register',
    value: `${c.claims.total}`,
    note: `What this app says about the fire, the wind and its data, each with its source and, where there is one, the check on it: ${c.claims.checked} checked, ${c.claims.partly} partly, ${c.claims.unchecked} not checked, ${c.claims.knownGap} known gaps.`,
  });
  const missing = [...(p && g && c.fuzz ? [] : ['the properties that must hold, the fixed scenarios and the random stress cases']), ...(e ? [] : ['the same scenarios in a browser'])];
  const pending: CardBlock[] = missing.length ? [{ type: 'text', tone: 'warn', text: `Not recorded yet for this release: ${missing.join('; ')}.` }] : [];
  const fires: CardBlock[] = c.fires.length ? [{ type: 'bullets', title: 'Compared with measured fires', bullets: c.fires.map((text) => ({ kind: 'note', text })) }] : [];
  const studies: CardBlock[] = c.studies.length ? [{ type: 'bullets', title: 'What other measurements found', bullets: c.studies.map((text) => ({ kind: 'note', text })) }] : [];
  const grid: CardBullet[] = c.convergence.map((x) => ({
    kind: 'note',
    text: `${x.site}, ${x.hours} hours, ${x.embers ? 'with' : 'without'} embers: ${x.cellsM[1]}${NB}m cells burn ${moreOrLess(x.areaPct)} than ${x.cellsM[0]}${NB}m cells, and ${x.blocksPct}${NB}% of the 60${NB}m blocks that either run burnt are burnt in both.`,
  }));
  return [
    {
      type: 'facts',
      title: c.run ? `Checked for each release (the run of ${day(c.run.ranAt)})` : 'Checked for each release',
      facts,
    },
    ...pending,
    ...fires,
    {
      type: 'bullets',
      title: 'How far a finer grid changes the answer',
      bullets: [
        ...grid,
        { kind: 'note', text: 'Finer cells are a different setting of the same model, not a more accurate one: nothing shows which is closer to a real fire.' },
      ],
    },
    {
      type: 'text',
      text:
        'The Fast, Standard and High settings give different fires. ' +
        `In ${c.tiers.compared} test runs with Standard or High on two real places, the burnt area at the end differed from the one with Fast by ${c.tiers.leastPct}${NB}% to ${c.tiers.mostPct}${NB}%, and nothing shows which setting is closest to a real fire.`,
    },
    ...studies,
    {
      type: 'text',
      tone: 'warn',
      text: c.fires.length
        ? 'Apart from what is named under “Compared with measured fires”, all of this compares the simulation with its own formulas, with published rules of thumb, with a finer run of itself or with itself turned or changed. No recorded bushfire has been compared.'
        : 'All of this compares the simulation with its own formulas, with published rules of thumb, with a finer run of itself or with itself turned or changed. None of it compares it with a recorded fire.',
    },
  ];
}
