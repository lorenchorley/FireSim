/**
 * The 20 local trees and shrubs: for each one the numbers for its maker (plantMakers.ts) and how its bark is made. Colours, words and the
 * facts are in studies/plants/species.json (one source for both). Pure.
 *
 * Each mesh is a PlantMesh as treeMaker.ts makes them: unit space one high and one wide, foot at 0, the same `mat` values, so that the look
 * G15 can burn it. The leaf pictures are on their own sheet (leafSheet.ts), not on that of src/render/treeTextures.ts.
 */
import { VegGroup } from '../../../../../../src/render/vegetationPlacement';
import type { PlantDetail, PlantMesh } from '../treeMaker';
import { Bark } from './barkSheet';
import { SpeciesTile } from './leafSheet';
import { numbers, PlantBuilder } from './plantBuilder';
import { fern, grassTree, spire, woody, type Job, type Later, type PlantState, type Recipe, type Return, type Spire, type Woody } from './plantMakers';

export type { PlantState } from './plantMakers';

export interface SpeciesModel {
  id: string;
  /** Kind of today's placement that this species would stand for. Its mesh gives the limit of triangles. */
  group: VegGroup;
  /** A usual plant (m): height and width of the crown. */
  metres: number;
  wide: number;
  seed: number;
  /** One year after a fire that took the crown. */
  back: Return;
  /** What stands there then, when it is not the usual picture of `back`. */
  later?: Later;
  /** Rough bark of the lower trunk, smooth bark above it, up to which height (part of the plant) and how thin the wood may be (0 trunk to 1 twig) that is still rough. */
  bark: { rough: Bark; smooth: Bark; roughTo: number; roughThin: number };
  recipe: Recipe;
  /** A shape (0 to 2) that is another form of the plant, with its own size. */
  forms?: Partial<Record<number, { label: string; metres: number; wide: number; recipe: Recipe }>>;
}

const GUM: Woody = {
  maker: 'woody', trunk: 0.02, flare: 0.35, crooked: 0.06, clear: 0.36, top: 0.72, limbs: 6, rise: [0.75, 1.25], limbThick: 0.62, subs: 4,
  crown: { y: 0.7, high: 0.3, wide: 0.25, low: -0.55 }, clumps: 2, clumpR: 0.075, flat: 0.6, tile: SpeciesTile.Gum, dense: 2.6, most: 720,
}; // prettier-ignore
const BUSH: Woody = { ...GUM, bush: true, trunk: 0.014, flare: 3, crooked: 0.08, limbs: 9, rise: [0.9, 1.4], subs: 3, clumps: 3 };
const SPIRE: Spire = { maker: 'spire', trunk: 0.018, crooked: 0.015, clear: 0.1, branches: 36, wide: 0.15, round: 1.6, rise: [0.5, 1], tile: SpeciesTile.Cypress, dense: 9, most: 640, tall: 1.5 };

