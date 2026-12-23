/**
 * Step 2: runs a share of the job list, one simulation after the other, one small JSON (and one arrival raster) per run.
 * A run whose JSON exists is skipped, so a job that was cut goes on from what is done.
 *
 * From the root of the repository:
 *   node studies/cliff-effect/scripts/launch.mjs run.ts <jobs.json> <outDir> <share> <shares>
 */
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { Simulation } from '../../../src/sim/simulation';
import { pointIgnition, withIgnitions } from '../../../src/sim/testing/scenarios';
import type { QualityTier, Terrain } from '../../../src/core/types';
import { loadSite, withWindFrom, TREATMENTS, type Site, type Treatment } from './kit';

export interface Job {
  id: string;
  site: string;
  start: 1 | 2;
  wind: 'up' | 'across';
  embers: boolean;
  treatment: Treatment;
  seed: number;
  tier: QualityTier;
  hours: number;
}

/** The fire counts as above the cliff when this many cells (30 m) of the ground above have burnt: 10 cells = 0.9 ha. */
const ABOVE_CELLS = 10;
/** The ground above: within this distance of the top (m) and at most this far below it (m). */
const ABOVE_RADIUS_M = 900;
const ABOVE_DROP_M = 50;

interface Place {
  x: number;
  y: number;
  top: { x: number; y: number; z: number };
  points: { x: number; y: number }[];
  windUpFrom: number;
  windAcrossFrom: number;
}

const at = (t: Terrain, x: number, y: number): number => {
  const g = t.grid;
  return Math.round((y - g.y0) / g.cellSize) * g.nx + Math.round((x - g.x0) / g.cellSize);
};

/** Cells of the ground above: joined to the first fixed point without crossing a cell that is closed in any treatment. */
function groundAbove(s: Site, p: Place): Uint32Array {
  const g = s.terrain.grid;
  const z = s.terrain.elevation;
  const ok = (k: number): boolean => {
    const i = k % g.nx;
    const x = g.x0 + i * g.cellSize;
    const y = g.y0 + ((k - i) / g.nx) * g.cellSize;
    return Math.hypot(x - p.top.x, y - p.top.y) <= ABOVE_RADIUS_M && z[k]! >= p.top.z - ABOVE_DROP_M && TREATMENTS.every((q) => !s.treated[q].blocked[k]);
  };
  const first = at(s.terrain, p.points[0]!.x, p.points[0]!.y);
  const seen = new Uint8Array(z.length);
  const queue = [first];
  seen[first] = 1;
  for (let h = 0; h < queue.length; h++) {
    const k = queue[h]!;
    const i = k % g.nx;
    const j = (k - i) / g.nx;
    for (const [di, dj] of [[1, 0], [-1, 0], [0, 1], [0, -1]] as const) {
      const ii = i + di;
      const jj = j + dj;
      if (ii < 0 || jj < 0 || ii >= g.nx || jj >= g.ny) continue;
      const q = jj * g.nx + ii;
      if (!seen[q] && ok(q)) {
        seen[q] = 1;
        queue.push(q);
      }
    }
  }
  return Uint32Array.from(queue);
}

