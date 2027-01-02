/**
 * For each place the height above sea level from which the sun is seen over the land (H8 [sunbeams through smoke]): below it lies the
 * shadow of a ridge or a cliff. One sweep over the ground, away from the sun. Pure: no drawing.
 */
import type { HeightField } from '../../../../../src/render/heightfield';

export interface SunTop {
  data: Float32Array<ArrayBuffer>;
  nx: number;
  ny: number;
  /** West edge, south edge, width, height (m), as uGroundPlace. */
  place: [number, number, number, number];
}

/** The picture is never finer than this: smoke has no sharper shadow. */
const WIDEST = 256;
/** A sun lower than this (about 1.5 degrees) would throw shadows without end. */
const LOWEST = 0.026;

export function sunTop(hf: Pick<HeightField, 'grid' | 'elevation'>, toSun: readonly [number, number, number]): SunTop {
  const g = hf.grid;
  const every = Math.max(1, Math.ceil(Math.max(g.nx, g.ny) / WIDEST));
  const nx = Math.ceil(g.nx / every);
  const ny = Math.ceil(g.ny / every);
  const cell = g.cellSize * every;
  const data = new Float32Array(nx * ny);
  const flat = Math.hypot(toSun[0], toSun[1]);
  // One step towards the sun: a whole cell along the longer axis, a part of one along the other.
  const long = Math.max(Math.abs(toSun[0]), Math.abs(toSun[1])) || 1;
  const sx = toSun[0] / long;
  const sy = toSun[1] / long;
  const fall = (Math.hypot(sx, sy) * cell * Math.max(LOWEST, toSun[2])) / Math.max(flat, 1e-3);
  const alongX = Math.abs(sx) >= Math.abs(sy);
  const [outer, inner] = alongX ? [nx, ny] : [ny, nx];
  const forward = (alongX ? sx : sy) < 0;
  const side = alongX ? sy : sx;
  const index = (o: number, i: number): number => (alongX ? i * nx + o : o * nx + i);
  for (let n = 0; n < outer; n++) {
    // The side of the sun first: its rows throw their shadow on the next ones.
    const o = forward ? n : outer - 1 - n;
    const before = forward ? o - 1 : o + 1;
    for (let i = 0; i < inner; i++) {
      const x = alongX ? o : i;
      const y = alongX ? i : o;
      let top = hf.elevation[Math.min(g.ny - 1, y * every) * g.nx + Math.min(g.nx - 1, x * every)]!;
      if (n > 0) {
        const at = i + side;
        if (at >= 0 && at <= inner - 1) {
          const a = Math.min(inner - 1, Math.floor(at));
          const b = Math.min(inner - 1, a + 1);
          const t = at - a;
          top = Math.max(top, data[index(before, a)]! * (1 - t) + data[index(before, b)]! * t - fall);
        }
      }
      data[index(o, i)] = top;
    }
  }
  return { data, nx, ny, place: [g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, nx * cell, ny * cell] };
}
