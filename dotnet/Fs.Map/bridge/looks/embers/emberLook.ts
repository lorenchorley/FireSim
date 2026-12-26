/**
 * G12 [glowing embers], H11 [embers that fly far] and J9 [small fires join]: objects of their own in the scene, drawn after the smoke.
 * The numbers come from the simulation through emberPaths.ts and smallFires.ts. What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { EMBER_FRAG, EMBER_VERT, FLIGHT_VERT, MARK_FRAG, MARK_VERT } from './emberGlsl';
import { EmberPaths, STRIDE } from './emberPaths';
import { FLIGHT_STRIDE, flights, MARK_STRIDE, marks } from './smallFires';

/** Over the smoke, under arrows and names (OVER_ORDER in lookHost.ts). */
const ORDER = 9;

export class EmberLook implements Look {
  readonly ids: readonly LookId[] = ['g12', 'h11', 'j9'];
  private on: ReadonlySet<LookId> = new Set();
  private readonly paths = new EmberPaths();
  private readonly u: Record<string, THREE.IUniform>;
  private readonly embers: Batch;
  private readonly flying: Batch;
  private readonly marks: Batch;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private seen: { snap: unknown; hf: unknown; from: number } | null = null;
  private shown = false;
  private lights = 0;

  constructor(view: Record<string, THREE.IUniform>) {
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = { uScreen: v(new THREE.Vector2(1, 1)), uPxPerRad: v(1000), uDot: v(1), uSmokeHides: v(false), uSwitch: v(0), uPart: v(1), uLandings: v(false), uLights: v(false) };
    const all = { ...view, ...this.u };
    this.embers = new Batch('g12 embers', EMBER_VERT, EMBER_FRAG, all, STRIDE, [['aNow', 4], ['aNowWay', 3], ['aNowTurn', 3], ['aOld', 4], ['aOldWay', 3], ['aOldTurn', 3], ['aLife', 2]], true, ORDER + 0.1);
    this.flying = new Batch('h11 flights', FLIGHT_VERT, EMBER_FRAG, all, FLIGHT_STRIDE, [['aFrom', 4], ['aTo', 4], ['aWhen', 4]], true, ORDER + 0.2);
    this.marks = new Batch('j9 marks', MARK_VERT, MARK_FRAG, all, MARK_STRIDE, [['aFrom', 4], ['aTo', 4], ['aWhen', 4]], false, ORDER);
  } // prettier-ignore

  setOn(on: ReadonlySet<LookId>): void {
    this.on = new Set(on);
    if (!this.ids.some((id) => on.has(id))) for (const b of this.batches()) b.mesh.visible = false;
  }