export const SPECIES: readonly SpeciesModel[] = [
  {
    id: 'T1', group: VegGroup.Ribbonbark, metres: 26, wide: 9, seed: 101, back: 'dead', later: { seeds: [900, 0.34, 6.8] }, bark: { rough: Bark.Fine, smooth: Bark.Smooth, roughTo: 4 / 26, roughThin: 0.1 },
    recipe: { ...GUM, trunk: 0.0165, crooked: 0.02, clear: 0.55, top: 0.86, limbs: 7, rise: [0.75, 1.3], subs: 3, crown: { y: 0.77, high: 0.23, wide: 0.165, low: -0.75 }, clumpR: 0.067, dense: 4.9, ribbons: { count: 26, long: [2.5, 9], half: [0.16, 0.32], curl: 0.5 } },
  },
  {
    id: 'T2', group: VegGroup.Ribbonbark, metres: 15, wide: 7.5, seed: 202, back: 'stem', bark: { rough: Bark.Fine, smooth: Bark.Smooth, roughTo: 0.66, roughThin: 0.4 },
    recipe: { ...GUM, trunk: 0.024, crooked: 0.09, clear: 0.3, top: 0.62, limbs: 6, rise: [0.6, 1.2], crown: { y: 0.68, high: 0.32, wide: 0.245, low: -0.7 }, tile: SpeciesTile.GumNarrow, clumpR: 0.094, dense: 5.4, ribbons: { count: 7, long: [1.2, 4.4], half: [0.1, 0.2], curl: 0.3 } },
  },
  {
    id: 'T3', group: VegGroup.Ribbonbark, metres: 18, wide: 7.5, seed: 303, back: 'stem', later: { stem: [900, 0.42], seeds: [110, 0.16, 4.8] }, bark: { rough: Bark.Iron, smooth: Bark.Smooth, roughTo: 0.62, roughThin: 0.15 },
    recipe: { ...GUM, trunk: 0.025, flare: 0.25, crooked: 0.025, clear: 0.55, top: 0.8, limbs: 7, rise: [0.55, 1.2], subs: 3, crown: { y: 0.76, high: 0.25, wide: 0.2, low: -0.6 }, clumpR: 0.074, dense: 4.6 },
  },
  {
    id: 'T4', group: VegGroup.SmoothGum, metres: 12, wide: 9.5, seed: 404, back: 'stem', bark: { rough: Bark.Scribble, smooth: Bark.Scribble, roughTo: 0, roughThin: 0 },
    recipe: { ...GUM, trunk: 0.026, crooked: 0.14, clear: 0.3, top: 0.6, limbs: 6, rise: [0.35, 1.1], crown: { y: 0.68, high: 0.31, wide: 0.39, low: -0.45 }, clumpR: 0.102, flat: 0.5, dense: 3.8 },
  },
  {
    id: 'T5', group: VegGroup.SmoothGum, metres: 20, wide: 15, seed: 505, back: 'stem', bark: { rough: Bark.Dimple, smooth: Bark.Dimple, roughTo: 0, roughThin: 0 },
    recipe: { ...GUM, trunk: 0.027, flare: 0.5, crooked: 0.27, collars: 5, clear: 0.27, top: 0.58, limbs: 6, rise: [0.25, 1.05], limbThick: 0.74, sides: 7, crown: { y: 0.67, high: 0.33, wide: 0.37, low: -0.5 }, clumpR: 0.106, flat: 0.55, dense: 4.7 },
  },
  {
    id: 'T6', group: VegGroup.Stringybark, metres: 16, wide: 9.5, seed: 606, back: 'stem', later: { stem: [320, 0.38] }, bark: { rough: Bark.Scale, smooth: Bark.Scale, roughTo: 1, roughThin: 0.9 },
    recipe: { ...GUM, trunk: 0.022, crooked: 0.08, clear: 0.38, top: 0.68, limbs: 7, rise: [0.4, 1.15], crown: { y: 0.7, high: 0.3, wide: 0.29, low: -0.6 }, tile: SpeciesTile.GumBroad, clumps: 3, clumpR: 0.1, flat: 0.7, dense: 10.5, most: 900 },
  },
  {
    id: 'T7', group: VegGroup.Stringybark, metres: 13, wide: 6.2, seed: 707, back: 'stem', later: { stem: [280, 0.33] }, bark: { rough: Bark.Stringy, smooth: Bark.Smooth, roughTo: 1, roughThin: 0.9 },
    recipe: { ...GUM, trunk: 0.022, flare: 0.3, crooked: 0.05, clear: 0.36, top: 0.78, limbs: 8, rise: [0.6, 1.2], subs: 3, crown: { y: 0.69, high: 0.31, wide: 0.225, low: -0.8 }, tile: SpeciesTile.GumNarrow, clumpR: 0.084, dense: 5.4, most: 900 },
  },
  {
    id: 'T8', group: VegGroup.Ribbonbark, metres: 34, wide: 16, seed: 808, back: 'base', later: { foot: [170, 1, 2.2], stem: [330, 0.48], seeds: [60, 0.25, 8.5] }, bark: { rough: Bark.Fine, smooth: Bark.Smooth, roughTo: 4 / 34, roughThin: 0.1 },
    recipe: { ...GUM, trunk: 0.017, crooked: 0.03, clear: 0.42, top: 0.8, limbs: 7, rise: [0.7, 1.25], subs: 3, crown: { y: 0.71, high: 0.29, wide: 0.235, low: -0.65 }, tile: SpeciesTile.GumNarrow, clumpR: 0.084, dense: 4.4, ribbons: { count: 34, long: [3, 13], half: [0.2, 0.42], curl: 1 } },
  },
  {
    id: 'T9', group: VegGroup.TallWetGum, metres: 50, wide: 20, seed: 909, back: 'stem', bark: { rough: Bark.Fine, smooth: Bark.Smooth, roughTo: 1.5 / 50, roughThin: 0.1 },
    recipe: { ...GUM, trunk: 0.0158, flare: 0.5, crooked: 0.012, clear: 0.58, top: 0.88, limbs: 7, rise: [0.5, 1.2], subs: 3, crown: { y: 0.79, high: 0.21, wide: 0.195, low: -0.7 }, clumpR: 0.078, flat: 0.55, dense: 6 },
  },
  {
    id: 'T10', group: VegGroup.SnowGum, metres: 5.5, wide: 6.6, seed: 1010, back: 'base', later: { foot: [150, 0.6, 0.55] }, bark: { rough: Bark.Streaked, smooth: Bark.Streaked, roughTo: 0, roughThin: 0 },
    recipe: { ...GUM, bush: true, trunk: 0.043, flare: 1.6, crooked: 0.25, twigs: 0, limbs: 5, rise: [0.65, 1.15], sides: 7, subs: 6, wind: 0.24, crown: { y: 0.62, high: 0.36, wide: 0.5, low: -0.1 }, clumps: 3, clumpR: 0.15, flat: 0.5, tile: SpeciesTile.GumBroad, dense: 6.4, most: 900 },
  },
  {
    id: 'T11', group: VegGroup.Rainforest, metres: 20, wide: 9, seed: 1111, back: 'base', later: { stem: [70, 0.3], foot: [60, 0.35, 0.9], seeds: [260, 0.17, 5.6] }, bark: { rough: Bark.Ringed, smooth: Bark.Ringed, roughTo: 0, roughThin: 0 },
    recipe: { ...GUM, trunk: 0.02, flare: 0.9, crooked: 0.02, clear: 0.42, top: 0.86, limbs: 8, rise: [0.3, 1.15], limbThick: 0.45, crown: { y: 0.69, high: 0.31, wide: 0.225, low: -0.85 }, clumpR: 0.094, flat: 0.75, tile: SpeciesTile.Broad, dense: 19, most: 1300 },
  },
  {
    id: 'T12', group: VegGroup.Conifer, metres: 11, wide: 4, seed: 1212, back: 'dead', later: { seeds: [420, 0.12, 3.1] }, bark: { rough: Bark.Furrow, smooth: Bark.Furrow, roughTo: 1, roughThin: 0.9 },
    recipe: { ...SPIRE, clear: 0.14, wide: 0.175, round: 1.5, rise: [0.85, 1.25], branches: 28, tall: 2 },
  },
  {
    id: 'T13', group: VegGroup.Stringybark, metres: 20, wide: 10, seed: 1313, back: 'stem', bark: { rough: Bark.Iron, smooth: Bark.Iron, roughTo: 1, roughThin: 0.9 },
    recipe: { ...GUM, trunk: 0.018, flare: 0.2, crooked: 0.045, clear: 0.48, top: 0.8, limbs: 7, rise: [0.75, 1.25], subs: 4, crown: { y: 0.72, high: 0.28, wide: 0.235, low: -0.75 }, tile: SpeciesTile.GumNarrow, clumpR: 0.084, flat: 0.9, dense: 5.4, tall: 1.35 },
  },
  {
    id: 'T14', group: VegGroup.Conifer, metres: 8, wide: 3.2, seed: 1414, back: 'dead', later: { seeds: [420, 0.16, 2.7], foot: [12, 0.2, 0.25] }, bark: { rough: Bark.Furrow, smooth: Bark.Furrow, roughTo: 1, roughThin: 0.9 },
    recipe: { ...SPIRE, trunk: 0.013, crooked: 0.05, clear: 0.24, wide: 0.19, round: 1.25, rise: [0.35, 1], branches: 24, tile: SpeciesTile.Sheoak, dense: 4.6, tall: 1.7, cones: { count: 9, long: 0.0055, wide: 0.0024 } },
  },
  {
    id: 'T15', group: VegGroup.Understorey, metres: 5.5, wide: 5, seed: 1515, back: 'stem', bark: { rough: Bark.Knob, smooth: Bark.Knob, roughTo: 1, roughThin: 0.9 },
    recipe: { ...GUM, trunk: 0.034, flare: 0.3, crooked: 0.24, clear: 0.25, top: 0.52, limbs: 6, rise: [0.25, 1.05], limbThick: 0.72, sides: 6, subs: 3, crown: { y: 0.65, high: 0.35, wide: 0.44, low: -0.4 }, clumps: 1, clumpR: 0.11, flat: 0.55, tile: SpeciesTile.Serrata, dense: 5, most: 520, cones: { count: 8, long: 0.027, wide: 0.0098 }, flowers: { tile: SpeciesTile.Candle, out: 1.15, count: 11, long: 0.034, wide: 0.0088 } },
  },
  {
    id: 'T16', group: VegGroup.Understorey, metres: 5.6, wide: 5.6, seed: 1616, back: 'crown', bark: { rough: Bark.Fibre, smooth: Bark.Fibre, roughTo: 1, roughThin: 1 },
    recipe: { maker: 'fern', trunkHigh: 0.8, trunk: 0.021, fronds: 42, long: 0.54, wide: 0.14 },
  },
  {
    id: 'T17', group: VegGroup.Grass, metres: 4.2, wide: 1.9, seed: 1717, back: 'crown', bark: { rough: Bark.Packed, smooth: Bark.Packed, roughTo: 1, roughThin: 1 },
    recipe: { maker: 'grassTree', trunkHigh: 0.36, trunk: 0.034, leaves: 170, long: 0.215, skirt: 60, spike: 0.36 },
    forms: { 2: { label: 'without a trunk, as in the Blue Mountains', metres: 2.7, wide: 1.9, recipe: { maker: 'grassTree', trunkHigh: 0.05, trunk: 0.045, leaves: 170, long: 0.34, skirt: 20, spike: 0.42 } } },
  },
  {
    id: 'T18', group: VegGroup.Understorey, metres: 2.6, wide: 1.75, seed: 1818, back: 'base', bark: { rough: Bark.Smooth, smooth: Bark.Smooth, roughTo: 0, roughThin: 0 },
    recipe: { ...BUSH, trunk: 0.0068, flare: 7, crooked: 0.05, limbs: 7, rise: [1.1, 1.45], subs: 0, twigs: 0, crown: { y: 0.62, high: 0.36, wide: 0.3, low: 0.35 }, clumps: 0, tile: SpeciesTile.Waratah, single: { count: 64, long: 0.23, wide: 0.29 }, flowers: { tile: SpeciesTile.Flower, count: 7, long: 0.046, wide: 0.024, head: true } },
  },
  {
    id: 'T19', group: VegGroup.Heath, metres: 4, wide: 3, seed: 1919, back: 'base', bark: { rough: Bark.Smooth, smooth: Bark.Smooth, roughTo: 0, roughThin: 0 },
    recipe: { ...BUSH, trunk: 0.0085, flare: 6, crooked: 0.09, limbs: 11, rise: [1, 1.42], subs: 3, twigs: 0, crown: { y: 0.7, high: 0.3, wide: 0.37, low: -0.25 }, clumps: 2, clumpR: 0.094, flat: 0.7, tile: SpeciesTile.Young, dense: 4.4, most: 640, ribbons: { count: 8, long: [0.5, 1.4], half: [0.015, 0.03], curl: 0.4 } },
  },
  {
    id: 'T20', group: VegGroup.Heath, metres: 3, wide: 2.8, seed: 2020, back: 'dead', later: { seeds: [420, 0.09, 2.4] }, bark: { rough: Bark.Cork, smooth: Bark.Cork, roughTo: 1, roughThin: 0.9 },
    recipe: { ...GUM, trunk: 0.018, flare: 0.3, crooked: 0.13, clear: 0.04, top: 0.42, limbs: 9, rise: [-0.15, 1.1], limbThick: 0.7, subs: 3, twigs: 0, along: 4, crown: { y: 0.47, high: 0.47, wide: 0.45, low: -0.98 }, clumps: 3, clumpR: 0.15, flat: 0.9, tile: SpeciesTile.Heath, dense: 12, most: 640, flowers: { tile: SpeciesTile.Candle, out: 0.95, count: 30, long: 0.064, wide: 0.0125 } },
  },
]; // prettier-ignore

