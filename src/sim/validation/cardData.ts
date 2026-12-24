/**
 * The shape of card.json, the per-release validation card's data (made by scripts/validity-card.mjs from the claims register, the golden
 * files, the measured run and the studies; read by src/ui/validityCard.ts). Types only: the app's lazy chunk imports this file, so it
 * must not import node modules. What a release has not recorded yet is null, and the card says so.
 */
export interface CardData {
  /** The release the run was made for; null before it. */
  release: string | null;
  /** When the run behind the figures was made, and where. */
  run: { ranAt: string; node: string; platform: string } | null;
  claims: { total: number; checked: number; partly: number; unchecked: number; knownGap: number };
  /** Properties that must hold: how many were run, how many hold, how many are a known finding. */
  properties: { total: number; hold: number; findings: number } | null;
  goldens: { total: number; hold: number; tiers: string[] } | null;
  /** Random stress cases run, and how many show the one known finding (F3: a head rate still shown when the fire has stopped). */
  fuzz: { cases: number; findings: number } | null;
  /** The same golden scenarios in Node and in a browser worker: how many gave the same snapshot hash at every mark, and how far the rest differ (percent). */
  engines: { same: boolean; scenariosIdentical: number; scenarios: number; marks: number; browser: string; maxRelativePct: number } | null;
  /** Cells of the first size against the second on a bundled site (the 4 h study of the desktop work), area and block overlap in percent. */
  convergence: { site: string; embers: boolean; cellsM: number[]; hours: number; areaPct: number; blocksPct: number }[];
  /** Runs of the 3-D tiers compared with the Fast tier on two real sites: how many, and the smallest and largest difference in burnt area at the end (percent). */
  tiers: { compared: number; leastPct: number; mostPct: number };
  /** What comparisons with measured fires found (the register's cardFires); empty while there is none. */
  fires: string[];
  /** What measurements of the simulation itself found (the register's cardStudy). */
  studies: string[];
  /** The known gaps in plain words (from the register's cardLine). */
  knownGaps: string[];
}
