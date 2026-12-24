/** What rules D and E open, and the way up at the six starts. Ground and canopy only, no fire. Prints JSON. */
import { readFileSync, writeFileSync } from 'node:fs';
import { loadSite, SITES } from './kit';
import { wayUp } from './map';

export default async function main(out: string): Promise<void> {
  const places = JSON.parse(readFileSync('studies/cliff-effect/results/sites.json', 'utf8')) as Record<string, { starts: { x: number; y: number; points: { x: number; y: number; z: number; pastTopM: number }[] }[] }>;
  const res: Record<string, unknown> = {};
  for (const id of SITES) {
    const s = await loadSite(id, 'fast');
    const walls = Object.fromEntries((['A', 'C', 'D', 'E'] as const).map((q) => [q, s.treated[q].wall.reduce((a, b) => a + b, 0)]));
    let added = 0;
    for (let k = 0; k < s.treated.A.wall.length; k++) if (!s.treated.A.wall[k] && (s.treated.D.wall[k] || s.treated.E.wall[k])) added++;
    const opened = { D: { cells: 0, stillBare: 0 }, E: { cells: 0, stillBare: 0 } };
    for (const q of ['D', 'E'] as const) for (let k = 0; k < s.treated.A.wall.length; k++) if (s.treated.A.wall[k] && !s.treated[q].wall[k]) { opened[q].cells++; if (s.treated[q].blocked[k]) opened[q].stillBare++; }
    res[id] = { walls, opened, wallsNotInA: added, waysUpM: places[id]!.starts.map((p) => Object.fromEntries((['A', 'C', 'D', 'E'] as const).map((q) => [q, wayUp(s, p, q, () => false)]))) };
  }
  writeFileSync(out, `${JSON.stringify(res, null, 1)}\n`);
  console.log(JSON.stringify(res));
}
