/**
 * Which way the flames lean at each place, for J4 [two fronts meet] and J2 [fire in a gully]. Without them all flames lean with
 * the mean wind, as today. Only simulated values go in: the wind near the ground, which the fire itself changes in the standard
 * and high detail, and how far the model holds the flame to the slope (its layer `attach`).
 * Its layer `trench` is not used: that one only says what shape the ground has, not that the fire does anything there.
 * Pure: no drawing, no write to the simulation's result.
 */
import type { FireField } from '../../../../../src/core/types';

/** Today's rule (src/render/fireLayer.ts, setLean): metres downwind for each metre of height. */
export function leanOf(u: number, v: number): [number, number] {
  const s = Math.hypot(u, v);
  const k = Math.min(0.9, s / 14) / Math.max(s, 1e-6);
  return [u * k, v * k];
}

/** A flame that the model holds fully to the slope leans this much further up the slope (metres for each metre of height): decoration. */
export const HELD = 1.1;

export interface LeanAsk {
  /** Flames lean with the wind of their own place (J4), or with the mean wind. */
  local: boolean;
  /** Flames that the model holds to the slope lean up it (J2). */
  gully: boolean;
}

export interface LeanField {
  width: number;
  height: number;
  /** East and north for each cell. */
  data: Float32Array<ArrayBuffer>;
  /** The longest of them. */
  most: number;
}

/** `place`: west edge, south edge, width, height (m) of the flame pictures; one value for each cell of the fire grid in it. */
export function leanField(
  fire: FireField, layers: Record<string, Float32Array> | undefined, place: readonly [number, number, number, number], ask: LeanAsk,
  mean: readonly [number, number], windAt: (x: number, y: number, out: number[]) => void, heightAt: (x: number, y: number) => number,
): LeanField {
  const g = fire.grid;
  const h = g.cellSize;
  const width = Math.round(place[2] / h);
  const height = Math.round(place[3] / h);
  const data = new Float32Array(width * height * 2);
  const i0 = Math.round((place[0] - g.x0) / h + 0.5);
  const j0 = Math.round((place[1] - g.y0) / h + 0.5);
  const wind = [mean[0], mean[1]];
  let most = 0;
  for (let j = 0; j < height; j++) {
    for (let i = 0; i < width; i++) {
      const x = place[0] + (i + 0.5) * h;
      const y = place[1] + (j + 0.5) * h;
      if (ask.local) windAt(x, y, wind);
      let [lx, ly] = leanOf(wind[0]!, wind[1]!);
      const a = i + i0;
      const b = j + j0;
      if (ask.gully && a >= 0 && b >= 0 && a < g.nx && b < g.ny) {
        const k = b * g.nx + a;
        const held = Math.min(1, layers?.attach?.[k] ?? 0);
        if (held > 0) {
          const ex = (heightAt(x + h, y) - heightAt(x - h, y)) / (2 * h);
          const ey = (heightAt(x, y + h) - heightAt(x, y - h)) / (2 * h);
          const steep = Math.hypot(ex, ey);
          if (steep > 0.05) {
            lx += (HELD * held * ex) / steep;
            ly += (HELD * held * ey) / steep;
          }
        }
      }
      data[(j * width + i) * 2] = lx;
      data[(j * width + i) * 2 + 1] = ly;
      most = Math.max(most, Math.hypot(lx, ly));
    }
  }
  return { width, height, data, most };
}
