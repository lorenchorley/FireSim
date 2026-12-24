/**
 * Evidence study: do the walls of FireSim hold real fires? Method and decision rule: ../EVIDENCE-METHOD.md.
 *   node studies/cliff-effect/scripts/launch.mjs evidence.ts <data folder> ground      counts from the ground only, no fire data is opened
 *   node studies/cliff-effect/scripts/launch.mjs evidence.ts <data folder> fire <out>  the measurement
 * The walls come from the app's own functions. Not built, not shipped.
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { decode } from 'fast-png';
import { fromArrayBuffer } from 'geotiff';
import { LocalProjection } from '../../../src/core/geo';
import { boxBlur, makeGridSpec, type GridSpec } from '../../../src/core/grid';
import { Landform } from '../../../src/core/types';
import { computeTerrainFeatures, subCellSlopeStats, TERRAIN_FEATURE_PARAMS } from '../../../src/fire/terrainFeatures';
import { buildTerrain, terrainDerived } from '../../../src/terrain/analysis';
import { slopeDegOf } from '../../../src/scenario/terrain';
import { DEMO_SITES } from '../../../src/data/demoSites';

/** Every number of the method. */
export const M = {
  cell: 30, fine: 10,
  rock: { slopeDeg: 55, wall: 0.5 },
  forest: { cover: 0.7, slopeMax: 60 },
  ring: { outer: 3, inner: 1, minCells: 10, burnt: 0.9 },
  steepControl: [30, 45] as const,
  pair: { everyCells: 3, lengthM: 240, minAngleDeg: 20, wayRoundM: 720, maxWayM: 2400 },
  cellBurnt: 0.5,
  unitShare: [0.02, 0.98] as const,
  minCells: 50,
  outlineMinHa: 100, partMinHa: 10, insideMarginM: 300,
  blockCells: 30, reps: 1000,
} as const;

const REGION = { lat: -33.68, lon: 150.35, tiles: 5, tileM: 9000 };
const RAD = Math.PI / 180;
const R_MERC = 6378137;
export const mercX = (lon: number): number => R_MERC * lon * RAD;
export const mercY = (lat: number): number => R_MERC * Math.log(Math.tan(Math.PI / 4 + (lat * RAD) / 2));

type Kind = 'rock' | 'forest' | 'broken' | 'only45' | 'steep60';
interface Ground {
  id: string; g: GridSpec; fine: GridSpec; z: Float32Array; slope: Float32Array; wall: Uint8Array;
  /** Wall kinds that need canopy data (sites only): 1 rock, 2 forest, 3 broken; 0 elsewhere. */
  kind: Uint8Array | null;
  /** 1 where the cell is a wall only because its 30 m slope is over 45 degrees. */
  only45: Uint8Array;
  /** Canopy cover per cell (sites only). */
  cover: Float32Array | null;
}

function ground(id: string, origin: { lat: number; lon: number }, extent: number, fineZ: Float32Array, canopy: Float32Array | null): Ground {
  const g = makeGridSpec(origin, extent, M.cell);
  const fine = makeGridSpec(origin, extent, M.fine);
  const b = M.cell / M.fine;
  const n = g.nx * g.ny;
  const z = new Float32Array(n);
  for (let j = 0; j < g.ny; j++) for (let i = 0; i < g.nx; i++) {
    let s = 0;
    for (let q = 0; q < b; q++) for (let p = 0; p < b; p++) s += fineZ[(j * b + q) * fine.nx + i * b + p]!;
    z[j * g.nx + i] = s / (b * b);
  }
  const t = buildTerrain(g, z, id);
  const st = subCellSlopeStats(g, { grid: fine, elevation: fineZ });
  const c = TERRAIN_FEATURE_PARAMS.cliff;
  const wall = new Uint8Array(n);
  const only45 = new Uint8Array(n);
  for (let k = 0; k < n; k++) {
    const sub = st.cliffFraction[k]! >= c.minFraction || st.slopeP90Deg[k]! >= c.p90SlopeDeg;
    const land = t.landform[k] === Landform.Cliff;
    wall[k] = sub || land ? 1 : 0;
    only45[k] = land && !sub ? 1 : 0;
  }
  if (n <= 90000) {
    const app = computeTerrainFeatures({ ...t, ...st }, terrainDerived(t), { grid: fine, elevation: fineZ }).cliff;
    for (let k = 0; k < n; k++) if (app[k] !== wall[k]) throw new Error(`${id}: the wall mask is not the one of the app`);
  }
  let kind: Uint8Array | null = null;
  const cov = canopy ? new Float32Array(n) : null;
  if (canopy) {
    kind = new Uint8Array(n);
    const sl = slopeDegOf(fine, fineZ);
    for (let j = 0; j < g.ny; j++) for (let i = 0; i < g.nx; i++) {
      const k = j * g.nx + i;
      let steep = 0, cover = 0;
      for (let q = 0; q < b; q++) for (let p = 0; p < b; p++) {
        const f = (j * b + q) * fine.nx + i * b + p;
        if (sl[f]! >= M.rock.slopeDeg) steep++;
        cover += canopy[f]!;
      }
      steep /= b * b; cover /= b * b;
      cov![k] = cover;
      if (!wall[k]) continue;
      kind[k] = steep * (1 - cover) >= M.rock.wall ? 1 : cover >= M.forest.cover && t.slopeDeg[k]! <= M.forest.slopeMax && st.cliffFraction[k]! < c.minFraction ? 2 : 3;
    }
  }
  return { id, g, fine, z, slope: t.slopeDeg, wall, kind, only45, cover: cov };
}

