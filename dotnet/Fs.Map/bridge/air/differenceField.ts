/**
 * The map of the difference of two runs as one raster for the ground: colours for a difference, patterns for ground that
 * burnt in one run only. Pure. The numbers come from C# (Fs.App/Analysis/RunComparison.cs); nothing is calculated here.
 */
import type { GridSpec } from '../../../../src/core/grid';
import type { OverlayField } from '../../../../src/render/fields';
import type { OverlayScale } from '../../../../src/render/legends';
import { hexToRgb, type Rgb } from '../../../../src/render/palette';
import { BOTH, DIFFERENCE, ONLY, diverging } from './airColours';

/** What the map shows. */
export type DifferenceKind = 'arrival' | 'burnt' | 'wind';

/** The verdict of a cell, the numbers of CellVerdict in C#. */
export const VERDICT = { unburnt: 0, both: 1, onlyA: 2, onlyB: 3, outside: 4 } as const;

export interface DifferenceMap {
  grid: GridSpec;
  kind: DifferenceKind;
  /** Per cell, see VERDICT. Left out for the wind. */
  verdict?: Uint8Array;
  /** Per cell in the unit of the key; NaN where there is no number. */
  values: Float32Array;
  /** The difference at which the last colour of the key is reached. */
  full: number;
}

/** Each cell is drawn as FINE x FINE points, so that a pattern fits in it. */
const FINE = 3;
/** Period of the patterns in points: more than one cell, so that they are seen from far away. */
const PERIOD = 6;
const STEPS = 200;
const CODE = { light: 201, dark: 202, both: 203, none: 204 } as const;
const NO_DATA = -1e30;

/** Light with dark stripes for run A, dark with light dots for run B. */
export function patternCode(verdict: number, i: number, j: number): number {
  if (verdict === VERDICT.onlyA) return (i + j) % PERIOD < 2 ? CODE.dark : CODE.light;
  return i % PERIOD < 2 && j % PERIOD < 2 ? CODE.light : CODE.dark;
}

export function differenceField(m: DifferenceMap): OverlayField {
  const g = m.grid;
  const nx = g.nx * FINE;
  const ny = g.ny * FINE;
  const cell = g.cellSize / FINE;
  const values = new Float32Array(nx * ny);
  for (let j = 0; j < ny; j++) {
    for (let i = 0; i < nx; i++) {
      const c = ((j / FINE) | 0) * g.nx + ((i / FINE) | 0);
      const verdict = m.verdict ? m.verdict[c]! : VERDICT.both;
      const d = m.values[c]!;
      let code = NO_DATA;
      if (verdict === VERDICT.onlyA || verdict === VERDICT.onlyB) code = patternCode(verdict, i, j);
      else if (verdict === VERDICT.both && m.kind === 'burnt') code = CODE.both;
      else if (verdict === VERDICT.both && Number.isFinite(d)) code = Math.round((Math.max(-1, Math.min(1, d / m.full)) + 1) * 0.5 * STEPS);
      values[j * nx + i] = code;
    }
  }
  const x0 = g.x0 - g.cellSize / 2 + cell / 2;
  const y0 = g.y0 - g.cellSize / 2 + cell / 2;
  return { grid: { ...g, nx, ny, cellSize: cell, x0, y0 }, values, categorical: true };
}

/** The colours by code. Arrival: earlier in run B is blue. Wind: stronger in run B is blue. */
export function differenceScale(kind: DifferenceKind): OverlayScale {
  const lut = new Uint8Array(256 * 4);
  const put = (at: number, c: Rgb): void => {
    for (let k = 0; k < 3; k++) lut[at * 4 + k] = Math.round(c[k]! * 255);
    lut[at * 4 + 3] = 255;
  };
  for (let s = 0; s <= STEPS; s++) {
    const p = (s / STEPS) * 2 - 1;
    put(s, diverging(DIFFERENCE, kind === 'wind' ? -p : p));
  }
  put(CODE.light, hexToRgb(ONLY.light));
  put(CODE.dark, hexToRgb(ONLY.dark));
  put(CODE.both, hexToRgb(BOTH));
  return { mode: 'categorical', lo: 0, hi: 255, log: false, lut, noData: [0, 0, 0, 0] };
}
