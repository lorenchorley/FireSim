/**
 * Step 1, no fire: what each treatment changes (counts per site), and where the fire is lit and the fixed points are.
 * Terrain and fuel only decide; no simulation is run here. Writes results/sites.json and results/map-<site>.svg.
 */
import { writeFileSync } from 'node:fs';
import { FuelType, type Terrain } from '../../../src/core/types';
import { loadSite, SITES, TREATMENTS, type Site, type Treatment } from './kit';

const DEG = Math.PI / 180;
/** The rules that choose the places. Fixed before any fire was run. */
export const PLACE = {
  /** The start lies at most this far from the centre, along x and along y (m). */
  maxFromCentreM: 1800,
  /** Distance from the start to the first wall cell on the way up (m). */
  wallFromM: 250,
  wallToM: 700,
  /** The wall ends, and the ground above begins, at most this far after the first wall cell (m). */
  topWithinM: 400,
  /** The ground above is at least this much higher than the start (m) and at most this steep (degrees). */
  riseM: 120,
  topMaxSlopeDeg: 25,
  /** Room left between the top and the edge of the area, in the direction of the fire (m). */
  roomM: 1000,
  /** The wall must be there on parallel lines up to this far to each side (m), one line every 60 m. */
  sideM: 900,
  sideStepM: 60,
  /** Second start at least this far from the first (m). */
  apartM: 1200,
  /** Fixed points: distance past the top (m). */
  pointsM: [60, 300, 600],
  /** Every fixed point is at most this far below the top (m), so that it is on the high ground and not down the other side. */
  pointsMaxDropM: 50,
} as const;

const cellAt = (t: Terrain, x: number, y: number): number => {
  const g = t.grid;
  const i = Math.round((x - g.x0) / g.cellSize);
  const j = Math.round((y - g.y0) / g.cellSize);
  return i < 0 || j < 0 || i >= g.nx || j >= g.ny ? -1 : j * g.nx + i;
};

interface Start {
  x: number;
  y: number;
  z: number;
  /** Direction from the start up to the wall (degrees, towards). */
  up: number;
  top: { x: number; y: number; z: number; distM: number };
  wallShare: number;
  leftShare: number;
  rightShare: number;
  points: { x: number; y: number; z: number; pastTopM: number }[];
  windUpFrom: number;
  windAcrossFrom: number;
}

/** Walk a line from (x, y): the first wall cell in the allowed distance and the first open cell after it. */
function ray(s: Site, x: number, y: number, up: number, near: number): { wallM: number; topM: number } | null {
  const t = s.terrain;
  const dx = Math.sin(up * DEG);
  const dy = Math.cos(up * DEG);
  const wall = s.treated.A.wall;
  let w = -1;
  for (let d = 0; d <= PLACE.wallToM + PLACE.topWithinM; d += 15) {
    const k = cellAt(t, x + d * dx, y + d * dy);
    if (k < 0) return null;
    if (w < 0) {
      if (d > PLACE.wallToM) return null;
      if (wall[k]) {
        if (d < near) return null;
        w = d;
      }
    } else if (d - w > PLACE.topWithinM) return null;
    else if (!wall[k] && t.slopeDeg[k]! <= PLACE.topMaxSlopeDeg && t.elevation[k]! - t.elevation[cellAt(t, x, y)]! >= PLACE.riseM) return { wallM: w, topM: d };
  }
  return null;
}

