/**
 * Draws the undergrowth of J11 [four kinds of country] and J15 [green creeks] (undergrowth.ts) with the shaders of the plants of G15:
 * the same light, the same wind, and it burns when the simulated fire comes to it. Nothing is drawn when the eye is far above the ground.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { fuelOf, groundOf } from '../ground/groundInside';
import type { DampMap } from './country';
import { PLANTS_FIRST } from './groundFirst';
import { lightOf } from './landInside';
import { FIRE_VALUES } from './plantFire';
import { inPicture } from './plantPlan';
import { geometryOf, landSheet, withPlants } from './plantParts';
import { PLANT_FRAG, PLANT_VERT } from './plantsGlsl';
import { PlantTable } from './plantStore';
import type { PlantWind } from './plantWind';
import { fernClump, grassPatch, strapClump, tussock, twigClump } from './smallPlants';
import { undergrowthSteps, type UnderAsk } from './undergrowth';

/** In the order of `Under`. */
const CLUMPS = [fernClump, tussock, twigClump, strapClump, grassPatch] as const;
/** Nearer than this a clump has its close mesh (m). */
const CLOSE_M = 16;
const MOST = 6144;
/** The net is made again when the eye has moved so far (m), and not more often than this (ms). */
const MOVED_M = 3;
const EVERY_MS = 150;
/** So long after the fire came nothing of a low plant is left (s; the times of plantsGlsl.ts). */
const GONE_S = 110;
/** Work for one frame while a new net is made (ms). */
const WORK_MS = 1.5;
const FAR = { high: 1, medium: 0.75, low: 0.5 } as const;
/** As in treesLook.ts. */
const SHARED = ['uPxPerRad', 'uNearFade', 'uTopFade', 'uSway', 'uWindDir', 'uSwayAmp'] as const;

/** The plants around the eye, in the same pictures as those of the forest. */
class NearPlants extends PlantTable {
  private readonly next = { places: new Float32Array(MOST * 4), shapes: new Float32Array(MOST * 4), colours: new Uint8Array(MOST * 4), facts: new Uint8Array(MOST * 4), kinds: new Uint8Array(MOST) };
  private work: Generator<void, number> | null = null;

  ask(ask: UnderAsk): void {
    this.work = undergrowthSteps(ask, this.next);
  }

  get busy(): boolean {
    return this.work !== null;
  }

  /** Works for some milliseconds; the plants before stand until the new ones are complete. True when they are. */
  grow(ms: number): boolean {
    if (!this.work) return false;
    const until = performance.now() + ms;
    let step = this.work.next();
    while (!step.done && performance.now() < until) step = this.work.next();
    if (!step.done) return false;
    this.work = null;
    this.room(MOST);
    const before = this.count;
    this.count = step.value;
    if (before + this.count === 0) return true;
    for (const k of ['places', 'shapes', 'colours', 'facts', 'kinds'] as const) this[k].set(this.next[k]);
    this.changed();
    return true;
  }

  state(inside: SceneInside): void {
    this.burn(inside);
  }
}

export class UndergrowthLook implements Look {
  readonly ids: readonly LookId[] = ['j11', 'j15'];
  readonly group = new THREE.Group();
  private readonly plants = new NearPlants();
  private readonly u: Record<string, THREE.IUniform> = {};
  private on = { country: false, creeks: false };
  private state: 'no' | 'making' | 'compiling' | 'done' = 'no';
  private work: Generator<unknown, THREE.DataTexture> | null = null;
  private material: THREE.ShaderMaterial | null = null;
  private meshes: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>[] = [];
  private lists: number[][] = CLUMPS.flatMap(() => [[], []]);
  private camera: THREE.PerspectiveCamera | null = null;
  private made: { key: string; fuel: unknown; hf: unknown; at: THREE.Vector3; when: number } | null = null;
  private sorted = { fire: -1, time: 0 };
  private readonly sight = new THREE.Matrix4();
  /** For the measuring page. */
  readonly counts = { plants: 0, drawn: 0, triangles: 0 };

  constructor(private readonly inside: SceneInside, private readonly damp: DampMap, wind: PlantWind, private readonly tier: 'low' | 'medium' | 'high' = 'high') {
    this.group.name = 'look-undergrowth';
    Object.assign(this.u, wind.u);
    this.group.visible = false;
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = { country: on.has('j11'), creeks: on.has('j15') };
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    const { inside } = this;
    if (!(this.on.country || this.on.creeks) || !inside.vegetation || !inside.hf) return false;
    const light = lightOf(inside);
    if (!light) return false;
    this.camera = camera as THREE.PerspectiveCamera;
    for (const k of Object.keys(light)) (this.u[k] ??= { value: null }).value = light[k]!.value;
    for (const k of SHARED) (this.u[k] ??= { value: null }).value = inside.vegetation.uniforms[k]!.value;
    if (this.state === 'no') {
      this.state = 'making';
      this.work = landSheet();
    }
    if (this.state === 'making') {
      const next = this.work!.next();
      if (next.done) this.make(renderer, camera, next.value);
    }
    return this.state === 'done';
  }

