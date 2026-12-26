/**
 * G15 [trees that burn], with the black trunks of H17: plants of its own in place of today's, at the places and with the kinds of
 * today's placement. Whether a plant is green, burning, brown or black comes from the simulated fire on the ground under it
 * (plantFire.ts). What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, TodayPart } from '../lookTypes';
import { prepareShaders } from '../prepare';
import type { LookId } from '../looks';
import { hexToRgb, srgbToLinear } from '../../../../../src/render/palette';
import { VegGroup, VEG_GROUP_COUNT } from '../../../../../src/render/vegetationPlacement';
import { leafAtlas } from '../../../../../src/render/treeTextures';
import { lightOf } from './landInside';
import { PlantPictures } from './plantPictures';
import { PLANTS_FIRST } from './groundFirst';
import { inPicture, planPlants, type PlanLimits } from './plantPlan';
import { isLow, type PlantStore } from './plantStore';
import { FAR_FRAG, FAR_VERT, PLANT_FRAG, PLANT_VERT } from './plantsGlsl';
import { plantMesh, type PlantMesh } from './treeMaker';

/** Trunk colours of smooth, ribbon and stringy bark, as today (src/render/vegetationLayer.ts). */
const BARK: Record<number, [string, string, string]> = {
  [VegGroup.Stringybark]: ['#7a715e', '#7a715e', '#4a392c'],
  [VegGroup.Ribbonbark]: ['#a39a86', '#a39a86', '#7a715e'],
  [VegGroup.SmoothGum]: ['#bdb6a3', '#bdb6a3', '#a39a86'],
  [VegGroup.TallWetGum]: ['#a69d89', '#8d8571', '#43352a'],
  [VegGroup.Rainforest]: ['#54493d', '#54493d', '#54493d'],
  [VegGroup.SnowGum]: ['#cfc8b5', '#c4bda9', '#b1a992'],
  [VegGroup.Conifer]: ['#4a3a2c', '#4a3a2c', '#4a3a2c'],
  [VegGroup.Heath]: ['#5f5443', '#5f5443', '#5f5443'],
  [VegGroup.Understorey]: ['#5a4d3c', '#5a4d3c', '#5a4d3c'],
  [VegGroup.Grass]: ['#a99f8b', '#a99f8b', '#a99f8b'],
};
/** Width by height of a usual plant, for the pictures of far away. */
const ASPECT = [0.5, 0.45, 0.5, 0.26, 0.72, 0.85, 0.36, 1.1, 0.9, 1];
/** Grass is not drawn from far away: the ground has its colour. */
const FAR = Array.from({ length: VEG_GROUP_COUNT }, (_, g) => g !== VegGroup.Grass);
/** Work for one frame while the look is being prepared (ms). */
const WORK_MS = 6;
/** Burning or glowing at most this long (GLOW in plantsGlsl.ts). */
const GLOWS_S = 420;
const LIMITS: Record<'low' | 'medium' | 'high', PlanLimits> = {
  high: { close: 170, simple: 1600 },
  medium: { close: 90, simple: 900 },
  low: { close: 40, simple: 450 },
};

const linear = (hex: string): THREE.Color => {
  const c = hexToRgb(hex);
  return new THREE.Color(srgbToLinear(c[0]), srgbToLinear(c[1]), srgbToLinear(c[2]));
};

export class TreesLook implements Look {
  readonly ids: readonly LookId[] = ['g15'];
  readonly group = new THREE.Group();
  private on = false;
  private work: Generator<boolean, void> | null = null;
  private done = false;
  private readonly u: Record<string, THREE.IUniform> = {};
  private leaf: THREE.DataTexture | null = null;
  private readonly close: THREE.BufferGeometry[] = [];
  private readonly simple: THREE.BufferGeometry[] = [];
  private readonly card = new THREE.PlaneGeometry(1, 1);
  private camera: THREE.Camera | null = null;
  private pictures: PlantPictures | null = null;
  private meshes: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>[] = [];
  private readonly materials: THREE.ShaderMaterial[] = [];
  private lists: number[][] = [];
  /** The camera that the lists on the graphics card were made for. */
  private readonly sight = new THREE.Matrix4();
  private planned: { serial: number; at: THREE.Vector3; px: number; vex: number; when: number } | null = null;
  /** For the measuring page. */
  readonly counts = { close: 0, simple: 0, far: 0, triangles: 0 };

  constructor(private readonly inside: SceneInside, private readonly store: PlantStore, private readonly tier: 'low' | 'medium' | 'high' = 'high') {
    this.group.name = 'look-plants';
    this.group.visible = false;
  }