export function siteGround(id: string): Ground {
  const s = DEMO_SITES.find((q) => q.id === id)!;
  const png = decode(readFileSync(`public/demo/${id}/dem5m.png`));
  const N = png.width;
  const ch = png.channels;
  const z = new Float32Array(N * N);
  for (let r = 0; r < N; r++) for (let c = 0; c < N; c++) {
    const o = (r * N + c) * ch;
    z[(N - 1 - r) * N + c] = png.data[o]! * 256 + png.data[o + 1]! + png.data[o + 2]! / 256 - 32768;
  }
  const cp = decode(readFileSync(`public/demo/${id}/canopy.png`));
  const C = cp.width;
  const cover = new Float32Array(N * N);
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const row = C - 1 - Math.floor((j * C) / N);
    cover[j * N + i] = cp.data[(row * C + Math.floor((i * C) / N)) * cp.channels + 2]! / 255;
  }
  return ground(id, s.centre, 9000, z, cover);
}

type Manifest = Record<string, { bbox?: [number, number, number, number] }>;

async function regionGround(dir: string, man: Manifest): Promise<Ground> {
  const extent = REGION.tiles * REGION.tileM;
  const fine = makeGridSpec(REGION, extent, M.fine);
  const pr = new LocalProjection(REGION);
  const z = new Float32Array(fine.nx * fine.ny).fill(NaN);
  const per = REGION.tileM / M.fine;
  for (let r = 0; r < REGION.tiles; r++) for (let c = 0; c < REGION.tiles; c++) {
    const name = `dem-region-${c}-${r}.tif`;
    const buf = readFileSync(`${dir}/${name}`);
    const img = await (await fromArrayBuffer(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.length) as ArrayBuffer)).getImage();
    const [ras] = (await img.readRasters()) as unknown as [Float32Array];
    const w = img.getWidth(), h = img.getHeight();
    const [x0, y0, x1, y1] = man[name]!.bbox!;
    for (let j = r * per; j < (r + 1) * per; j++) {
      const v = ((y1 - mercY(pr.toLatLon(0, fine.y0 + j * M.fine).lat)) / (y1 - y0)) * h - 0.5;
      const v0 = Math.floor(v), tv = v - v0;
      for (let i = c * per; i < (c + 1) * per; i++) {
        const u = ((mercX(pr.toLatLon(fine.x0 + i * M.fine, 0).lon) - x0) / (x1 - x0)) * w - 0.5;
        const u0 = Math.floor(u), tu = u - u0;
        const a = ras[v0 * w + u0]!, b = ras[v0 * w + u0 + 1]!, d = ras[(v0 + 1) * w + u0]!, e = ras[(v0 + 1) * w + u0 + 1]!;
        const q = (a * (1 - tu) + b * tu) * (1 - tv) + (d * (1 - tu) + e * tu) * tv;
        if (!(q > -100)) throw new Error(`${name}: no height at ${i},${j}`);
        z[j * fine.nx + i] = q;
      }
    }
  }
  return ground('region', REGION, extent, z, null);
}

// ── Fire data ──────────────────────────────────────────────────────────────────────────────────────────────────

