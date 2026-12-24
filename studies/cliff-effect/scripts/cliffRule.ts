/**
 * The rule of SPEC-FOR-CSHARP.md as one pure function, and the table of cases a C# unit test can check.
 *   node studies/cliff-effect/scripts/launch.mjs cliffRule.ts <out.json>
 */
import { writeFileSync } from 'node:fs';

/** Today's walls (src/terrain/analysis.ts, src/fire/terrainFeatures.ts). */
export const WALL = { slopeDeg: 45, cliffFraction: 0.3, p90Deg: 60 } as const;
/** When a wall opens (new). */
export const OPEN = { cover: 0.7, slopeMaxDeg: 60, cliffFraction: 0.3 } as const;

export interface Cell { slopeDeg: number; cliffFraction: number; slopeP90Deg: number; coverValid: boolean; cover: number }

export const wallToday = (c: Cell): boolean => c.slopeDeg > WALL.slopeDeg || c.cliffFraction >= WALL.cliffFraction || c.slopeP90Deg >= WALL.p90Deg;
export const opens = (c: Cell): boolean => wallToday(c) && c.coverValid && c.cover >= OPEN.cover && c.slopeDeg <= OPEN.slopeMaxDeg && c.cliffFraction < OPEN.cliffFraction;

const CASES: [string, Cell][] = [
  ['gentle forest', { slopeDeg: 20, cliffFraction: 0, slopeP90Deg: 28, coverValid: true, cover: 0.9 }],
  ['steep forest, at the edge of today\'s rule', { slopeDeg: 45, cliffFraction: 0, slopeP90Deg: 50, coverValid: true, cover: 0.9 }],
  ['steep forest', { slopeDeg: 48, cliffFraction: 0, slopeP90Deg: 54, coverValid: true, cover: 0.9 }],
  ['steep forest, cover exactly at the limit', { slopeDeg: 48, cliffFraction: 0, slopeP90Deg: 54, coverValid: true, cover: 0.7 }],
  ['steep, cover just under the limit', { slopeDeg: 48, cliffFraction: 0, slopeP90Deg: 54, coverValid: true, cover: 0.69 }],
  ['steep, no canopy data', { slopeDeg: 48, cliffFraction: 0, slopeP90Deg: 54, coverValid: false, cover: 0.9 }],
  ['steep, cover is not a number', { slopeDeg: 48, cliffFraction: 0, slopeP90Deg: 54, coverValid: true, cover: NaN }],
  ['bare rock face', { slopeDeg: 62, cliffFraction: 0.67, slopeP90Deg: 74, coverValid: true, cover: 0.1 }],
  ['trees on a slope of exactly 60 degrees', { slopeDeg: 60, cliffFraction: 0.22, slopeP90Deg: 63, coverValid: true, cover: 0.8 }],
  ['trees on a slope over 60 degrees', { slopeDeg: 60.5, cliffFraction: 0.22, slopeP90Deg: 63, coverValid: true, cover: 0.8 }],
  ['moderate slope with a small steep step, trees', { slopeDeg: 38, cliffFraction: 0.22, slopeP90Deg: 62, coverValid: true, cover: 0.85 }],
  ['cliff line with trees on its ledges', { slopeDeg: 50, cliffFraction: 0.33, slopeP90Deg: 66, coverValid: true, cover: 0.85 }],
  ['steep part exactly at the limit', { slopeDeg: 50, cliffFraction: 0.3, slopeP90Deg: 61, coverValid: true, cover: 0.85 }],
];

export default function main(out: string): void {
  const rows = CASES.map(([name, c]) => ({ name, ...c, cover: Number.isNaN(c.cover) ? 'NaN' : c.cover, wallToday: wallToday(c), opens: opens(c), wallNew: wallToday(c) && !opens(c) }));
  writeFileSync(out, `${JSON.stringify(rows, null, 1)}\n`);
  for (const r of rows) console.log(`| ${r.name} | ${r.slopeDeg} | ${r.cliffFraction} | ${r.slopeP90Deg} | ${r.coverValid ? 'yes' : 'no'} | ${r.cover} | ${r.wallToday ? 1 : 0} | ${r.opens ? 1 : 0} | ${r.wallNew ? 1 : 0} |`);
}