export default async function main(jobsPath: string, outDir: string, share = '0', shares = '1'): Promise<void> {
  mkdirSync(outDir, { recursive: true });
  const places = JSON.parse(readFileSync('studies/cliff-effect/results/sites.json', 'utf8')) as Record<string, { starts: Place[] }>;
  const jobs = (JSON.parse(readFileSync(jobsPath, 'utf8')) as Job[]).filter((_, q) => q % Number(shares) === Number(share));
  const sites = new Map<string, Site>();
  let n = 0;
  for (const job of jobs) {
    n++;
    const file = `${outDir}/${job.id}.json`;
    if (existsSync(file)) continue;
    const key = `${job.site}|${job.tier}`;
    if (!sites.has(key)) sites.set(key, await loadSite(job.site, job.tier));
    const s = sites.get(key)!;
    const p = places[job.site]!.starts[job.start - 1]!;
    const windFrom = job.wind === 'up' ? p.windUpFrom : p.windAcrossFrom;
    const scenario = withIgnitions(withWindFrom(s.treated[job.treatment].scenario, windFrom), [pointIgnition('a', p.x, p.y, 0, 60)], { seed: job.seed, embers: job.embers });
    const t0 = performance.now();
    const sim = new Simulation(scenario, { tier: job.tier });
    sim.spinUp();
    const T = job.hours * 3600;
    for (let t = 600; t <= T + 1e-6; t += 600) sim.advance(t);
    const wallS = (performance.now() - t0) / 1000;
    const snap = sim.snapshot();
    const tA = snap.fire.arrivalTime;
    const g = s.terrain.grid;
    const cellHa = (g.cellSize * g.cellSize) / 1e4;

    // Ground that can burn in every treatment: the area compared, so that opening the wall cells does not itself add area.
    const open = new Uint8Array(tA.length);
    for (let k = 0; k < tA.length; k++) open[k] = TREATMENTS.every((q) => !s.treated[q].blocked[k]) ? 1 : 0;
    const steps = Math.round(T / 600);
    const areaHa = new Array<number>(steps).fill(0);
    const areaAllHa = new Array<number>(steps).fill(0);
    let edgeS = Infinity;
    let burntOnTodaysWalls = 0;
    for (let k = 0; k < tA.length; k++) {
      const a = tA[k]!;
      if (!(a <= T)) continue;
      if (s.treated.A.wall[k]) burntOnTodaysWalls++;
      const first = Math.max(0, Math.ceil(a / 600) - 1);
      for (let q = first; q < steps; q++) {
        areaAllHa[q]! += cellHa;
        if (open[k]) areaHa[q]! += cellHa;
      }
      const i = k % g.nx;
      const j = (k - i) / g.nx;
      if ((i < 2 || j < 2 || i >= g.nx - 2 || j >= g.ny - 2) && a < edgeS) edgeS = a;
    }
    // A fixed point is reached when any of the 3 x 3 cells around it burns.
    const pointS = p.points.map((r) => {
      const c = at(s.terrain, r.x, r.y);
      let m = Infinity;
      for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) m = Math.min(m, tA[c + dj * g.nx + di]!);
      return m <= T ? Math.round(m) : null;
    });
    const above = groundAbove(s, p);
    const times = Array.from(above, (k) => tA[k]!).filter((a) => a <= T).sort((a, b) => a - b);
    const crossS = times.length >= ABOVE_CELLS ? Math.round(times[ABOVE_CELLS - 1]!) : null;
    const round = (v: number): number => Math.round(v * 10) / 10;
    const raster = new Uint16Array(tA.length).fill(65535);
    for (let k = 0; k < tA.length; k++) if (tA[k]! <= T) raster[k] = Math.max(0, Math.round(tA[k]! / 10));
    writeFileSync(`${outDir}/${job.id}.arrival.gz`, gzipSync(new Uint8Array(raster.buffer)));
    const row = {
      ...job, windFrom, areaHa: areaHa.map(round), areaAllHa: areaAllHa.map(round), pointS, crossS, edgeS: Number.isFinite(edgeS) ? Math.round(edgeS) : null,
      aboveCells: above.length, aboveBurnt: times.length, burntOnTodaysWalls, spotFires: snap.stats.spotFires, wallS: round(wallS), node: process.version,
    };
    writeFileSync(`${file}.part`, JSON.stringify(row));
    renameSync(`${file}.part`, file);
    console.log(`${n}/${jobs.length} ${job.id} ${row.wallS} s, ${row.areaHa.at(-1)} ha, points ${pointS.map((v) => (v === null ? '-' : Math.round(v / 60))).join(' ')} min, above ${crossS === null ? '-' : Math.round(crossS / 60)} min, edge ${row.edgeS === null ? '-' : Math.round(row.edgeS / 60)} min, spots ${row.spotFires}`);
  }
}