  private make(renderer: THREE.WebGLRenderer, camera: THREE.Camera, leaf: THREE.DataTexture): void {
    this.state = 'compiling';
    const white = new THREE.Color(1, 1, 1);
    this.material = new THREE.ShaderMaterial({
      vertexShader: PLANT_VERT, fragmentShader: PLANT_FRAG, defines: { UNDERGROWTH: 1 }, toneMapped: false, side: THREE.DoubleSide, alphaToCoverage: true,
      uniforms: { ...this.u, ...this.plants.u, uLeaf: { value: leaf }, uLow: { value: 1 }, uBarkCol: { value: [white, white, white] } },
    }); // prettier-ignore
    for (const clump of CLUMPS) {
      for (const detail of [0, 1] as const) {
        const m = new THREE.Mesh(withPlants(geometryOf(clump(detail)), 256), this.material);
        m.frustumCulled = false; // each plant is tested in light()
        m.renderOrder = PLANTS_FIRST;
        this.meshes.push(m);
        this.group.add(m);
      }
    }
    this.group.visible = true;
    const ready = prepareShaders(renderer, new THREE.Scene().add(this.group), camera);
    this.group.visible = false;
    void ready.then(() => (this.state = 'done'));
  }

  light(): void {
    const { inside } = this;
    if (this.group.parent !== inside.scene) inside.scene.add(this.group);
    const natural = inside.vegetation!.style === 'natural' && inside.vegetation!.group.visible;
    this.group.visible = false;
    if (!natural || this.layerShown) return;
    const fresh = this.grow();
    this.plants.state(inside);
    if (this.plants.count === 0) return;
    this.group.visible = true;
    this.fill(this.sort(fresh));
  }

  march(): void {
    this.group.visible = false;
  }

  /** A coloured layer or the plain ground is on: low plants would hide its colours (rule 3). */
  private get layerShown(): boolean {
    const u = groundOf(this.inside)?.uniforms;
    return ((u?.uOverlayScale?.value as THREE.Vector4 | undefined)?.z ?? 0) >= 0.5 || ((u?.uPlainBase?.value as number | undefined) ?? 0) >= 0.5;
  }

  /** The plants of the place where the eye is now. True when they are new. */
  private grow(): boolean {
    const { inside, on } = this;
    const fuel = fuelOf(inside)!;
    const hf = inside.hf!;
    const at = this.camera!.position;
    const vex = this.u.uVex!.value as number;
    if (on.creeks) this.damp.update(fuel, inside.snap?.moisture ?? null);
    const key = [on.country, on.creeks && this.damp.serial, vex].join();
    const now = performance.now();
    const m = this.made;
    const { plants } = this;
    const other = !m || m.key !== key || m.fuel !== fuel || m.hf !== hf;
    if (other || (!plants.busy && now - m.when > EVERY_MS && m.at.distanceTo(at) > MOVED_M)) {
      this.made = { key, fuel, hf, at: at.clone(), when: now };
      plants.ask({ eye: [at.x, -at.z, at.y / vex], fuel, damp: on.creeks ? this.damp.cells : null, all: on.country, height: (x, y) => hf.heightAt(x, y), far: FAR[this.tier] });
    }
    // A picture drawn out of turn (a test, a saved picture) shows everything.
    const done = plants.grow(inside.measuring ? WORK_MS : Infinity);
    if (plants.busy) setTimeout(() => (inside.dirty = true), 16);
    if (done) this.counts.plants = plants.count;
    return done;
  }

  /** The lists for the meshes, new when the plants, their fire or the direction of time have changed. Plants that have burnt away are left out. */
  private sort(fresh: boolean): boolean {
    const { plants } = this;
    const time = this.u.uTime!.value as number;
    if (!fresh && this.sorted.fire === plants.fireSerial && time >= this.sorted.time) return false;
    this.sorted = { fire: plants.fireSerial, time };
    const at = this.camera!.position;
    const vex = this.u.uVex!.value as number;
    for (const l of this.lists) l.length = 0;
    for (let i = 0; i < plants.count; i++) {
      if (plants.fire[i * FIRE_VALUES]! < time - GONE_S) continue;
      const d = Math.hypot(plants.places[i * 4]! - at.x, plants.places[i * 4 + 1]! + at.z, plants.places[i * 4 + 2]! * vex - at.y);
      this.lists[plants.kinds[i]! * 2 + (d < CLOSE_M ? 0 : 1)]!.push(i);
    }
    return true;
  }

  /** Gives the graphics card the plants that can be in the picture. */
  private fill(fresh: boolean): void {
    const camera = this.camera!;
    const sight = new THREE.Matrix4().multiplyMatrices(camera.projectionMatrix, camera.matrixWorldInverse.copy(camera.matrixWorld).invert());
    if (!fresh && sight.equals(this.sight)) return;
    this.sight.copy(sight);
    const p = camera.projectionMatrix.elements;
    const { places, shapes } = this.plants;
    const c = this.counts;
    c.drawn = c.triangles = 0;
    this.meshes.forEach((m, k) => {
      const list = this.lists[k]!;
      if (m.geometry.getAttribute('aPlant').count < list.length) m.geometry = withPlants(m.geometry, Math.ceil(list.length * 1.5));
      const a = m.geometry.getAttribute('aPlant') as THREE.InstancedBufferAttribute;
      const count = inPicture(list, places, (i) => shapes[i * 4]! * 3, this.u.uVex!.value as number, camera.matrixWorldInverse.elements, p[0]!, p[5]!, a.array as Float32Array);
      a.clearUpdateRanges();
      a.addUpdateRange(0, count);
      a.needsUpdate = true;
      m.geometry.instanceCount = count;
      m.visible = count > 0;
      c.drawn += count;
      c.triangles += (count * m.geometry.getIndex()!.count) / 3;
    });
  }

  get moving(): boolean {
    return this.plants.count > 0 && (this.on.country || this.on.creeks) && (this.inside.vegetation?.animating ?? false);
  }

  dispose(): void {
    this.group.removeFromParent();
    for (const m of this.meshes) m.geometry.dispose();
    (this.material?.uniforms.uLeaf!.value as THREE.Texture | undefined)?.dispose();
    this.material?.dispose();
    this.plants.dispose();
  }
}