function findStarts(s: Site): Start[] {
  const t = s.terrain;
  const g = t.grid;
  const all: Start[] = [];
  const open = (k: number): boolean => k >= 0 && TREATMENTS.every((q) => !s.treated[q].blocked[k]);
  for (let j = 0; j < g.ny; j += 2) {
    for (let i = 0; i < g.nx; i += 2) {
      const k = j * g.nx + i;
      const x = g.x0 + i * g.cellSize;
      const y = g.y0 + j * g.cellSize;
      if (Math.abs(x) > PLACE.maxFromCentreM || Math.abs(y) > PLACE.maxFromCentreM || !open(k)) continue;
      let ok = true;
      for (let dj = -2; dj <= 2 && ok; dj++) for (let di = -2; di <= 2; di++) if (!open(cellAt(t, x + di * 30, y + dj * 30))) ok = false;
      if (!ok) continue;
      for (let up = 0; up < 360; up += 22.5) {
        const r = ray(s, x, y, up, PLACE.wallFromM);
        if (!r) continue;
        const dx = Math.sin(up * DEG);
        const dy = Math.cos(up * DEG);
        const far = r.topM + PLACE.roomM;
        if (cellAt(t, x + far * dx, y + far * dy) < 0) continue;
        // The wall on parallel lines to the left and to the right.
        let left = 0;
        let right = 0;
        const m = PLACE.sideM / PLACE.sideStepM;
        for (let q = 1; q <= m; q++) {
          const o = q * PLACE.sideStepM;
          if (ray(s, x + o * dy, y - o * dx, up, 0)) right++;
          if (ray(s, x - o * dy, y + o * dx, up, 0)) left++;
        }
        const kt = cellAt(t, x + r.topM * dx, y + r.topM * dy);
        const zTop = t.elevation[kt]!;
        const points = [];
        for (const p of PLACE.pointsM) {
          const px = x + (r.topM + p) * dx;
          const py = y + (r.topM + p) * dy;
          const kp = cellAt(t, px, py);
          if (kp < 0 || !open(kp) || t.elevation[kp]! < zTop - PLACE.pointsMaxDropM) break;
          points.push({ x: Math.round(px), y: Math.round(py), z: Math.round(t.elevation[kp]!), pastTopM: p });
        }
        if (points.length < PLACE.pointsM.length) continue;
        all.push({
          x, y, z: Math.round(t.elevation[k]!), up,
          top: { x: Math.round(x + r.topM * dx), y: Math.round(y + r.topM * dy), z: Math.round(zTop), distM: r.topM },
          wallShare: (left + right + 1) / (2 * m + 1), leftShare: left / m, rightShare: right / m, points,
          windUpFrom: (up + 180) % 360,
          // Across: along the wall, towards the side where the wall goes on longer (a tie goes to the right).
          windAcrossFrom: right >= left ? (up + 270) % 360 : (up + 90) % 360,
        });
      }
    }
  }
  all.sort((a, b) => b.wallShare - a.wallShare || a.top.distM - b.top.distM || a.y - b.y || a.x - b.x || a.up - b.up);
  const out: Start[] = [];
  for (const c of all) if (out.every((o) => Math.hypot(o.x - c.x, o.y - c.y) >= PLACE.apartM) && out.length < 2) out.push(c);
  console.log(`${s.id}: ${all.length} places fit the rules`);
  return out;
}

/** Length (m) of the shortest way on open cells from the start to the first fixed point, or null. `extra` closes more cells. */
export function wayUp(s: Site, p: Pick<Start, 'x' | 'y' | 'points'>, q: Treatment, extra: (k: number) => boolean): number | null {
  const g = s.terrain.grid;
  const shut = s.treated[q].blocked;
  const goal = cellAt(s.terrain, p.points[0]!.x, p.points[0]!.y);
  const dist = new Float64Array(shut.length).fill(Infinity);
  const from = cellAt(s.terrain, p.x, p.y);
  dist[from] = 0;
  // Plain relaxation in rounds: the grid is small and this runs a few times only.
  let now = [from];
  while (now.length) {
    const next = new Set<number>();
    for (const k of now) {
      const i = k % g.nx;
      const j = (k - i) / g.nx;
      for (let dj = -1; dj <= 1; dj++)
        for (let di = -1; di <= 1; di++) {
          const ii = i + di;
          const jj = j + dj;
          if ((!di && !dj) || ii < 0 || jj < 0 || ii >= g.nx || jj >= g.ny) continue;
          const c = jj * g.nx + ii;
          const d = dist[k]! + g.cellSize * Math.hypot(di, dj);
          if (shut[c] || extra(c) || d >= dist[c]! - 1e-6) continue;
          // No squeezing between two closed cells that touch at a corner.
          if (di && dj && (shut[k + di] || extra(k + di) || shut[k + dj * g.nx] || extra(k + dj * g.nx))) continue;
          dist[c] = d;
          next.add(c);
        }
    }
    now = [...next];
  }
  return Number.isFinite(dist[goal]!) ? Math.round(dist[goal]!) : null;
}