  replaces(on: ReadonlySet<LookId>): readonly TodayPart[] {
    return on.has('g12') ? ['embers'] : [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      for (const b of this.batches()) scene.add(new THREE.Mesh(b.mesh.geometry, b.mesh.material));
      void renderer.compileAsync(scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.compiling === 'done';
  }

  /** A new snapshot, or a new scenario. */
  private data(inside: SceneInside, snap: SimSnapshot, clock: number): void {
    if (this.embers.mesh.parent !== inside.scene) for (const b of this.batches()) inside.scene.add(b.mesh);
    const { hf, sampler } = inside;
    const heightAt = (x: number, y: number): number => hf?.heightAt(x, y) ?? 0;
    const from = Math.min(inside.timeFrom, inside.timeTo);
    const to = inside.timeTo;
    const first = this.paths.count === 0;
    this.paths.set(snap.embers ?? { count: 0, data: new Float32Array(0) }, sampler ? (x, y, z, above, out) => void sampler.wind(x, y, z, above, out) : null, heightAt, clock, first || from === to);
    this.embers.load(this.paths.data, this.paths.count);
    const spots = snap.spotFires ?? [];
    const flown = flights(spots, to, heightAt);
    this.flying.load(flown, flown.length / FLIGHT_STRIDE);
    const put = marks(spots, snap.fire, from, to, heightAt);
    this.marks.load(put, put.length / MARK_STRIDE);
    this.lights = put.length / MARK_STRIDE;
  }

  march(frame: LookFrame): void {
    const { inside, camera } = frame;
    const { layers } = inside;
    const s = this.seen;
    if (inside.snap && (s?.snap !== inside.snap || s.hf !== inside.hf || s.from !== inside.timeFrom)) {
      this.seen = { snap: inside.snap, hf: inside.hf, from: inside.timeFrom };
      this.data(inside, inside.snap, frame.clock);
    }
    (this.u.uScreen!.value as THREE.Vector2).set(frame.width, frame.height);
    this.u.uPxPerRad!.value = 0.5 * frame.height * camera.projectionMatrix.elements[5]!;
    this.u.uDot!.value = (inside.u.uDpr?.value as number | undefined) ?? 1;
    this.u.uSmokeHides!.value = this.on.has('g9') && layers.smoke !== false && frame.fields.smoke !== null;
    this.u.uSwitch!.value = this.paths.switchAt;
    const span = inside.timeTo - inside.timeFrom;
    this.u.uPart!.value = span > 0 ? Math.min(1, Math.max(0, (inside.displayTime - inside.timeFrom) / span)) : 1;
    const embers = layers.embers !== false;
    this.u.uLandings!.value = this.on.has('h11') && embers;
    // While the light from the fire is drawn (G5) the small fires are lamps there: no second light.
    this.u.uLights!.value = this.on.has('j9') && !frame.drawn.has('g5') && layers.flames !== false;
    this.embers.show(this.on.has('g12') && embers);
    this.flying.show(this.on.has('h11') && embers);
    this.marks.show(this.u.uLandings!.value === true || this.u.uLights!.value === true);
    this.shown = this.batches().some((b) => b.mesh.visible);
  }

  get moving(): boolean {
    return this.shown;
  }

  /** For tests and the measuring page. */
  facts(): { embers: number; flights: number; marks: number } {
    return { embers: this.paths.simulated, flights: this.flying.count, marks: this.lights };
  }

  private batches(): Batch[] {
    return [this.marks, this.embers, this.flying];
  }

  dispose(): void {
    for (const b of this.batches()) b.dispose();
  }
}

/** One drawing of many small rectangles, with some numbers for each of them. */
class Batch {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.RawShaderMaterial>;
  count = 0;
  private buffer: THREE.InstancedInterleavedBuffer | null = null;

  constructor(name: string, vert: string, frag: string, uniforms: Record<string, THREE.IUniform>, private readonly stride: number, private readonly parts: readonly [string, number][], depthTest: boolean, order: number) {
    const geometry = new THREE.InstancedBufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0], 3));
    geometry.setIndex([0, 1, 2, 0, 2, 3]);
    geometry.instanceCount = 0;
    const material = new THREE.RawShaderMaterial({
      glslVersion: THREE.GLSL3, vertexShader: vert, fragmentShader: frag, uniforms, transparent: true, depthTest, depthWrite: false, side: THREE.DoubleSide,
      blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
    }); // prettier-ignore
    this.mesh = new THREE.Mesh(geometry, material);
    this.mesh.name = name;
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = order;
    this.mesh.visible = false;
    // The host marks what lies over the smoke at the start of a frame; this one can come into the scene later in it.
    this.mesh.layers.mask = 2;
    // Shown for one drawn frame at a time: a frame of today (another look is being prepared) must not have both.
    this.mesh.onAfterRender = () => void (this.mesh.visible = false);
  }

  load(data: Float32Array<ArrayBuffer>, count: number): void {
    this.count = count;
    const g = this.mesh.geometry;
    g.instanceCount = count;
    if (count === 0) return;
    if (this.buffer?.array !== data) {
      // The old buffer is given back with the geometry; the new one gets the same names.
      g.dispose();
      const buffer = new THREE.InstancedInterleavedBuffer(data, this.stride, 1);
      buffer.setUsage(THREE.DynamicDrawUsage);
      let at = 0;
      for (const [name, size] of this.parts) {
        g.setAttribute(name, new THREE.InterleavedBufferAttribute(buffer, size, at));
        at += size;
      }
      this.buffer = buffer;
    } else {
      this.buffer.clearUpdateRanges();
      this.buffer.addUpdateRange(0, count * this.stride);
      this.buffer.needsUpdate = true;
    }
  }

  show(on: boolean): void {
    this.mesh.visible = on && this.count > 0;
  }

  dispose(): void {
    this.mesh.removeFromParent();
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}