/** Width (m) of the box that a mesh is made for. One year after a fire the seedlings stand far outside the crown: the box is wider then. */
export function wideOf(s: SpeciesModel, shape: number, state: PlantState): number {
  const { wide } = formOf(s, shape);
  return state === 'later' ? Math.max(wide, 2 * (s.later?.seeds?.[2] ?? 0)) : wide;
}

/** Size and recipe of one of the three shapes. */
export function formOf(s: SpeciesModel, shape: number): { label?: string; metres: number; wide: number; recipe: Recipe } {
  return s.forms?.[shape] ?? s;
}

export const speciesOf = (id: string): SpeciesModel => {
  const s = SPECIES.find((x) => x.id === id);
  if (!s) throw new Error(`no model for ${id}`);
  return s;
};

/** Triangles of today's meshes (treeMaker.ts, measured 2026-12-26), close and simple, for the kinds that are used here. */
export const TODAY: Partial<Record<VegGroup, readonly [number, number]>> = {
  [VegGroup.Stringybark]: [2364, 308],
  [VegGroup.Ribbonbark]: [1988, 260],
  [VegGroup.SmoothGum]: [1956, 260],
  [VegGroup.TallWetGum]: [1956, 260],
  [VegGroup.Rainforest]: [2886, 380],
  [VegGroup.SnowGum]: [2472, 336],
  [VegGroup.Conifer]: [1408, 128],
  [VegGroup.Heath]: [2082, 372],
  [VegGroup.Understorey]: [1726, 300],
  // A tuft of grass has 10: a grass tree cannot be made of that. It gets what a heath shrub has.
  [VegGroup.Grass]: [2082, 372],
};

