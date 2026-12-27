/**
 * J11 [four kinds of country], near the ground: grass, ferns, twigs and wide wet blades around the eye. Which of them stand at a place,
 * how many and how high comes from the fuel map (kind of vegetation, near-surface and shrub layer, curing) and the damp (country.ts).
 * Their places are decoration: a fixed net of points over the whole map, each with its own chance, so that a plant is there again when
 * the eye comes back. Near the eye the net is fine, farther away only every second and fourth point is left. Pure.
 */
import type { FuelMap } from '../../../../../src/core/types';
import { foliageTint, VegGroup } from '../../../../../src/render/vegetationPlacement';
import { cellAt, Country, countryOf, DAMP_PLANTS, greener } from './country';

export const Under = { Fern: 0, Tussock: 1, Twigs: 2, Straps: 3, Meadow: 4 } as const;
/** Distance between two points of the net (m). */
export const NET = 1.5;
/** How far the fine, the middle and the coarse net reach (m). */
export const REACH = [36, 72, 144] as const;
/** Steeper ground than this has no undergrowth: there rock shows. */
const STEEP = 0.9;

/** Shares of fern, tussock, twigs, straps, meadow; how much of the ground is covered with the least and with the most near-surface fuel. */
const MIX: Record<Country, { share: readonly number[]; least: number; most: number }> = {
  [Country.Dry]: { share: [0, 0.5, 0.5, 0, 0], least: 0.2, most: 0.7 },
  [Country.Wet]: { share: [0.6, 0, 0.1, 0.3, 0], least: 0.6, most: 1 },
  [Country.Heath]: { share: [0, 0.2, 0.7, 0.1, 0], least: 0.6, most: 1.1 },
  [Country.Grass]: { share: [0, 0, 0, 0, 1], least: 0.8, most: 1.5 },
  [Country.Other]: { share: [0, 0, 0, 0, 0], least: 0, most: 0 },
};
const CREEK = { share: [0.6, 0, 0.05, 0.35, 0], least: 1, most: 1.6 } as const;

export interface UnderRoom {
  places: Float32Array;
  shapes: Float32Array;
  colours: Uint8Array;
  facts: Uint8Array;
  kinds: Uint8Array;
}
export interface UnderAsk {
  /** East, north, height of the eye above the same zero as the ground (m). */
  eye: readonly [number, number, number];
  fuel: FuelMap;
  /** Damp of each cell, or null without J15. */
  damp: ArrayLike<number> | null;
  /** J11: all of it. Without it only the damp places get plants. */
  all: boolean;
  height(x: number, y: number): number;
  /** 1 is REACH; smaller for a slower machine. */
  far: number;
}

const chance = (i: number, j: number, n: number): number => {
  let h = Math.imul(i, 374761393) ^ Math.imul(j, 668265263) ^ Math.imul(n, 1274126177);
  h = Math.imul(h ^ (h >>> 13), 1103515245);
  return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
};
/** Smooth numbers from 0 to 1, for patches of about `size` points of the net. */
function patch(i: number, j: number, size: number, n: number): number {
  const a = Math.floor(i / size);
  const b = Math.floor(j / size);
  const s = (t: number): number => t * t * (3 - 2 * t);
  const u = s(i / size - a);
  const v = s(j / size - b);
  return (chance(a, b, n) * (1 - u) + chance(a + 1, b, n) * u) * (1 - v) + (chance(a, b + 1, n) * (1 - u) + chance(a + 1, b + 1, n) * u) * v;
}
/** Colours (sRGB, 0 to 1) of living fern, grass and wet blades, and of dry grass. */
const FRESH: Partial<Record<number, readonly number[]>> = { [Under.Fern]: [0.24, 0.37, 0.14], [Under.Tussock]: [0.36, 0.41, 0.24], [Under.Meadow]: [0.4, 0.48, 0.25], [Under.Straps]: [0.25, 0.35, 0.17] };
const STRAW = [0.6, 0.545, 0.43];
const tint: [number, number, number] = [0, 0, 0];

/** Fills `out` with the undergrowth around the eye; returns how many plants. */
export function undergrowthAt(ask: UnderAsk, out: UnderRoom): number {
  const work = undergrowthSteps(ask, out);
  for (;;) {
    const step = work.next();
    if (step.done) return step.value;
  }
}