/** Colour of each class in one year's legend: 1 burnt, 0 not burnt, 2 unknown. */
function legendOf(dir: string, year: number): Map<number, number> {
  const all = JSON.parse(readFileSync(`${dir}/fesm-legend.json`, 'utf8')) as { layers: { layerId: number; legend: { label: string; imageData: string }[] }[] };
  const out = new Map<number, number>();
  for (const l of all.layers.find((q) => q.layerId === year - 2015)!.legend) {
    const im = decode(Buffer.from(l.imageData, 'base64'));
    const o = (Math.floor(im.height / 2) * im.width + Math.floor(im.width / 2)) * im.channels;
    let c: number[];
    if (im.palette) c = [...im.palette[im.data[Math.floor(im.height / 2) * im.width + Math.floor(im.width / 2)]!]!];
    else c = [im.data[o]!, im.data[o + 1]!, im.data[o + 2]!];
    const v = /^(low|medium|high|extreme)/i.test(l.label) ? 1 : /^unburnt/i.test(l.label) ? 0 : 2;
    const key = (c[0]! << 16) | (c[1]! << 8) | c[2]!;
    if (!out.has(key) || v === 1) out.set(key, v);
  }
  return out;
}

/** Burnt share of every 30 m cell (NaN where unknown) from one severity picture; (dx, dy) moves the picture, for the check on position. */
export function severity(dir: string, man: Manifest, gr: Ground, tiles: { file: string; i0: number; i1: number; j0: number; j1: number }[], year: number, dx = 0, dy = 0): Float32Array {
  const lg = legendOf(dir, year);
  const { g, fine } = gr;
  const b = M.cell / M.fine;
  const burnt = new Uint8Array(g.nx * g.ny), known = new Uint8Array(g.nx * g.ny);
  const pr = new LocalProjection(g.origin);
  const odd = new Map<number, number>();
  for (const t of tiles) {
    const im = decode(readFileSync(`${dir}/${t.file}`));
    const [x0, y0, x1, y1] = man[t.file]!.bbox!;
    const cols = new Int32Array(fine.nx);
    for (let i = t.i0; i < t.i1; i++) cols[i] = Math.floor(((mercX(pr.toLatLon(fine.x0 + i * M.fine - dx, 0).lon) - x0) / (x1 - x0)) * im.width);
    for (let j = t.j0; j < t.j1; j++) {
      const row = Math.floor(((y1 - mercY(pr.toLatLon(0, fine.y0 + j * M.fine - dy).lat)) / (y1 - y0)) * im.height);
      for (let i = t.i0; i < t.i1; i++) {
        const o = (row * im.width + cols[i]!) * im.channels;
        let v = 0;
        if (im.channels < 4 || im.data[o + 3]! > 0) {
          const key = (im.data[o]! << 16) | (im.data[o + 1]! << 8) | im.data[o + 2]!;
          const q = lg.get(key);
          if (q === undefined) odd.set(key, (odd.get(key) ?? 0) + 1);
          v = q ?? 2;
        }
        const k = Math.floor(j / b) * g.nx + Math.floor(i / b);
        if (v !== 2) known[k]++;
        if (v === 1) burnt[k]++;
      }
    }
  }
  if (odd.size) console.log(`  ${gr.id} ${year}: colours outside the legend: ${[...odd].map(([k, c]) => `${k.toString(16)} x${c}`).slice(0, 6).join(', ')}`);
  return Float32Array.from(burnt, (v, k) => (known[k]! >= 5 ? v / known[k]! : NaN));
}

type Ring = [number, number][];
interface Feature { properties: { OBJECTID: number; FireType: number; FireName: string | null; FireYear: number; Label: string }; geometry: { type: string; coordinates: Ring[] | Ring[][] } | null }