  /** The sheet of leaves of today's trees (src/render/treeTextures.ts), made only when the look is first used. */
  private static leaves(): THREE.DataTexture {
    const img = leafAtlas();
    const t = new THREE.DataTexture(img.mips[0]!.data as Uint8Array<ArrayBuffer>, img.width, img.height, THREE.RGBAFormat, THREE.UnsignedByteType);
    t.mipmaps = img.mips.map((m) => ({ data: m.data as Uint8Array<ArrayBuffer>, width: m.width, height: m.height }));
    t.minFilter = THREE.LinearMipmapLinearFilter;
    t.magFilter = THREE.LinearFilter;
    t.anisotropy = 4;
    t.needsUpdate = true;
    return t;
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on.has('g15');
  }

  /** The other styles of today's trees are for reading values: they stay as they are (rule 3). */
  private get natural(): boolean {
    return this.inside.vegetation?.style === 'natural';
  }

  replaces(): readonly TodayPart[] {
    return this.natural ? ['trees'] : [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (!this.on || !this.inside.vegetation) return false;
    if (!this.store.update(this.inside)) return false;
    this.camera = camera;
    const light = lightOf(this.inside);
    if (!light) return false;
    this.share(light);
    this.share(this.inside.vegetation.uniforms, ['uPxPerRad', 'uNearFade', 'uTopFade', 'uSway', 'uWindDir', 'uSwayAmp', 'uThinStart']);
    if (this.done) return true;
    // A few milliseconds for each frame: today's trees stand until all of it is there.
    this.work ??= this.make(renderer, camera);
    const until = performance.now() + WORK_MS;
    do {
      const next = this.work.next();
      if (next.done) this.done = true;
      else if (next.value) break;
    } while (!this.done && performance.now() < until);
    return this.done;
  }

  /** The uniforms of the scene are read, never written: a new scenario brings new ones. */
  private share(from: Record<string, THREE.IUniform>, names = Object.keys(from)): void {
    for (const k of names) (this.u[k] ??= { value: null }).value = from[k]!.value;
  }

  /** Everything that is made once, in pieces. True: wait for the next frame. */
  private *make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): Generator<boolean, void> {
    this.leaf = TreesLook.leaves();
    yield false;
    for (let g = 0; g < VEG_GROUP_COUNT; g++) {
      this.close.push(geometryOf(plantMesh(g, 0)));
      yield false;
      this.simple.push(geometryOf(plantMesh(g, 1)));
      yield false;
    }
    this.pictures = new PlantPictures(FAR.flatMap((yes, g) => (yes ? [{ geometry: this.close[g]!, aspect: ASPECT[g]! }] : [])), this.leaf);
    let kind = 0;
    for (let g = 0; g < VEG_GROUP_COUNT; g++) {
      const own = { uBarkCol: { value: BARK[g]!.map(linear) }, uLow: { value: isLow(g) ? 1 : 0 } };
      const near = this.material(PLANT_VERT, PLANT_FRAG, { ...own, uLeaf: { value: this.leaf } });
      this.mesh(this.close[g]!, near);
      this.mesh(this.simple[g]!, near);
      if (FAR[g]) {
        this.mesh(this.card, this.material(FAR_VERT, FAR_FRAG, { ...own, uTile: { value: this.pictures.tilesOf(kind++) }, uTiles: { value: this.pictures.tiles }, uAspect: { value: ASPECT[g]! }, uPictures: { value: this.pictures.target.texture } }));
      } else this.mesh(this.simple[g]!, near);
    }
    // The pictures for far away are drawn while the shaders of the forest are still being prepared.
    let forest = false;
    let small = false;
    void this.pictures.compile(renderer).then(() => (small = true));
    yield true;
    this.group.visible = true;
    const all = prepareShaders(renderer, new THREE.Scene().add(this.group), camera);
    this.group.visible = false;
    void all.then(() => (forest = true));
    while (!small) yield true;
    while (!this.pictures.step(renderer)) yield true;
    while (!forest) yield true;
  }

  private material(vertexShader: string, fragmentShader: string, own: Record<string, THREE.IUniform>): THREE.ShaderMaterial {
    const m = new THREE.ShaderMaterial({
      vertexShader, fragmentShader, uniforms: { ...this.u, ...this.store.u, ...own }, toneMapped: false, side: THREE.DoubleSide, alphaToCoverage: true,
    }); // prettier-ignore
    this.materials.push(m);
    return m;
  }

