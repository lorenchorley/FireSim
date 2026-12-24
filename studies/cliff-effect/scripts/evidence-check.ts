/**
 * A check made AFTER the first results of evidence.ts, and because of them: E1 said that bare rock burns like forest, which cannot be.
 * Question: can the severity map show a small patch that did not burn at all?
 *   node studies/cliff-effect/scripts/launch.mjs evidence-check.ts <data folder> <out.json>
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { decode } from 'fast-png';
import { LocalProjection } from '../../../src/core/geo';
import { M, mercX, mercY, severity, siteGround, surrounded } from './evidence';

const SITES = ['katoomba', 'grose', 'tomah', 'kanangra', 'gospers', 'budawangs'];

export default async function main(dir: string, out: string): Promise<void> {
  const man = JSON.parse(readFileSync(`${dir}/manifest.json`, 'utf8'));
  const legend = (JSON.parse(readFileSync(`${dir}/fesm-legend.json`, 'utf8')).layers as { layerId: number; legend: { label: string; imageData: string }[] }[]).find((l) => l.layerId === 4)!.legend;
  const names = new Map<number, string>();
  for (const l of legend) { const im = decode(Buffer.from(l.imageData, 'base64')); const o = (10 * im.width + 10) * im.channels; const c = im.palette ? im.palette[im.data[10 * im.width + 10]!]! : [im.data[o]!, im.data[o + 1]!, im.data[o + 2]!]; names.set((c[0]! << 16) | (c[1]! << 8) | c[2]!, l.label.split(/[ -]/)[0]!); }
  const res: Record<string, unknown> = {};
  for (const id of SITES) {
    const gr = siteGround(id);
    const { nx, ny } = gr.g;
    const file = `fesm-${id}-2019.png`;
    const b = severity(dir, man, gr, [{ file, i0: 0, i1: 900, j0: 0, j1: 900 }], 2019);
    const sur = surrounded(gr, b);
    const im = decode(readFileSync(`${dir}/${file}`));
    const [x0, y0, x1, y1] = man[file].bbox;
    const pr = new LocalProjection(gr.g.origin);
    const cls = (x: number, y: number): string => {
      const p = pr.toLatLon(x, y);
      const o = (Math.floor(((y1 - mercY(p.lat)) / (y1 - y0)) * im.height) * im.width + Math.floor(((mercX(p.lon) - x0) / (x1 - x0)) * im.width)) * im.channels;
      return im.data[o + 3] === 0 ? 'outside' : (names.get((im.data[o]! << 16) | (im.data[o + 1]! << 8) | im.data[o + 2]!) ?? '?');
    };
    const kindOf = (k: number): string => (gr.wall[k] ? ['', 'rock', 'forest', gr.cover![k]! >= M.forest.cover ? 'broken, covered' : 'broken, open'][gr.kind![k]!]! : gr.slope[k]! < 45 && gr.slope[k]! >= 30 ? 'steep' : 'gentle');
    // 1. Severity class of the 10 m pixels, by kind, on surrounded cells. 2. Burnt share by the burnt share of the ring.
    const hist: Record<string, Record<string, number>> = {}, ring: Record<string, Record<string, [number, number]>> = {};
    for (let j = 3; j < ny - 3; j++) for (let i = 3; i < nx - 3; i++) {
      const k = j * nx + i, kd = kindOf(k);
      if (sur[k]) { const h = (hist[kd] ??= {}); for (let q = -1; q <= 1; q++) for (let p = -1; p <= 1; p++) { const c = cls(gr.g.x0 + i * 30 + p * 10, gr.g.y0 + j * 30 + q * 10); h[c] = (h[c] ?? 0) + 1; } }
      let s = 0, c = 0;
      for (let dj = -3; dj <= 3; dj++) for (let di = -3; di <= 3; di++) { if (Math.abs(di) <= 1 && Math.abs(dj) <= 1) continue; const m = k + dj * nx + di; if (!gr.wall[m] && !Number.isNaN(b[m]!)) { s += b[m]!; c++; } }
      if (c < M.ring.minCells || Number.isNaN(b[k]!)) continue;
      const v = s / c;
      const bin = v < 0.1 ? '0-0.1' : v < 0.3 ? '0.1-0.3' : v < 0.5 ? '0.3-0.5' : v < 0.7 ? '0.5-0.7' : v < 0.9 ? '0.7-0.9' : '0.9-1';
      const t = ((ring[kd] ??= {})[bin] ??= [0, 0]); t[0] += b[k]!; t[1]++;
    }
    // 3. Things that cannot burn: sealed main roads, at the pixel under the centre line, inside surrounded cells.
    const ctx = JSON.parse(readFileSync(`public/demo/${id}/context.json`, 'utf8')) as { roads: { c: string; s: number; p: number[] }[] };
    const road: Record<string, number> = {};
    for (const r of ctx.roads) {
      if (!r.s || !['primary', 'arterial'].includes(r.c)) continue;
      let lon = r.p[0]! / 1e5, lat = r.p[1]! / 1e5;
      for (let q = 2; q < r.p.length; q += 2) {
        const [ax, ay] = pr.toLocal({ lat, lon });
        lon += r.p[q]! / 1e5; lat += r.p[q + 1]! / 1e5;
        const [bx, by] = pr.toLocal({ lat, lon });
        const n = Math.max(1, Math.floor(Math.hypot(bx - ax, by - ay) / 10));
        for (let a = 0; a < n; a++) {
          const x = ax + ((bx - ax) * a) / n, y = ay + ((by - ay) * a) / n;
          const i = Math.round((x - gr.g.x0) / 30), j = Math.round((y - gr.g.y0) / 30);
          if (i < 3 || j < 3 || i >= nx - 3 || j >= ny - 3 || !sur[j * nx + i]) continue;
          const c = cls(x, y); road[c] = (road[c] ?? 0) + 1;
        }
      }
    }
    // 3b. The same count for the ground that is closest in kind: not a wall, 30 to 45 degrees, canopy cover 0.7 or more.
    let covN = 0, covLow = 0;
    for (let k = 0; k < nx * ny; k++) if (sur[k] && !gr.wall[k] && gr.slope[k]! >= 30 && gr.cover![k]! >= M.forest.cover) { covN++; if (b[k]! < 0.5) covLow++; }
    // 4. Size of the unburnt patches that lie wholly inside the burnt area (10 m pixels, 4 directions).
    const N = 900, un = new Uint8Array(N * N);
    for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) un[j * N + i] = ['Low', 'Medium', 'High', 'Extreme'].includes(cls(gr.fine.x0 + i * 10, gr.fine.y0 + j * 10)) ? 0 : 1;
    const sizes: Record<string, number> = { '1-3': 0, '4-9': 0, '10-36': 0, '37-100': 0, '101-1000': 0 };
    for (let s = 0; s < N * N; s++) {
      if (un[s] !== 1) continue;
      const st = [s]; un[s] = 2; let c = 0, edge = false;
      while (st.length) { const k = st.pop()!; c++; const i = k % N, j = (k - i) / N; if (i === 0 || j === 0 || i === N - 1 || j === N - 1) { edge = true; } for (const [di, dj] of [[1, 0], [-1, 0], [0, 1], [0, -1]] as const) { const p = i + di, q = j + dj; if (p < 0 || q < 0 || p >= N || q >= N) continue; if (un[q * N + p] === 1) { un[q * N + p] = 2; st.push(q * N + p); } } }
      if (edge) continue;
      const b2 = c <= 3 ? '1-3' : c <= 9 ? '4-9' : c <= 36 ? '10-36' : c <= 100 ? '37-100' : '101-1000';
      sizes[b2]!++;
    }
    const pct = (h: Record<string, number>): Record<string, number> => { const t = Object.values(h).reduce((a, c) => a + c, 0); return { ...Object.fromEntries(Object.entries(h).map(([q, c]) => [q, +((100 * c) / t).toFixed(1)])), pixels: t }; };
    res[id] = { severityPercent: Object.fromEntries(Object.entries(hist).map(([q, h]) => [q, pct(h)])), burntShareByRing: Object.fromEntries(Object.entries(ring).map(([q, h]) => [q, Object.fromEntries(Object.entries(h).sort().map(([a, [s, c]]) => [a, [+(s / c).toFixed(3), c]]))])), coveredSteepOpenGround: { cells: covN, notBurnt: covLow }, mainRoadPercent: Object.keys(road).length ? pct(road) : null, unburntPatchesPixels: sizes };
  }
  writeFileSync(out, `${JSON.stringify(res, null, 1)}\n`);
  console.log(JSON.stringify(res));
}