/** Cells whose centre lies inside the polygons (even-odd rule), and whether the outline leaves the grid (or comes within the margin). */
function rasterise(g: GridSpec, fs: Feature[]): { mask: Uint8Array; cells: number; leaves: boolean } {
  const pr = new LocalProjection(g.origin);
  const mask = new Uint8Array(g.nx * g.ny);
  const lim = (g.nx / 2) * g.cellSize - M.insideMarginM;
  let leaves = false;
  for (const f of fs) {
    if (!f.geometry) continue;
    const polys = (f.geometry.type === 'Polygon' ? [f.geometry.coordinates] : f.geometry.coordinates) as Ring[][];
    for (const poly of polys) {
      const cross: number[][] = Array.from({ length: g.ny }, () => []);
      for (const ring of poly) {
        const pts = ring.map(([lon, lat]) => { const [x, y] = pr.toLocal({ lat, lon }); return { x, y }; });
        for (let q = 0; q < pts.length - 1; q++) {
          const a = pts[q]!, b = pts[q + 1]!;
          if (Math.abs(a.x) > lim || Math.abs(a.y) > lim) leaves = true;
          const lo = Math.min(a.y, b.y), hi = Math.max(a.y, b.y);
          const j0 = Math.max(0, Math.ceil((lo - g.y0) / g.cellSize)), j1 = Math.min(g.ny - 1, Math.ceil((hi - g.y0) / g.cellSize) - 1);
          for (let j = j0; j <= j1; j++) {
            const y = g.y0 + j * g.cellSize;
            cross[j]!.push(a.x + ((y - a.y) / (b.y - a.y)) * (b.x - a.x));
          }
        }
      }
      for (let j = 0; j < g.ny; j++) {
        const xs = cross[j]!.sort((p, q) => p - q);
        for (let q = 0; q + 1 < xs.length; q += 2) {
          const i0 = Math.max(0, Math.ceil((xs[q]! - g.x0) / g.cellSize)), i1 = Math.min(g.nx - 1, Math.floor((xs[q + 1]! - g.x0) / g.cellSize));
          for (let i = i0; i <= i1; i++) mask[j * g.nx + i] = 1;
        }
      }
    }
  }
  let cells = 0;
  for (const v of mask) cells += v;
  return { mask, cells, leaves };
}

function fires(file: string): { name: string; year: number; fs: Feature[] }[] {
  const all = (JSON.parse(readFileSync(file, 'utf8')) as { features: Feature[] }).features.filter((f) => f.properties.FireType === 1);
  const by = new Map<string, { name: string; year: number; fs: Feature[] }>();
  for (const f of all) {
    const name = (f.properties.FireName ?? '').trim();
    const key = name && !/^(unknown|unnamed|no name)/i.test(name) ? `${name.toLowerCase()}|${f.properties.FireYear}` : `#${f.properties.OBJECTID}`;
    if (!by.has(key)) by.set(key, { name: name || `#${f.properties.OBJECTID}`, year: f.properties.FireYear, fs: [] });
    by.get(key)!.fs.push(f);
  }
  return [...by.values()];
}

// ── E1: does the ground on a wall burn when everything around it burnt? ──────────────────────────────────────────

/** 1 where the ring around the cell is known, holds enough open ground, and burnt. */
export function surrounded(gr: Ground, b: Float32Array): Uint8Array {
  const { nx, ny } = gr.g;
  const out = new Uint8Array(nx * ny);
  const { outer, inner, minCells, burnt } = M.ring;
  for (let j = outer; j < ny - outer; j++) for (let i = outer; i < nx - outer; i++) {
    let c = 0, s = 0;
    for (let dj = -outer; dj <= outer; dj++) for (let di = -outer; di <= outer; di++) {
      if (Math.abs(di) <= inner && Math.abs(dj) <= inner) continue;
      const k = (j + dj) * nx + i + di;
      if (gr.wall[k] || Number.isNaN(b[k]!)) continue;
      c++; s += b[k]!;
    }
    if (c >= minCells && s / c >= burnt) out[j * nx + i] = 1;
  }
  return out;
}

const mulberry = (a: number) => () => {
  a = (a + 0x6d2b79f5) | 0;
  let t = Math.imul(a ^ (a >>> 15), 1 | a);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const quant = (v: number[], q: number): number => { const s = v.filter(Number.isFinite).sort((a, b) => a - b); return s.length ? s[Math.min(s.length - 1, Math.max(0, Math.round(q * (s.length - 1))))]! : NaN; };

const GROUPS = ['open', 'steep', 'wall', 'rock', 'forest', 'broken', 'only45', 'steep60', 'inner'] as const;
type Group = (typeof GROUPS)[number];

function groupsOf(gr: Ground, k: number): Group[] {
  if (!gr.wall[k]) return gr.slope[k]! >= M.steepControl[0] && gr.slope[k]! < M.steepControl[1] ? ['open', 'steep'] : ['open'];
  const o: Group[] = ['wall', gr.only45[k] ? 'only45' : 'steep60'];
  if (gr.kind) o.push((['rock', 'forest', 'broken'] as const)[gr.kind[k]! - 1]!);
  const nx = gr.g.nx;
  let inner = true;
  for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) if (!gr.wall[k + dj * nx + di]) inner = false;
  if (inner) o.push('inner');
  return o;
}

