/**
 * K2 [local trees and shrubs]: what the graphics card needs to draw the species of one named place (localPlants.ts). As plantStock.ts,
 * with three differences: leaves and bark come from the pictures of species/, only the species of this place are made, and the far
 * pictures of all of them are one mesh, so that more species do not mean more calls.
 */
import * as THREE from 'three';
import { FAR_FRAG, FAR_VERT, PLANT_FRAG, PLANT_VERT } from './plantsGlsl';
import { geometryOf, sheet } from './plantParts';
import { PlantPictures } from './plantPictures';
import { linear, quietly, Stock } from './plantStock';
import { BARK_COUNT, barkSteps, type Bark } from './species/barkSheet';
import { leafSheetSteps } from './species/leafSheet';
import { SPECIES_FACTS } from './species/speciesFacts';
import { SPECIES, speciesMeshSteps } from './species/speciesModels';

/** Pixels of one bark picture (about 1 m round, 2 m up), and of one tile of the leaf sheet. */
const BARK_WIDE = 256;
const BARK_HIGH = 512;
const LEAF_TILE = 256;
/** From this height on the screen a species has its close mesh (today's trees: 130): its simple mesh has too few leaves to be looked at. */
export const SPECIES_CLOSE_PX = 90;

/** The leaves and barks that were made once, for the next place too. */
export class SpeciesSheets {
  leaf: THREE.DataTexture | null = null;
  readonly bark = new THREE.DataArrayTexture(new Uint8Array(BARK_WIDE * BARK_HIGH * 4 * BARK_COUNT), BARK_WIDE, BARK_HIGH, BARK_COUNT);
  private readonly made = new Set<Bark>();

  constructor() {
    const b = this.bark;
    b.wrapS = b.wrapT = THREE.RepeatWrapping;
    b.minFilter = THREE.LinearMipmapLinearFilter;
    b.magFilter = THREE.LinearFilter;
    b.generateMipmaps = true;
    b.anisotropy = 4;
  }

  *make(kinds: Iterable<Bark>): Generator<void, void> {
    if (!this.leaf) {
      const levels = yield* leafSheetSteps(LEAF_TILE);
      this.leaf = sheet({ width: levels[0]!.size, height: levels[0]!.size, mips: levels.map((l) => ({ data: l.data, width: l.size, height: l.size })) });
    }
    const size = BARK_WIDE * BARK_HIGH * 4;
    for (const k of kinds) {
      if (this.made.has(k)) continue;
      yield* barkSteps(k, (this.bark.image.data as Uint8Array).subarray(k * size, (k + 1) * size), BARK_WIDE, BARK_HIGH);
      this.made.add(k);
      this.bark.needsUpdate = true;
    }
  }

  dispose(): void {
    this.leaf?.dispose();
    this.bark.dispose();
  }
}

export class SpeciesStock extends Stock {
  /** `ids`: the species of the place. `first`: number of the first species among all models. */
  constructor(private readonly ids: readonly string[], private readonly first: number, private readonly sheets: SpeciesSheets, uniforms: Record<string, THREE.IUniform>) {
    super(uniforms);
  }

  protected *make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void> {
    const { sheets } = this;
    const list = SPECIES.flatMap((s, k) => (this.ids.includes(s.id) ? [{ s, k, look: SPECIES_FACTS.find((f) => f.id === s.id)!.look }] : []));
    yield* quietly(sheets.make(new Set(list.flatMap(({ s }) => [s.bark.rough, s.bark.smooth]))));
    renderer.initTexture(sheets.bark);
    yield true;
    renderer.initTexture(sheets.leaf!);
    yield true;
    const pair: [THREE.BufferGeometry, THREE.BufferGeometry][] = [];
    for (const { s } of list) {
      const near = yield* quietly(speciesMeshSteps(s.id));
      yield false;
      const close = geometryOf(near);
      yield false;
      pair.push([close, geometryOf(yield* quietly(speciesMeshSteps(s.id, { detail: 1 })))]);
      yield false;
    }
    this.bases.push(...pair.flat(), this.card);
    const v = (value: unknown): THREE.IUniform => ({ value });
    const defines = { SPECIES: String(SPECIES.length) };
    const kinds = { uKind: SPECIES.map(() => new THREE.Vector4()), uKindLeaf: SPECIES.map(() => new THREE.Color()), uKindWood: SPECIES.map(() => new THREE.Color()) };
    list.forEach(({ s, k, look }, row) => {
      const aspect = s.wide / s.metres;
      const low = isLowSpecies(s.id) ? 1 : 0;
      const near = this.material(PLANT_VERT, PLANT_FRAG, {
        uBarkCol: v([0, 1, 2].map(() => new THREE.Color())), uLow: v(low), uLeaf: v(sheets.leaf), uBark: v(sheets.bark),
        uLayer: v(new THREE.Vector2(s.bark.rough, s.bark.smooth)), uRough: v(new THREE.Vector4(s.bark.roughTo, s.bark.roughThin, ...look.relief)), uMarks: v(new THREE.Vector2(...look.marks)),
        uRoughA: v(linear(look.roughA)), uRoughB: v(linear(look.roughB)), uSmoothA: v(linear(look.smoothA)), uSmoothB: v(linear(look.smoothB)), uMark: v(linear(look.mark)),
        uTop: v(linear(look.top)), uUnder: v(linear(look.under)), uNew: v(linear(look.fresh)), uFlower: v(linear(look.flower)), uFlowerB: v(linear(look.flowerB)), uDead: v(linear(look.dead)),
      }, defines); // prettier-ignore
      this.mesh(pair[row]![0], near, this.first + k, 0);
      this.mesh(pair[row]![1], near, this.first + k, 1);
      kinds.uKind[k]!.set(aspect, row, low, 0);
      // From afar: the mean colour of the leaves in their own shade, and of the bark that is most of the trunk.
      kinds.uKindLeaf[k]!.copy(linear(look.top)).lerp(linear(look.under), 0.2).multiplyScalar(0.65);
      const rough = s.bark.roughTo > 0.5;
      kinds.uKindWood[k]!.copy(linear(rough ? look.roughA : look.smoothA)).lerp(linear(rough ? look.roughB : look.smoothB), 0.5).multiplyScalar(0.75);
    });
    this.pictures = new PlantPictures(list.map(({ s }, row) => ({ geometry: pair[row]![0], aspect: s.wide / s.metres, leaf: sheets.leaf! })));
    const p = this.pictures;
    this.mesh(this.card, this.material(FAR_VERT, FAR_FRAG, {
      uBarkCol: v([0, 1, 2].map(() => new THREE.Color())), uLow: v(0), uAspect: v(1), uTile: v(p.tilesOf(0)), uTiles: v(p.tiles), uPictures: v(p.target.texture),
      uKind: v(kinds.uKind), uKindLeaf: v(kinds.uKindLeaf), uKindWood: v(kinds.uKindWood),
    }, defines), this.first, 2); // prettier-ignore
    yield* this.finish(renderer, camera);
  }
}

/** Shrubs, ferns and grass trees burn whole when the fire reaches them; the she-oak is a small tree. */
const LOW = new Set(['T15', 'T16', 'T17', 'T18', 'T19', 'T20']);
export const isLowSpecies = (id: string): boolean => LOW.has(id);
