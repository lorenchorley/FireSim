/** Air made for the tests: any wind over any ground, in both layouts of the engine. */
import type { AtmosphereView } from '../../../../src/core/types';

export type WindOf = (x: number, y: number, z: number) => [number, number, number];

export interface AirSpec {
  wind: WindOf;
  /** Ground above the lowest ground (m). */
  ground?: (x: number, y: number) => number;
  smoke?: (x: number, y: number, z: number) => number;
  layout?: 'flat' | 'terrain-following';
  nx?: number;
  nz?: number;
  time?: number;
}

const CELL = 100;
export const BASE = 500;
const TOP = 3000;

export function makeAir(s: AirSpec): AtmosphereView {
  const nx = s.nx ?? 11;
  const nz = s.nz ?? 12;
  const x0 = (-(nx - 1) / 2) * CELL;
  const n = nx * nx;
  const levels = Float32Array.from({ length: nz }, (_, l) => 15 + 30 * l + 5 * l * l);
  const a: AtmosphereView = {
    grid: { nx, ny: nx, cellSize: CELL, x0, y0: x0, origin: { lat: -33, lon: 150 } },
    nz, levels, terrainHeight: new Float32Array(n), layout: s.layout ?? 'terrain-following', kind: 'prognostic', topM: TOP, baseM: BASE, time: s.time ?? 0,
    surfaceU: new Float32Array(n), surfaceV: new Float32Array(n),
    u: new Float32Array(n * nz), v: new Float32Array(n * nz), w: new Float32Array(n * nz), thetaAnomaly: new Float32Array(n * nz), smoke: new Float32Array(s.smoke ? n * nz : 0),
  };
  for (let c = 0; c < n; c++) {
    const x = x0 + (c % nx) * CELL;
    const y = x0 + Math.floor(c / nx) * CELL;
    const h = s.ground?.(x, y) ?? 0;
    a.terrainHeight[c] = h;
    for (let l = 0; l < nz; l++) {
      const z = BASE + (a.layout === 'flat' ? levels[l]! : h + levels[l]! * (1 - h / TOP));
      const [u, v, w] = s.wind(x, y, z);
      const k = l * n + c;
      a.u[k] = u;
      a.v[k] = v;
      a.w[k] = w;
      if (s.smoke) a.smoke[k] = s.smoke(x, y, z);
    }
  }
  return a;
}