interface E1 { unit: string; n: Record<Group, number>; share: Record<Group, number>; ratio: Partial<Record<Group, [number, number, number]>> }

function e1(gr: Ground, b: Float32Array, unit: string): E1 {
  const sur = surrounded(gr, b);
  const { nx, ny } = gr.g;
  const bx = Math.ceil(nx / M.blockCells), blocks = bx * Math.ceil(ny / M.blockCells);
  const G = GROUPS.length;
  const sum = new Float64Array(blocks * G), cnt = new Float64Array(blocks * G);
  for (let j = 3; j < ny - 3; j++) for (let i = 3; i < nx - 3; i++) {
    const k = j * nx + i;
    if (!sur[k] || Number.isNaN(b[k]!)) continue;
    const bl = Math.floor(j / M.blockCells) * bx + Math.floor(i / M.blockCells);
    for (const q of groupsOf(gr, k)) { const a = bl * G + GROUPS.indexOf(q); sum[a] += b[k]!; cnt[a]++; }
  }
  const tot = (idx: ArrayLike<number>): { s: Float64Array; c: Float64Array } => {
    const s = new Float64Array(G), c = new Float64Array(G);
    for (let a = 0; a < idx.length; a++) for (let q = 0; q < G; q++) { s[q] += sum[idx[a]! * G + q]!; c[q] += cnt[idx[a]! * G + q]!; }
    return { s, c };
  };
  const all = Array.from({ length: blocks }, (_, q) => q);
  const t = tot(all);
  const rnd = mulberry(1);
  const boots = Array.from({ length: M.reps }, () => tot(all.map(() => Math.floor(rnd() * blocks))));
  const r = (x: { s: Float64Array; c: Float64Array }, q: number): number => (x.s[q]! / x.c[q]!) / (x.s[0]! / x.c[0]!);
  const out: E1 = { unit, n: {} as E1['n'], share: {} as E1['share'], ratio: {} };
  GROUPS.forEach((q, a) => {
    out.n[q] = t.c[a]!;
    out.share[q] = t.s[a]! / t.c[a]!;
    if (a && t.c[a]! >= M.minCells) { const v = boots.map((x) => r(x, a)); out.ratio[q] = [r(t, a), quant(v, 0.025), quant(v, 0.975)]; }
  });
  return out;
}

// ── E2: does the fire end at a wall more often than on other steep ground? ───────────────────────────────────────

interface Pair { a: number; b: number; type: 'control' | 'open' | 'closed'; way: number; kinds: string }

/** Shortest way over open ground from a to b (m), 8 directions, or Infinity above the limit. */
function wayRound(gr: Ground, a: number, b: number, dist: Float32Array): number {
  const { nx, ny } = gr.g;
  const seen: number[] = [a];
  dist[a] = 0;
  // Buckets of 10 m: exact enough here, and simple.
  const buckets: number[][] = [];
  const put = (d: number, k: number): void => { (buckets[Math.floor(d / 10)] ??= []).push(k); };
  put(0, a);
  let res = Infinity;
  for (let q = 0; q <= M.pair.maxWayM / 10 && res === Infinity; q++) {
    const bu = buckets[q];
    if (!bu) continue;
    for (let e = 0; e < bu.length; e++) {
      const k = bu[e]!;
      if (Math.floor(dist[k]! / 10) !== q) continue;
      if (k === b) { res = dist[k]!; break; }
      const i = k % nx, j = (k - i) / nx;
      for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) {
        if (!di && !dj) continue;
        const ii = i + di, jj = j + dj;
        if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
        const m = jj * nx + ii;
        if (gr.wall[m]) continue;
        const d = dist[k]! + M.cell * Math.hypot(di, dj);
        if (d < dist[m]! && d <= M.pair.maxWayM) { if (dist[m] === Infinity) seen.push(m); dist[m] = d; put(d, m); }
      }
    }
  }
  for (const k of seen) dist[k] = Infinity;
  return res;
}