/** Most triangles of a species: close 25 % over today's mesh of its kind, simple not more than today. */
export const limitOf = (s: SpeciesModel, detail: PlantDetail): number => Math.floor(TODAY[s.group]![detail] * (detail === 0 ? 1.25 : 1));

export interface MeshAsk {
  /** 0, 1 or 2: three plants of the same species that differ. */
  shape?: number;
  detail?: PlantDetail;
  state?: PlantState;
}

/** The mesh of one species. The same question gives the same mesh. */
export function speciesMesh(id: string, ask: MeshAsk = {}): PlantMesh {
  const work = speciesMeshSteps(id, ask);
  for (;;) {
    const next = work.next();
    if (next.done) return next.value;
  }
}

/** The same in two pieces: the form, then its light. */
export function* speciesMeshSteps(id: string, ask: MeshAsk = {}): Generator<void, PlantMesh> {
  const s = speciesOf(id);
  const { shape = 0, detail = 0, state = 'green' } = ask;
  const form = formOf(s, shape);
  const make = (st: PlantState): PlantBuilder => {
    const b = new PlantBuilder(form.metres);
    const seed = s.seed * 31 + shape * 7919;
    const job: Job = {
      b, close: detail === 0, state: st, back: s.back, ...(s.later ? { later: s.later } : {}), budget: limitOf(s, detail), metres: form.metres,
      rw: numbers(seed), rl: numbers(seed + 1), triangles: () => b.triangles,
    }; // prettier-ignore
    const r = form.recipe;
    if (r.maker === 'woody') woody(job, r);
    else if (r.maker === 'spire') spire(job, r);
    else if (r.maker === 'fern') fern(job, r);
    else grassTree(job, r);
    return b;
  };
  const form0 = make('green');
  yield;
  const green = form0.finish();
  // The wood of a burnt plant stands where it stood: it is measured with the box of the green plant (with a wider one when seedlings stand round it).
  return state === 'green' || state === 'brown' ? green.mesh : make(state).finish({ high: green.box.high, wide: green.box.wide * (wideOf(s, shape, state) / form.wide) }).mesh;
}