function svg(s: Site, starts: Start[]): string {
  const g = s.terrain.grid;
  const z = s.terrain.elevation;
  const runs = (f: (k: number) => boolean, fill: string): string => {
    let d = '';
    for (let j = 0; j < g.ny; j++)
      for (let i = 0; i < g.nx; i++)
        if (f(j * g.nx + i)) {
          let e = i;
          while (e < g.nx && f(j * g.nx + e)) e++;
          d += `M${i} ${g.ny - 1 - j}h${e - i}v1h${i - e}z`;
          i = e;
        }
    return `<path fill="${fill}" d="${d}"/>`;
  };
  const lo = s.terrain.minElevation;
  const span = s.terrain.maxElevation - lo;
  let bands = `<rect width="200" height="200" fill="#dfe8da"/>`;
  const shades = ['#d3dfcd', '#c6d5bf', '#ecebdc', '#f3f1e6'];
  for (let q = 0; q < 4; q++) bands += runs((k) => z[k]! >= lo + (span * (q + 1)) / 5, shades[q]!);
  const A = s.treated.A.blocked;
  const B = s.treated.B.blocked;
  const C = s.treated.C.blocked;
  const X = (x: number): number => (x - g.x0) / g.cellSize + 0.5;
  const Y = (y: number): number => g.ny - ((y - g.y0) / g.cellSize + 0.5);
  let marks = '';
  starts.forEach((p, q) => {
    marks += `<line x1="${X(p.x)}" y1="${Y(p.y)}" x2="${X(p.points[2]!.x)}" y2="${Y(p.points[2]!.y)}" stroke="#1b1b1b" stroke-width=".6" stroke-dasharray="2 1.5"/>`;
    marks += `<circle cx="${X(p.x)}" cy="${Y(p.y)}" r="2.6" fill="#d9480f" stroke="#fff" stroke-width=".7"/><text x="${X(p.x) + 4}" y="${Y(p.y) + 2}" font-size="7" font-weight="700">${q + 1}</text>`;
    for (const r of p.points) marks += `<circle cx="${X(r.x)}" cy="${Y(r.y)}" r="1.7" fill="#fff" stroke="#1b1b1b" stroke-width=".7"/>`;
  });
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 222" width="800" font-family="sans-serif" fill="#1b1b1b">
<title>${s.id}: cells where fire can never burn under each cliff treatment</title><rect width="200" height="222" fill="#fff"/>
<g shape-rendering="crispEdges">${bands}${runs((k) => A[k] === 1 && !C[k] && !B[k], '#7a8fb8')}${runs((k) => C[k] === 1 && !B[k], '#b3261e')}${runs((k) => B[k] === 1, '#4a4a4a')}</g>${marks}
<g font-size="5.2"><rect x="2" y="203" width="5" height="5" fill="#7a8fb8"/><text x="9" y="207.5">wall today (A), open in B and C</text><rect x="100" y="203" width="5" height="5" fill="#b3261e"/><text x="107" y="207.5">bare rock: wall in C (almost all also in A)</text>
<text x="2" y="216.5">paler: higher ground</text><circle cx="102" cy="214.5" r="2.4" fill="#d9480f"/><text x="107" y="216.5">start</text><circle cx="124" cy="214.5" r="1.7" fill="#fff" stroke="#1b1b1b" stroke-width=".7"/><text x="128" y="216.5">fixed point (6 km, north up)</text></g></svg>\n`;
}

export default async function main(outDir: string): Promise<void> {
  const out: Record<string, unknown> = { place: PLACE };
  for (const id of SITES) {
    const s = await loadSite(id, 'fast');
    const n = s.terrain.elevation.length;
    const sum = (f: (k: number) => boolean): number => {
      let c = 0;
      for (let k = 0; k < n; k++) if (f(k)) c++;
      return c;
    };
    const { A, B, C } = s.treated;
    const nonFuel = (q: typeof A, k: number): boolean => q.scenario.fuel.type[k] === FuelType.NonFuel || q.scenario.fuel.type[k] === FuelType.Water;
    const types = (q: typeof A): Record<string, number> => {
      const c: Record<string, number> = {};
      for (let k = 0; k < n; k++) if (A.wall[k]) c[FuelType[q.scenario.fuel.type[k]!]!] = (c[FuelType[q.scenario.fuel.type[k]!]!] ?? 0) + 1;
      return c;
    };
    const counts = {
      cells: n,
      canopyValidShare: s.canopyValidShare,
      fuelRebuildIdentical: s.fuelRebuildIdentical,
      inferredCells: s.inferredCells,
      mappedNonFuel: s.mappedNonFuel,
      chuteCellsC: sum((k) => s.chute[k] === 1),
      wall: { A: sum((k) => A.wall[k] === 1), B: sum((k) => B.wall[k] === 1), C: sum((k) => C.wall[k] === 1) },
      // Walls that are walls only because the 30 m slope is over 45 degrees (landform Cliff), and not by the two sub-cell rules.
      wallOnlyByCellSlopeA: sum((k) => A.wall[k] === 1 && s.terrain.cliffFraction![k]! < 0.3 && s.terrain.slopeP90Deg![k]! < 60),
      nonFuelOrWater: { A: sum((k) => nonFuel(A, k)), B: sum((k) => nonFuel(B, k)), C: sum((k) => nonFuel(C, k)) },
      blocked: { A: sum((k) => A.blocked[k] === 1), B: sum((k) => B.blocked[k] === 1), C: sum((k) => C.blocked[k] === 1) },
      openedAtoB: sum((k) => A.blocked[k] === 1 && !B.blocked[k]),
      openedAtoC: sum((k) => A.blocked[k] === 1 && !C.blocked[k]),
      openedAtoCWithRockUnder01: sum((k) => A.blocked[k] === 1 && !C.blocked[k] && s.rock[k]! < 0.1),
      openedAtoCWithRock01to05: sum((k) => A.blocked[k] === 1 && !C.blocked[k] && s.rock[k]! >= 0.1),
      closedAtoC: sum((k) => !A.blocked[k] && C.blocked[k] === 1),
      wallsOfCnotInA: sum((k) => C.wall[k] === 1 && !A.wall[k]),
      fuelTypeChangedAtoB: sum((k) => A.scenario.fuel.type[k] !== B.scenario.fuel.type[k]),
      fuelTypeChangedOutsideTodaysWalls: sum((k) => A.scenario.fuel.type[k] !== B.scenario.fuel.type[k] && !A.wall[k]),
      landformChanged: sum((k) => A.scenario.terrain.landform[k] !== B.scenario.terrain.landform[k]),
      fuelOnTodaysWalls: { A: types(A), B: types(B), C: types(C) },
    };
    const starts = findStarts(s);
    // How far the fire must go on the ground, in A, in C, and in C if cells that are partly rock (0.1 or more) were closed too.
    const ways = starts.map((p) => ({
      straightM: Math.round(Math.hypot(p.points[0]!.x - p.x, p.points[0]!.y - p.y)),
      A: wayUp(s, p, 'A', () => false),
      C: wayUp(s, p, 'C', () => false),
      CwithoutPartRock: wayUp(s, p, 'C', (k) => s.rock[k]! >= 0.1),
    }));
    out[id] = { counts, starts, waysUpM: ways };
    console.log(JSON.stringify(ways));
    console.log(JSON.stringify({ id, counts, starts }, null, 1));
    writeFileSync(`${outDir}/map-${id}.svg`, svg(s, starts));
  }
  writeFileSync(`${outDir}/sites.json`, `${JSON.stringify(out, null, 1)}\n`);
}