function pairsOf(gr: Ground): Pair[] {
  const { nx, ny } = gr.g;
  const zs = boxBlur(gr.g, gr.z, 2);
  const L = M.pair.lengthM / M.cell;
  const out: Pair[] = [];
  const dist = new Float32Array(nx * ny).fill(Infinity);
  const m = L + 2;
  const clear = (k: number): boolean => { for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) if (gr.wall[k + dj * nx + di]) return false; return true; };
  for (let j = m; j < ny - m; j += M.pair.everyCells) for (let i = m; i < nx - m; i += M.pair.everyCells) {
    const k = j * nx + i;
    // The pair is centred on the cell and points straight up the slope.
    const gx = zs[k + 1]! - zs[k - 1]!, gy = zs[k + nx]! - zs[k - nx]!;
    const len = Math.hypot(gx, gy);
    if (!(len > 0)) continue;
    const ux = gx / len, uy = gy / len;
    const at = (d: number): number => Math.round(j + uy * d) * nx + Math.round(i + ux * d);
    const a = at(-L / 2), b = at(L / 2);
    if (gr.z[b]! - gr.z[a]! < Math.tan(M.pair.minAngleDeg * RAD) * M.pair.lengthM) continue;
    if (!clear(a) || !clear(b)) continue;
    const on = new Set<number>();
    for (let d = -L / 2; d <= L / 2; d += 1 / 3) { const c = at(d); if (gr.wall[c]) on.add(c); }
    if (!on.size) { out.push({ a, b, type: 'control', way: 0, kinds: '' }); continue; }
    const way = wayRound(gr, a, b, dist);
    const ks = new Set([...on].map((c) => (gr.kind ? (gr.kind[c] === 1 ? 'rock' : gr.kind[c] === 2 ? 'forest' : 'broken') : gr.only45[c] ? 'only45' : 'steep60')));
    // The hardest ground on the line names the pair.
    const kinds = ks.has('rock') ? 'rock' : ks.has('broken') ? 'broken' : ks.has('forest') ? 'forest' : ks.has('steep60') ? 'steep60' : 'only45';
    out.push({ a, b, type: way > M.pair.wayRoundM ? 'closed' : 'open', way, kinds });
  }
  return out;
}

const PATCH = (b: Float32Array, k: number, nx: number): number => {
  let s = 0, c = 0;
  for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) { const v = b[k + dj * nx + di]!; if (!Number.isNaN(v)) { s += v; c++; } }
  return c >= 5 ? s / c : NaN;
};
/** Counts per pair class: below burnt, above burnt, both, either. */
type Tally = Record<string, [number, number, number, number]>;
function tally(gr: Ground, pairs: Pair[], b: Float32Array): Tally {
  const o: Tally = {};
  for (const p of pairs) {
    const lo = PATCH(b, p.a, gr.g.nx), hi = PATCH(b, p.b, gr.g.nx);
    if (Number.isNaN(lo) || Number.isNaN(hi)) continue;
    const x = lo >= M.cellBurnt, y = hi >= M.cellBurnt;
    if (!x && !y) continue;
    const names = p.type === 'control' ? ['control'] : [p.type, `${p.type}:${p.kinds}`, ...(p.type === 'closed' && p.way === Infinity ? ['far'] : [])];
    for (const q of names) { const t = (o[q] ??= [0, 0, 0, 0]); if (x) t[0]++; if (y) t[1]++; if (x && y) t[2]++; t[3]++; }
  }
  return o;
}
const addT = (ts: Tally[]): Tally => { const o: Tally = {}; for (const t of ts) for (const [k, v] of Object.entries(t)) { const q = (o[k] ??= [0, 0, 0, 0]); for (let a = 0; a < 4; a++) q[a] += v[a]!; } return o; };
const stop = (t: Tally, q: string, side: 0 | 1): number => { const v = t[q]; return v && v[side] ? 1 - v[2] / v[side]! : NaN; };

function e2(ts: Tally[]): Record<string, unknown> {
  const sum = addT(ts);
  const rnd = mulberry(2);
  const boots = Array.from({ length: M.reps }, () => addT(ts.map(() => ts[Math.floor(rnd() * ts.length)]!)));
  const out: Record<string, unknown> = {};
  for (const q of Object.keys(sum).sort()) {
    const v = sum[q]!;
    const rr = (t: Tally, s: 0 | 1): number => stop(t, q, s) / stop(t, 'control', s);
    const ci = (f: (t: Tally) => number): number[] => { const w = boots.map(f); return [f(sum), quant(w, 0.025), quant(w, 0.975)].map((x) => +x.toFixed(3)); };
    out[q] = { either: v[3], both: v[2], bothShare: +(v[2] / v[3]!).toFixed(3), belowBurnt: v[0], aboveBurnt: v[1], stopsGoingUp: ci((t) => stop(t, q, 0)), stopsGoingDown: ci((t) => stop(t, q, 1)), ...(q === 'control' ? {} : { ratioUp: ci((t) => rr(t, 0)), ratioDown: ci((t) => rr(t, 1)) }) };
  }
  return { units: ts.length, ...out };
}

