/**
 * Everything the graphics card needs to draw some plant models (plantModels.ts): for each model a close mesh, a simple mesh and a
 * picture for far away, with their materials. Made once, in pieces of a few milliseconds. Today's ten models are one stock, those of
 * J11 and J15 another, so that nobody waits for plants that are not shown.
 */
import * as THREE from 'three';
import { hexToRgb, srgbToLinear } from '../../../../../src/render/palette';
import { prepareShaders } from '../prepare';
import { PLANTS_FIRST } from './groundFirst';
import type { LeafSheet, PlantModel } from './plantModels';
import { geometryOf, landSheet, todaySheet, withPlants } from './plantParts';
import { PlantPictures } from './plantPictures';
import { FAR_FRAG, FAR_VERT, PLANT_FRAG, PLANT_VERT } from './plantsGlsl';

const linear = (hex: string): THREE.Color => {
  const c = hexToRgb(hex);
  return new THREE.Color(srgbToLinear(c[0]), srgbToLinear(c[1]), srgbToLinear(c[2]));
};

export type PlantDrawn = THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;

export class PlantStock {
  readonly group = new THREE.Group();
  /** Three for each model: close, simple, far. */
  readonly meshes: PlantDrawn[] = [];
  done = false;
  private work: Generator<boolean, void> | null = null;
  private readonly sheets = new Map<LeafSheet, THREE.DataTexture>();
  private readonly bases: THREE.BufferGeometry[] = [];
  private readonly materials: THREE.ShaderMaterial[] = [];
  private readonly card = new THREE.PlaneGeometry(1, 1);
  private pictures: PlantPictures | null = null;

  /** `uniforms`: light, fog, wind and the pictures that hold the plants; read by the shaders, never written here. */
  constructor(private readonly models: readonly PlantModel[], private readonly uniforms: Record<string, THREE.IUniform>) {
    this.group.visible = false;
  }

  /** Works for some milliseconds. True when all is there. */
  step(renderer: THREE.WebGLRenderer, camera: THREE.Camera, ms: number): boolean {
    if (this.done) return true;
    this.work ??= this.make(renderer, camera);
    const until = performance.now() + ms;
    do {
      const next = this.work.next();
      if (next.done) this.done = true;
      else if (next.value) break;
    } while (!this.done && performance.now() < until);
    return this.done;
  }

  /** Everything that is made once, in pieces. True: wait for the next frame. */
  private *make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void> {
    const { models } = this;
    if (models.some((m) => m.leaves === 'today')) this.sheets.set('today', todaySheet());
    yield false;
    if (models.some((m) => m.leaves === 'land')) this.sheets.set('land', yield* quietly(landSheet()));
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
      this.mesh(pair[k]![0]!, near);
      this.mesh(pair[k]![1]!, near);
      if (m.far) {
        const p = this.pictures!;
        this.mesh(this.card, this.material(FAR_VERT, FAR_FRAG, { ...own, uTile: { value: p.tilesOf(kind++) }, uTiles: { value: p.tiles }, uAspect: { value: m.aspect }, uPictures: { value: p.target.texture } }));
      } else this.mesh(pair[k]![1]!, near);
    });
    // The pictures for far away are drawn while the shaders of the forest are still being prepared.
    let forest = false;
    let small = false;
    void this.pictures.compile(renderer).then(() => (small = true));
    yield true;
    this.group.visible = true;
    const all = prepareShaders(renderer, new THREE.Scene().add(this.group), camera);
    this.group.removeFromParent();
    void all.then(() => (forest = true));
    while (!small) yield true;
    while (!this.pictures.step(renderer)) yield true;
    while (!forest) yield true;
  }

  private material(vertexShader: string, fragmentShader: string, own: Record<string, THREE.IUniform>): THREE.ShaderMaterial {
    const m = new THREE.ShaderMaterial({
      vertexShader, fragmentShader, uniforms: { ...this.uniforms, ...own }, toneMapped: false, side: THREE.DoubleSide, alphaToCoverage: true,
    }); // prettier-ignore
    this.materials.push(m);
    return m;
  }

  private mesh(base: THREE.BufferGeometry, material: THREE.ShaderMaterial): void {
    const m = new THREE.Mesh(withPlants(base, 1), material);
    m.frustumCulled = false; // each plant is tested in TreesLook.fill() and in the shader
    m.renderOrder = PLANTS_FIRST;
    this.meshes.push(m);
    this.group.add(m);
  }

  dispose(): void {
    this.group.removeFromParent();
    for (const m of this.meshes) m.geometry.dispose();
    for (const m of this.materials) m.dispose();
    for (const g of this.bases) g.dispose();
    for (const t of this.sheets.values()) t.dispose();
    this.pictures?.dispose();
  }
}

/** Runs a generator inside another one that says after each step whether to wait. */
function* quietly<T>(work: Generator<unknown, T>): Generator<boolean, T> {
  for (;;) {
    const next = work.next();
    if (next.done) return next.value;
    yield false;
  }
}
