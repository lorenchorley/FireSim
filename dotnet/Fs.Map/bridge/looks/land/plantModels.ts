/**
 * The models that stand for plants: each says how its mesh is made, its bark, and which sheet its leaves are on. country.ts says which
 * model stands where. To put another model in the place of a group, or of a group in one kind of country: add it here and name it
 * there. Nothing else knows a model: burning, black trunks, pictures for far away and the flames follow from its mesh. Pure.
 */
import { VegGroup } from '../../../../../src/render/vegetationPlacement';
import { dryShrub, treeFern, tussock, twigShrub } from './smallPlants';
import { plantMesh, type PlantDetail, type PlantMesh } from './treeMaker';

/** Sheets of leaves: that of today's trees (src/render/treeTextures.ts) and that of landLeaves.ts. */
export type LeafSheet = 'today' | 'land';

export interface PlantModel {
  readonly id: string;
  /** The mesh in the unit space of treeMaker.ts: close by, and with few triangles for some distance. */
  mesh(detail: PlantDetail): PlantMesh;
  readonly leaves: LeafSheet;
  /** Trunk colours of smooth, ribbon and stringy bark. */
  readonly bark: readonly [string, string, string];
  /** Width by height of a usual plant, for the pictures of far away. */
  readonly aspect: number;
  /** A shrub or grass: the fire burns it whole. */
  readonly low: boolean;
  /** Drawn from far away as a picture; grass is not: the ground has its colour. */
  readonly far: boolean;
  /** J11 or J15 only: made when one of them is first used. */
  readonly extra?: boolean;
}

const same = (c: string): [string, string, string] => [c, c, c];
const today = (id: string, group: VegGroup, aspect: number, bark: [string, string, string], low = false, far = true): PlantModel => ({ id, mesh: (d) => plantMesh(group, d), leaves: 'today', bark, aspect, low, far });

/** The first ten are those of today's groups, in their order (bark colours as in src/render/vegetationLayer.ts). */
export const MODELS: readonly PlantModel[] = [
  today('stringybark', VegGroup.Stringybark, 0.5, ['#7a715e', '#7a715e', '#4a392c']),
  today('ribbonbark', VegGroup.Ribbonbark, 0.45, ['#a39a86', '#a39a86', '#7a715e']),
  today('smoothGum', VegGroup.SmoothGum, 0.5, ['#bdb6a3', '#bdb6a3', '#a39a86']),
  today('tallWetGum', VegGroup.TallWetGum, 0.26, ['#a69d89', '#8d8571', '#43352a']),
  today('rainforest', VegGroup.Rainforest, 0.72, same('#54493d')),
  today('snowGum', VegGroup.SnowGum, 0.85, ['#cfc8b5', '#c4bda9', '#b1a992']),
  today('conifer', VegGroup.Conifer, 0.36, same('#4a3a2c')),
  today('heath', VegGroup.Heath, 1.1, same('#5f5443'), true),
  today('understorey', VegGroup.Understorey, 0.9, same('#5a4d3c'), true),
  today('grass', VegGroup.Grass, 1, same('#a99f8b'), true, false),
  { id: 'treeFern', mesh: treeFern, leaves: 'land', bark: same('#5e4a38'), aspect: 1.05, low: true, far: true, extra: true },
  { id: 'dryShrub', mesh: dryShrub, leaves: 'today', bark: same('#6b6152'), aspect: 0.9, low: true, far: true, extra: true },
  { id: 'twigShrub', mesh: twigShrub, leaves: 'land', bark: same('#5f5443'), aspect: 1.1, low: true, far: true, extra: true },
  { id: 'tussock', mesh: tussock, leaves: 'land', bark: same('#a99f8b'), aspect: 1, low: true, far: false, extra: true },
];

export const modelIndex = (id: string): number => {
  const k = MODELS.findIndex((m) => m.id === id);
  if (k < 0) throw new Error(`There is no plant model "${id}".`);
  return k;
};
