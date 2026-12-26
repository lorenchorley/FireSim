/**
 * The flames of the fire as a few lamps (G5): straight pieces of the front that shine as a flame does. A flame full of soot gives
 * light like a hot surface, so what a lamp gives is the area of its flames: simulated flame height times length of the front.
 * Pure: reads the fire, writes nothing to it.
 */
import type { FireField } from '../../../../../src/core/types';
import { flameLife, hasFlame } from '../volume/flameField';

/** The most lamps at one time: the light of each one is worked out for every place of the light picture. */
export const MOST_LAMPS = 80;

export interface Lamp {
  /** Both ends of the piece of front: metres east and north. */
  ax: number;
  ay: number;
  bx: number;
  by: number;
  /** Mean flame height (m). */
  tall: number;
  /** Area of its flames, seen from the side (m2). */
  area: number;
}

/** A high flame stands at one place for this long at least (s), as in flameField.ts. */
const HIGH_FOR_S = 45;
/** Behind the front low flames go on here and there: this part of the light. */
const REST = 0.02;

const fade = (a: number, b: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - a) / (b - a)));
  return 1 - t * t * (3 - 2 * t);
};

/** Area of the flames of one cell now (m2), 0 where there are none. */
export function flameArea(fire: FireField, k: number, time: number): number {
  if (!hasFlame(fire, k, time, time)) return 0;
  const h = fire.grid.cellSize;
  const ros = Math.max(fire.ros[k]!, 1e-3);
  const tall = fire.flameHeight[k]!;
  const since = time - fire.arrivalTime[k]!;
  const life = flameLife(fire, k, time);
  const high = Math.min(Math.max(HIGH_FOR_S, h / ros, (0.75 * tall) / ros), 0.9 * life);
  const lead = fade(0.55, 1.35, since / high);
  return tall * h * (lead + REST * (1 - lead) * fade(0.55, 1.35, since / life));
}

/** Neighbouring burning cells become one lamp: the larger the fire, the longer the pieces, never more than `most`. */
export function fireLamps(fire: FireField, time: number, most = MOST_LAMPS): Lamp[] {
  const { nx, cellSize: h, x0, y0 } = fire.grid;
  const cells: { i: number; j: number; area: number; tall: number }[] = [];
  for (let k = 0; k < fire.arrivalTime.length; k++) {
    const area = flameArea(fire, k, time);
    if (area > 0) cells.push({ i: k % nx, j: (k / nx) | 0, area, tall: fire.flameHeight[k]! });
  }
  for (let side = 3; ; side *= 1.4) {
    // Sums of each square: area, area times place, times place squared, times height.
    const squares = new Map<number, Float64Array>();
    for (const c of cells) {
      const key = Math.floor(c.j / side) * 65536 + Math.floor(c.i / side);
      let s = squares.get(key);
      if (!s) squares.set(key, (s = new Float64Array(7)));
      const v = [1, c.i, c.j, c.i * c.i, c.i * c.j, c.j * c.j, c.tall];
      for (let n = 0; n < 7; n++) s[n]! += c.area * v[n]!;
    }
    if (squares.size > most) continue;
    return [...squares.values()].map((s) => {
      const w = s[0]!;
      const mx = s[1]! / w;
      const my = s[2]! / w;
      const xx = Math.max(0, s[3]! / w - mx * mx);
      const xy = s[4]! / w - mx * my;
      const yy = Math.max(0, s[5]! / w - my * my);
      // The long way of the cells and their spread along it: a straight piece of length L has a spread of L / sqrt(12).
      const way = 0.5 * Math.atan2(2 * xy, xx - yy);
      const spread = 0.5 * (xx + yy) + Math.hypot(0.5 * (xx - yy), xy);
      const half = Math.max(0.5, Math.sqrt(3 * spread)) * h;
      const x = x0 + mx * h;
      const y = y0 + my * h;
      const dx = Math.cos(way) * half;
      const dy = Math.sin(way) * half;
      return { ax: x - dx, ay: y - dy, bx: x + dx, by: y + dy, tall: s[6]! / w, area: w };
    });
  }
}

/** Which sides of the light picture are the end of the map (west, south, east, north; 1 or 0). There it keeps its light: no ground lies beyond that could show an edge. */
export function mapSides(place: readonly [number, number, number, number], map: readonly [number, number, number, number]): [number, number, number, number] {
  const at = (a: number, b: number): number => (Math.abs(a - b) < 1 ? 1 : 0);
  return [at(place[0], map[0]), at(place[1], map[1]), at(place[0] + place[2], map[0] + map[2]), at(place[1] + place[3], map[1] + map[3])];
}

/** The square that the light picture covers (west, south, width, height, m): the lamps and what is up to `far` around them, inside the map. */
export function lightPlace(lamps: readonly Lamp[], map: readonly [number, number, number, number], far = 1500): [number, number, number, number] {
  const xs = lamps.flatMap((l) => [l.ax, l.bx]);
  const ys = lamps.flatMap((l) => [l.ay, l.by]);
  const x = Math.max(map[0], Math.min(...xs) - far);
  const y = Math.max(map[1], Math.min(...ys) - far);
  return [x, y, Math.max(1, Math.min(map[0] + map[2], Math.max(...xs) + far) - x), Math.max(1, Math.min(map[1] + map[3], Math.max(...ys) + far) - y)];
}
