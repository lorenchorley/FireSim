/**
 * G12 [glowing embers], H11 [embers that fly far] and J9 [small fires join]: objects of their own in the scene, drawn after the smoke.
 * The numbers come from the simulation through emberPaths.ts and smallFires.ts. What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import { prepareShaders } from '../prepare';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, LookFrame, TodayPart } from '../lookTypes';
import { hasStyle, type LookId } from '../looks';
import { Batch, fillScreen, ORDER, PATH_PARTS, screenUniforms } from './batch';
import { EMBER_FRAG, EMBER_VERT, FLIGHT_VERT, MARK_FRAG, MARK_VERT } from './emberGlsl';
import { EmberPaths, STRIDE } from './emberPaths';
import { FLIGHT_STRIDE, flights, MARK_STRIDE, marks } from './smallFires';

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
    this.u = { ...screenUniforms(), uSwitch: v(0), uPart: v(1), uLandings: v(false), uLights: v(false) };
    const all = { ...view, ...this.u };
    this.embers = new Batch('g12 embers', EMBER_VERT, EMBER_FRAG, all, STRIDE, PATH_PARTS, true, ORDER + 0.1);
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
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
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
    const { inside } = frame;
    const { layers } = inside;
    const s = this.seen;
    if (inside.snap && (s?.snap !== inside.snap || s.hf !== inside.hf || s.from !== inside.timeFrom)) {
      this.seen = { snap: inside.snap, hf: inside.hf, from: inside.timeFrom };
      this.data(inside, inside.snap, frame.clock);
    }
    fillScreen(this.u, frame, hasStyle(this.on, 'smoke'));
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