// ── E3: burnt ground that joins the rest of its fire only across a wall ──────────────────────────────────────────

function parts(gr: Ground, mask: Uint8Array): number[] {
  const { nx, ny } = gr.g;
  const seen = new Uint8Array(nx * ny);
  const out: number[] = [];
  for (let s = 0; s < mask.length; s++) {
    if (!mask[s] || gr.wall[s] || seen[s]) continue;
    const st = [s];
    seen[s] = 1;
    let c = 0;
    while (st.length) {
      const k = st.pop()!;
      c++;
      const i = k % nx, j = (k - i) / nx;
      for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) {
        const ii = i + di, jj = j + dj;
        if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
        const m = jj * nx + ii;
        if (mask[m] && !gr.wall[m] && !seen[m]) { seen[m] = 1; st.push(m); }
      }
    }
    out.push(c);
  }
  return out.sort((a, b) => b - a);
}

// ── Run ────────────────────────────────────────────────────────────────────────────────────────────────────────

export default async function main(dir: string, mode: string, outFile?: string): Promise<void> {
  const man = JSON.parse(readFileSync(`${dir}/manifest.json`, 'utf8')) as Manifest;
  const sites = DEMO_SITES.map((s) => siteGround(s.id));
  // The region is optional, so that the sites can be done while its heights are still being fetched.
  const region = man['dem-region-4-4.tif'] ? await regionGround(dir, man) : null;
  const places = region ? [...sites, region] : sites;
  const pairs = new Map(places.map((g) => [g.id, pairsOf(g)]));
  const groundOut = places.map((gr) => {
    let w = 0, o45 = 0;
    const kinds = [0, 0, 0, 0];
    for (let k = 0; k < gr.wall.length; k++) { w += gr.wall[k]!; o45 += gr.only45[k]!; if (gr.kind) kinds[gr.kind[k]!]++; }
    const p = pairs.get(gr.id)!;
    return { id: gr.id, cells: gr.wall.length, walls: w, only45: o45, rock: kinds[1], forest: kinds[2], broken: kinds[3], pairsControl: p.filter((q) => q.type === 'control').length, pairsOpen: p.filter((q) => q.type === 'open').length, pairsClosed: p.filter((q) => q.type === 'closed').length, pairsFar: p.filter((q) => q.type === 'closed' && q.way === Infinity).length };
  });
  console.table(groundOut);
  if (mode === 'ground') {
    // The same 9 km in the region and in the bundled site: is the region's coarser height data good enough?
    const kat = sites.find((s) => s.id === 'katoomba')!;
    let in6 = 0;
    for (let j = 50; j < 250; j++) for (let i = 50; i < 250; i++) in6 += kat.wall[j * 300 + i]!;
    if (!region) return console.log(`katoomba: ${in6} walls in the middle 6 km (the first study counted 1,811); region not fetched yet`);
    const pr = new LocalProjection(REGION);
    const [cx, cy] = pr.toLocal(DEMO_SITES.find((s) => s.id === 'katoomba')!.centre);
    let r9 = 0;
    for (let k = 0; k < region.wall.length; k++) { const i = k % region.g.nx, j = (k - i) / region.g.nx; if (region.wall[k] && Math.abs(region.g.x0 + i * 30 - cx) < 4500 && Math.abs(region.g.y0 + j * 30 - cy) < 4500) r9++; }
    console.log(`katoomba: ${in6} walls in the middle 6 km (the first study counted 1,811); ${kat.wall.reduce((a, b) => a + b, 0)} in 9 km from the bundled heights, ${r9} from the region's heights`);
    return;
  }

  const e1s: E1[] = [], shifted: Record<string, unknown>[] = [];
  const t2: { unit: string; t: Tally }[] = [];
  const openShare = (gr: Ground, b: Float32Array): number => { let s = 0, c = 0; for (let k = 0; k < b.length; k++) if (!gr.wall[k] && !Number.isNaN(b[k]!)) { s += b[k]!; c++; } return s / c; };
  const units: { gr: Ground; year: number; tiles: Parameters<typeof severity>[3] }[] = [];
  for (const gr of sites) for (let y = 2016; y <= 2025; y++) units.push({ gr, year: y, tiles: [{ file: `fesm-${gr.id}-${y}.png`, i0: 0, i1: 900, j0: 0, j1: 900 }] });
  const rt: Parameters<typeof severity>[3] = [];
  for (let r = 0; r < 5; r++) for (let c = 0; c < 5; c++) rt.push({ file: `fesm-region-${c}-${r}-2019.png`, i0: c * 900, i1: (c + 1) * 900, j0: r * 900, j1: (r + 1) * 900 });
  if (region) units.push({ gr: region, year: 2019, tiles: rt });
  const seenShare: Record<string, number> = {};
  for (const u of units) {
    const b = severity(dir, man, u.gr, u.tiles, u.year);
    const sh = openShare(u.gr, b);
    const unit = `${u.gr.id} ${u.year}-${String(u.year + 1).slice(2)}`;
    seenShare[unit] = +sh.toFixed(4);
    if (sh >= M.unitShare[0]) {
      const e = e1(u.gr, b, unit);
      if (e.n.wall >= M.minCells) {
        e1s.push(e);
        for (const [dx, dy] of [[30, 0], [-30, 0], [0, 30], [0, -30]] as const) { const m = e1(u.gr, severity(dir, man, u.gr, u.tiles, u.year, dx, dy), unit); shifted.push({ unit, dx, dy, wall: m.ratio.wall?.[0], rock: m.ratio.rock?.[0], forest: m.ratio.forest?.[0], broken: m.ratio.broken?.[0], only45: m.ratio.only45?.[0] }); }
      }
      if (sh > M.unitShare[1]) continue;
      // The region counts as 25 units of 9 km, the size of a site.
      const byTile = new Map<number, Pair[]>();
      for (const p of pairs.get(u.gr.id)!) { const i = p.a % u.gr.g.nx, j = (p.a - i) / u.gr.g.nx, q = Math.floor(j / 300) * 5 + Math.floor(i / 300); if (!byTile.has(q)) byTile.set(q, []); byTile.get(q)!.push(p); }
      for (const [q, ps] of byTile) t2.push({ unit: byTile.size > 1 ? `${unit} tile ${q}` : unit, t: tally(u.gr, ps, b) });
    }
  }

  // Outlines of past fires.
  const cellHa = (M.cell * M.cell) / 1e4;
  const outlines: { unit: string; t: Tally; ha: number }[] = [];
  const e3: Record<string, unknown>[] = [];
  const oneFire = (gr: Ground, file: string, whole: boolean): void => {
    for (const f of fires(file)) {
      const { mask, cells, leaves } = rasterise(gr.g, f.fs);
      const ha = cells * cellHa;
      if (ha < M.outlineMinHa) continue;
      outlines.push({ unit: `${gr.id}: ${f.name} ${f.year}`, t: tally(gr, pairs.get(gr.id)!, Float32Array.from(mask)), ha });
      if (!whole || leaves) continue;
      let wallIn = 0;
      for (let k = 0; k < mask.length; k++) if (mask[k] && gr.wall[k]) wallIn++;
      const ps = parts(gr, mask).map((c) => c * cellHa);
      const cut = ps.slice(1).filter((h) => h >= M.partMinHa);
      e3.push({ fire: f.name, year: f.year, ha: Math.round(ha), wallCells: wallIn, partsBeyondWall: cut.length, haBeyondWall: Math.round(cut.reduce((a, b) => a + b, 0)) });
    }
  };
  if (region) oneFire(region, `${dir}/history-region.geojson`, true);
  for (const gr of sites) if (!['katoomba', 'grose', 'tomah'].includes(gr.id)) oneFire(gr, `public/demo/${gr.id}/fire-history.geojson`, false);

  const res = {
    method: M, ground: groundOut, burntShareOfOpenGround: seenShare, e1: e1s, e1Shifted: shifted,
    e2Severity: { perUnit: t2, sites: e2(t2.filter((u) => !u.unit.startsWith('region')).map((u) => u.t)), region: e2(t2.filter((u) => u.unit.startsWith('region')).map((u) => u.t)) },
    e2Outlines: { fires: outlines.length, region: e2(outlines.filter((u) => u.unit.startsWith('region')).map((u) => u.t)), otherSites: e2(outlines.filter((u) => !u.unit.startsWith('region')).map((u) => u.t)) },
    e3,
  };
  writeFileSync(outFile!, `${JSON.stringify(res, (_k, v) => (typeof v === 'number' && !Number.isInteger(v) ? +v.toFixed(4) : v), 1)}\n`);
  console.log(`written: ${outFile}`);
}