/** The same in steps, one for each row of the net, so that no frame waits for all of it. */
export function* undergrowthSteps(ask: UnderAsk, out: UnderRoom): Generator<void, number> {
  const { fuel, damp, eye } = ask;
  const most = out.kinds.length;
  let n = 0;
  for (let rank = 2; rank >= 0; rank--) {
    const every = 1 << rank;
    const reach = REACH[rank]! * ask.far;
    const side = Math.ceil(reach / (NET * every));
    const i0 = Math.round(eye[0] / (NET * every));
    const j0 = Math.round(eye[1] / (NET * every));
    for (let b = j0 - side; b <= j0 + side; b++) {
      for (let a = i0 - side; a <= i0 + side; a++) {
        if (rank < 2 && a % 2 === 0 && b % 2 === 0) continue; // a point of the coarser net
        const i = a * every;
        const j = b * every;
        const x = (i + (chance(i, j, 1) - 0.5) * 0.95) * NET;
        const y = (j + (chance(i, j, 2) - 0.5) * 0.95) * NET;
        const flat = (x - eye[0]) ** 2 + (y - eye[1]) ** 2;
        if (flat > reach * reach) continue;
        const k = cellAt(fuel, x, y);
        if (k < 0) continue;
        const country = countryOf(fuel.type[k]!);
        const wet = damp ? damp[k]! : 0;
        const creek = wet >= DAMP_PLANTS;
        if (country === Country.Other || !(ask.all || creek)) continue;
        const mix = creek ? CREEK : MIX[country];
        const near = Math.min(1, Math.max(0, fuel.nearSurfaceHazard[k]! / 4));
        const cover = mix.least + (mix.most - mix.least) * near;
        if (chance(i, j, 3) > cover * (0.55 + 0.9 * patch(i, j, 6, 4))) continue;
        const z = ask.height(x, y);
        if (flat + (z - eye[2]) ** 2 > reach * reach || Math.hypot(ask.height(x + 1, y) - z, ask.height(x, y + 1) - z) > STEEP) continue;
        // Patches of one kind, not a mixture at each point.
        let pick = (0.35 * chance(i, j, 5) + 0.65 * (patch(i, j, 5, 6) * 1.6 - 0.3)) * 0.999;
        pick = Math.min(0.999, Math.max(0, pick));
        let kind = 0;
        while (kind < 4 && pick >= mix.share[kind]!) pick -= mix.share[kind++]!;
        const grown = 0.75 + 0.6 * chance(i, j, 7);
        const low = Math.max(0.15, fuel.nearSurfaceHeight[k]!);
        const shrubs = Math.max(low, fuel.elevatedHeight[k]!);
        // Grass and blades are the near-surface layer; ferns and twigs grow from it into the layer of shrubs.
        const high = grown * (kind === Under.Meadow ? low * 1.25 : kind === Under.Tussock ? low * 1.9 : kind === Under.Straps ? low * 2 : Math.min(kind === Under.Fern ? 0.8 : 0.6, low + 0.35 * (shrubs - low)));
        const wide = kind === Under.Fern ? Math.max(high * 2, 1) : kind === Under.Tussock ? high * 2 : (kind === Under.Meadow ? 2 : 1.5) * (0.8 + 0.4 * chance(i, j, 12));
        if (n >= most) return n;
        out.places.set([x, y, z - 0.03, high], n * 4);
        out.shapes.set([wide, chance(i, j, 8), chance(i, j, 9), kind], n * 4);
        out.kinds[n] = kind;
        const [r1, r2] = [chance(i, j, 10), chance(i, j, 11)];
        // In a forest a part of the low plants is green all year; the curing of the map is that of the grass.
        if (kind === Under.Twigs) foliageTint(country === Country.Dry ? VegGroup.Understorey : VegGroup.Heath, 1, 0, r1, r2, tint);
        else {
          const grass = kind === Under.Meadow ? 0.8 + 0.2 * r2 : kind === Under.Tussock ? 0.35 + 0.5 * r2 : 0;
          const dry = grass * Math.min(1, fuel.curing[k]! / 100);
          const [fresh, light] = [FRESH[kind]!, (kind === Under.Tussock ? 0.72 : 0.88) + 0.26 * r1];
          for (let c = 0; c < 3; c++) tint[c] = Math.min(1, light * (fresh[c]! + (STRAW[c]! - fresh[c]!) * dry));
        }
        for (let c = 0; c < 3; c++) out.colours[n * 4 + c] = 255 * tint[c]!;
        if (wet > 0) greener(out.colours, n * 4, wet);
        out.colours[n * 4 + 3] = 0;
        const years = fuel.timeSinceFire[k]!;
        out.facts.set([0, Number.isFinite(years) && years >= 0 ? Math.min(250, Math.round(years * 8)) : 255, Math.min(255, reach / 2), 0], n * 4);
        n++;
      }
      yield;
    }
  }
  return n;
}
