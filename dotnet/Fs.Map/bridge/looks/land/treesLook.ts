/**
 * G15 [trees that burn], with the black trunks of H17: plants of its own in place of today's, at the places and with the kinds of
 * today's placement. Whether a plant is green, burning, brown or black comes from the simulated fire on the ground under it
 * (plantFire.ts). With J11 [four kinds of country] and J15 [green creeks] country.ts says which model stands for a plant.
 * What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import type { FuelMap } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { VegGroup, VEG_GROUP_COUNT } from '../../../../../src/render/vegetationPlacement';
import { fuelOf } from '../ground/groundInside';
import { cellAt, Country, countryOf, greener, modelOf, type DampMap } from './country';
import { lightOf } from './landInside';
import { MODELS } from './plantModels';
import { withPlants } from './plantParts';
import { inPicture, planPlants, type PlanLimits } from './plantPlan';
import { PlantStock, type PlantDrawn } from './plantStock';
import type { PlantStore } from './plantStore';

const FAR = MODELS.map((m) => m.far);
/** Work for one frame while the look is being prepared (ms). */
const WORK_MS = 6;
/** Burning or glowing at most this long (GLOW in plantsGlsl.ts). */
const GLOWS_S = 420;
const LIMITS: Record<'low' | 'medium' | 'high', PlanLimits> = {
  high: { close: 170, simple: 1600 },
  medium: { close: 90, simple: 900 },
  low: { close: 40, simple: 450 },
};

export class TreesLook implements Look {
  readonly ids: readonly LookId[] = ['g15'];
  readonly group = new THREE.Group();
  private on = false;
  private country = false;
  private creeks = false;
  private readonly u: Record<string, THREE.IUniform> = {};
  private usual: PlantStock | null = null;
  private more: PlantStock | null = null;
  private camera: THREE.Camera | null = null;
  private meshes: PlantDrawn[] = [];
  private lists: number[][] = [];
  /** The model of each plant, and what it was chosen for. */
  private stands: Uint8Array = new Uint8Array(0);
  private dressed = '';
  private dressedFor: FuelMap | null = null;
  /** The camera that the lists on the graphics card were made for. */
  private readonly sight = new THREE.Matrix4();
  private planned: { serial: number; dressed: string; at: THREE.Vector3; px: number; vex: number; when: number } | null = null;
  /** For the measuring page. */
  readonly counts = { close: 0, simple: 0, far: 0, triangles: 0 };

  constructor(private readonly inside: SceneInside, private readonly store: PlantStore, private readonly damp: DampMap, private readonly tier: 'low' | 'medium' | 'high' = 'high') {
    this.group.name = 'look-plants';
    this.group.visible = false;
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on.has('g15');
    this.country = on.has('j11');
    this.creeks = on.has('j15');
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
    // Trees that are hidden (a coloured layer is on) are nothing to wait for: the host would draw frame after frame.
    if (!this.store.update(this.inside)) return !this.inside.vegetation.group.visible;
    this.camera = camera;
    const light = lightOf(this.inside);
    if (!light) return false;
    this.share(light);
    this.share(this.inside.vegetation.uniforms, ['uPxPerRad', 'uNearFade', 'uTopFade', 'uSway', 'uWindDir', 'uSwayAmp', 'uThinStart']);
    // A few milliseconds for each frame: today's trees stand until all of it is there.
    this.usual ??= new PlantStock(MODELS.slice(0, VEG_GROUP_COUNT), { ...this.u, ...this.store.u });
    if (!this.usual.step(renderer, camera, WORK_MS)) return false;
    if (this.country || this.creeks) {
      // The plants of J11 and J15 come when they are ready; the others stand until then.
      this.more ??= new PlantStock(MODELS.slice(VEG_GROUP_COUNT), { ...this.u, ...this.store.u });
      if (!this.more.step(renderer, camera, WORK_MS)) setTimeout(() => (this.inside.dirty = true), 16);
    }
    return true;
  }

  /** The uniforms of the scene are read, never written: a new scenario brings new ones. */
  private share(from: Record<string, THREE.IUniform>, names = Object.keys(from)): void {
    for (const k of names) (this.u[k] ??= { value: null }).value = from[k]!.value;
  }

  /** Chooses the model of each plant and its colour, when the plants, the switches or the damp have changed. */
  private dress(): void {
    const { store, damp, inside } = this;
    const fuel = fuelOf(inside);
    const more = this.more?.done === true && fuel !== null;
    const country = this.country && more;
    const creeks = this.creeks && more;
    if (creeks) damp.update(fuel, inside.snap?.moisture ?? null);
    const key = [store.serial, country, creeks && damp.serial].join();
    if (key === this.dressed && (fuel === this.dressedFor || !(country || creeks))) return;
    const wasGreen = this.dressed.length > 0 && !this.dressed.endsWith('false');
    const newPlants = !this.dressed.startsWith(`${store.serial},`);
    this.dressed = key;
    this.dressedFor = fuel;
    this.stands = store.kinds.slice();
    if (!country && !creeks) {
      if (wasGreen && !newPlants) store.recolour(null);
      return;
    }
    const cells = new Int32Array(store.count);
    for (let i = 0; i < store.count; i++) {
      const k = (cells[i] = cellAt(fuel!, store.places[i * 4]!, store.places[i * 4 + 1]!));
      if (k < 0) continue;
      const wet = creeks ? damp.cells[k]! : 0;
      const chance = (store.shapes[i * 4 + 1]! * 61.7 + store.shapes[i * 4 + 2]! * 7.3) % 1;
      // With J15 alone only the damp places change.
      const where = country ? countryOf(fuel!.type[k]!) : Country.Other;
      if (country || wet > 0) this.stands[i] = modelOf(store.kinds[i]! as VegGroup, where, wet, chance);
    }
    if (creeks) store.recolour((i, out, at) => cells[i]! >= 0 && damp.cells[cells[i]!]! > 0 && greener(out, at, damp.cells[cells[i]!]!));
    else if (wasGreen && !newPlants) store.recolour(null);
  }

  /** Before the scene is drawn: the plants of this look are in the scene only while the look is drawn. */
  light(): void {
    if (this.group.parent !== this.inside.scene) this.inside.scene.add(this.group);
    this.group.visible = this.natural && this.inside.vegetation!.group.visible;
    if (!this.group.visible) return;
    for (const stock of [this.usual!, this.more]) {
      if (!stock?.done || stock.group.parent === this.group) continue;
      this.group.add(stock.group);
      stock.group.visible = true;
      this.meshes = [...this.usual!.meshes, ...(this.more?.done ? this.more.meshes : [])];
      this.planned = null;
    }
    this.dress();
    this.fill(this.plan());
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
    if (p && p.serial === store.serial && p.dressed === this.dressed && p.vex === vex && Math.abs(p.px / px - 1) < 0.1 && (now - p.when < 200 || p.at.distanceTo(cam) < 4)) return false;
    this.planned = { serial: store.serial, dressed: this.dressed, at: cam.clone(), px, vex, when: now };
    const lists = planPlants({ count: store.count, places: store.places, kinds: this.stands, far: FAR, camera: [cam.x, -cam.z, cam.y / vex], vex, pxPerRad: px }, LIMITS[this.tier]);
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
    this.usual?.dispose();
    this.more?.dispose();
  }
}
