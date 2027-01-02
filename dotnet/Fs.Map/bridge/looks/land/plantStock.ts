/**
 * Everything the graphics card needs to draw some plant models (plantModels.ts): for each model a close mesh, a simple mesh and a
 * picture for far away, with their materials. Made once, in pieces of a few milliseconds. Today's ten models are one stock, those of
 * J11 and J15 another, the local species a third (speciesStock.ts), so that nobody waits for plants that are not shown.
 */
import * as THREE from 'three';
import { hexToRgb, srgbToLinear } from '../../../../../src/render/palette';
import { prepareShaders } from '../prepare';
import { PLANTS_FIRST } from './groundFirst';
import type { LeafSheet, PlantModel } from './plantModels';
import { geometryOf, landSheet, todaySheet, withPlants } from './plantParts';
import { PlantPictures } from './plantPictures';
import { FAR_FRAG, FAR_VERT, PLANT_FRAG, PLANT_VERT } from './plantsGlsl';

export const linear = (hex: string): THREE.Color => {
  const c = hexToRgb(hex);
  return new THREE.Color(srgbToLinear(c[0]), srgbToLinear(c[1]), srgbToLinear(c[2]));
};

export type PlantDrawn = THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;

/** One mesh of a stock, and the list of plants that it draws: number of the model, and close, simple or far (0, 1, 2). */
export interface Drawn {
  mesh: PlantDrawn;
  model: number;
  level: number;
}

export abstract class Stock {
  readonly group = new THREE.Group();
  readonly drawn: Drawn[] = [];
  done = false;
  /** Longest piece of work (ms), for the measuring page. */
  longest = 0;
  private work: Generator<boolean, void> | null = null;
  protected readonly bases: THREE.BufferGeometry[] = [];
  protected readonly textures: THREE.Texture[] = [];
  private readonly materials: THREE.ShaderMaterial[] = [];
  /** In three parts up its height: a far plant bends on the same curve as its mesh (plantWind.ts). */
  protected readonly card = new THREE.PlaneGeometry(1, 1, 1, 3);
  protected pictures: PlantPictures | null = null;

  /** `uniforms`: light, fog, wind and the pictures that hold the plants; read by the shaders, never written here. */
  constructor(private readonly uniforms: Record<string, THREE.IUniform>) {
    this.group.visible = false;
  }

  /** Everything that is made once, in pieces. True: wait for the next frame. */
  protected abstract make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void>;

  /** Works for some milliseconds. True when all is there. */
  step(renderer: THREE.WebGLRenderer, camera: THREE.Camera, ms: number): boolean {
    if (this.done) return true;
    this.work ??= this.make(renderer, camera);
    let now = performance.now();
    const until = now + ms;
    do {
      const next = this.work.next();
      const before = now;
      now = performance.now();
      this.longest = Math.max(this.longest, now - before);
      if (next.done) this.done = true;
      else if (next.value) break;
    } while (!this.done && now < until);
    return this.done;
  }

  /** The end of make(): the pictures for far away are drawn while the shaders of the forest are still being prepared. */
  protected *finish(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void> {
    const pictures = this.pictures!;
    let forest = false;
    let small = false;
    void pictures.compile(renderer).then(() => (small = true));
    yield true;
    this.group.visible = true;
    const all = prepareShaders(renderer, new THREE.Scene().add(this.group), camera);
    this.group.removeFromParent();
    void all.then(() => (forest = true));
    while (!small) yield true;
    while (!pictures.step(renderer)) yield true;
    while (!forest) yield true;
  }

  protected material(vertexShader: string, fragmentShader: string, own: Record<string, THREE.IUniform>, defines: Record<string, string> = {}): THREE.ShaderMaterial {
    const m = new THREE.ShaderMaterial({
      defines, vertexShader, fragmentShader, uniforms: { ...this.uniforms, ...own }, toneMapped: false, side: THREE.DoubleSide, alphaToCoverage: true,
    }); // prettier-ignore
    this.materials.push(m);
    return m;
  }

  protected mesh(base: THREE.BufferGeometry, material: THREE.ShaderMaterial, model: number, level: number): void {
    const m = new THREE.Mesh(withPlants(base, 1), material);
    m.frustumCulled = false; // each plant is tested in TreesLook.fill() and in the shader
    m.renderOrder = PLANTS_FIRST;
    this.drawn.push({ mesh: m, model, level });
    this.group.add(m);
  }

  dispose(): void {
    this.group.removeFromParent();
    for (const d of this.drawn) d.mesh.geometry.dispose();
    for (const m of this.materials) m.dispose();
    for (const g of this.bases) g.dispose();
    for (const t of this.textures) t.dispose();
    this.pictures?.dispose();
  }
}

/** The models of plantModels.ts from number `first` on. */
export class PlantStock extends Stock {
  private readonly sheets = new Map<LeafSheet, THREE.DataTexture>();

  constructor(private readonly models: readonly PlantModel[], private readonly first: number, uniforms: Record<string, THREE.IUniform>) {
    super(uniforms);
  }

  private sheet(name: LeafSheet, t: THREE.DataTexture): void {
    this.sheets.set(name, t);
    this.textures.push(t);
  }

  protected *make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void> {
    const { models } = this;
    if (models.some((m) => m.leaves === 'today')) this.sheet('today', todaySheet());
    yield false;
    if (models.some((m) => m.leaves === 'land')) this.sheet('land', yield* quietly(landSheet()));
    const pair: THREE.BufferGeometry[][] = [];
    for (const m of models) {
      const close = geometryOf(m.mesh(0));
      yield false;
      pair.push([close, geometryOf(m.mesh(1))]);
      yield false;
    }
    this.bases.push(...pair.flat(), this.card);
    this.pictures = new PlantPictures(models.flatMap((m, k) => (m.far ? [{ geometry: pair[k]![0]!, aspect: m.aspect, leaf: this.sheets.get(m.leaves)! }] : [])));
    let kind = 0;
    models.forEach((m, k) => {
      const own = { uBarkCol: { value: m.bark.map(linear) }, uLow: { value: m.low ? 1 : 0 } };
      const near = this.material(PLANT_VERT, PLANT_FRAG, { ...own, uLeaf: { value: this.sheets.get(m.leaves)! } });
      this.mesh(pair[k]![0]!, near, this.first + k, 0);
      this.mesh(pair[k]![1]!, near, this.first + k, 1);
      if (m.far) {
        const p = this.pictures!;
        this.mesh(this.card, this.material(FAR_VERT, FAR_FRAG, { ...own, uTile: { value: p.tilesOf(kind++) }, uTiles: { value: p.tiles }, uAspect: { value: m.aspect }, uPictures: { value: p.target.texture } }), this.first + k, 2);
      }
    });
    yield* this.finish(renderer, camera);
  }
}

/** Runs a generator inside another one that says after each step whether to wait. */
export function* quietly<T>(work: Generator<unknown, T>): Generator<boolean, T> {
  for (;;) {
    const next = work.next();
    if (next.done) return next.value;
    yield false;
  }
}