  private mesh(base: THREE.BufferGeometry, material: THREE.ShaderMaterial): void {
    const m = new THREE.Mesh(withPlants(base, 1), material);
    m.frustumCulled = false; // each plant is tested in fill() and in the shader
    m.renderOrder = PLANTS_FIRST;
    this.meshes.push(m);
    this.group.add(m);
  }

  /** Before the scene is drawn: the plants of this look are in the scene only while the look is drawn. */
  light(): void {
    if (this.group.parent !== this.inside.scene) this.inside.scene.add(this.group);
    this.group.visible = this.natural && this.inside.vegetation!.group.visible;
    if (this.group.visible) this.fill(this.plan());
  }

  march(): void {
    this.group.visible = false;
  }

  /** New lists when the plants changed, or the eye has moved by a part of the way to what it sees. */
  private plan(): boolean {
    const { store } = this;
    const cam = this.camera!.position;
    const px = this.u.uPxPerRad!.value as number;
    const vex = this.u.uVex!.value as number;
    const now = performance.now();
    const p = this.planned;
    if (p && p.serial === store.serial && p.vex === vex && Math.abs(p.px / px - 1) < 0.1 && (now - p.when < 200 || p.at.distanceTo(cam) < 4)) return false;
    this.planned = { serial: store.serial, at: cam.clone(), px, vex, when: now };
    const lists = planPlants({ count: store.count, places: store.places, kinds: store.kinds, far: FAR, camera: [cam.x, -cam.z, cam.y / vex], vex, pxPerRad: px }, LIMITS[this.tier]);
    this.lists = this.meshes.map((_, i) => lists[Math.floor(i / 3)]![i % 3]!);
    return true;
  }

  /** Gives the graphics card the plants that can be in the picture. */
  private fill(planned: boolean): void {
    const camera = this.camera as THREE.PerspectiveCamera;
    const view = new THREE.Matrix4().copy(camera.matrixWorld).invert();
    const { places, shapes } = this.store;
    const p = camera.projectionMatrix.elements;
    const sight = new THREE.Matrix4().multiplyMatrices(camera.projectionMatrix, view);
    const turned = !sight.equals(this.sight);
    if (!planned && !turned) return;
    this.sight.copy(sight);
    const c = this.counts;
    c.close = c.simple = c.far = c.triangles = 0;
    this.meshes.forEach((m, i) => {
      const list = this.lists[i]!;
      // three.js keeps the number of instances that a geometry was first drawn with: a longer list needs a new one.
      if (m.geometry.getAttribute('aPlant').count < list.length) m.geometry = withPlants(m.geometry, Math.ceil(list.length * 1.5));
      const a = m.geometry.getAttribute('aPlant') as THREE.InstancedBufferAttribute;
      const count = inPicture(list, places, (k) => shapes[k * 4]!, this.u.uVex!.value as number, view.elements, p[0]!, p[5]!, a.array as Float32Array);
      a.clearUpdateRanges();
      a.addUpdateRange(0, count);
      a.needsUpdate = true;
      m.geometry.instanceCount = count;
      m.visible = count > 0;
      c[(['close', 'simple', 'far'] as const)[i % 3]!] += count;
      c.triangles += (count * m.geometry.getIndex()!.count) / 3;
    });
  }

  /** Sways in the wind, or something burns or glows. */
  get moving(): boolean {
    return this.on && this.natural && ((this.inside.vegetation?.animating ?? false) || this.store.latest > (this.u.uTime?.value as number) - GLOWS_S);
  }

  dispose(): void {
    this.group.removeFromParent();
    for (const m of this.meshes) m.geometry.dispose();
    for (const m of this.materials) m.dispose();
    for (const g of [...this.close, ...this.simple, this.card]) g.dispose();
    this.pictures?.dispose();
    this.leaf?.dispose();
  }
}

/** The same mesh with room for a list of plants. */
function withPlants(base: THREE.BufferGeometry, room: number): THREE.InstancedBufferGeometry {
  const g = new THREE.InstancedBufferGeometry();
  for (const [name, a] of Object.entries(base.attributes)) if (name !== 'aPlant') g.setAttribute(name, a);
  g.setIndex(base.getIndex());
  g.setAttribute('aPlant', new THREE.InstancedBufferAttribute(new Float32Array(room), 1));
  g.instanceCount = 0;
  return g;
}

export function geometryOf(m: PlantMesh): THREE.BufferGeometry {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(m.pos, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(m.nor, 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute(m.uv, 2));
  g.setAttribute('aMat', new THREE.Float32BufferAttribute(m.mat, 4));
  g.setIndex(m.idx);
  return g;
}
