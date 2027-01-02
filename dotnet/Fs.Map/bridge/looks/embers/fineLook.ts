/**
 * G13 [ember storm], J8 [embers along the ground] and J10 [embers over the edge]: fine embers that are decoration, where the
 * simulation has flames, embers and wind for them (fineEmbers.ts). LOOKS.md lists what comes from the simulation.
 */
import * as THREE from 'three';
import { prepareShaders } from '../prepare';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, LookFrame, TodayPart } from '../lookTypes';
import { hasStyle, type LookId } from '../looks';
import { Batch, fillScreen, ORDER, PATH_PARTS, screenUniforms } from './batch';
import { EMBER_FRAG, FINE_VERT } from './emberGlsl';
import { EmberPaths, STRIDE, type Wind } from './emberPaths';
import { coarse, edgeSeeds, groundSeeds, type Seeds, stormSeeds } from './fineEmbers';

/** The eye has to move this far (m) before the fine embers are chosen again around it, and not sooner than after this time (s). */
const MOVED = 25;
const NOT_BEFORE_S = 0.5;

interface Kind {
  readonly id: LookId;
  readonly paths: EmberPaths;
  readonly batch: Batch;
  readonly u: Record<string, THREE.IUniform>;
}

export class FineLook implements Look {
  readonly ids: readonly LookId[] = ['g13', 'j8', 'j10'];
  private on: ReadonlySet<LookId> = new Set();
  private readonly u = screenUniforms();
  private readonly kinds: readonly Kind[];
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private seen: { snap: unknown; hf: unknown; from: number; key: string; x: number; y: number; clock: number } | null = null;
  private wind: { of: unknown; read: Wind } | null = null;
  private shown = false;

  constructor(view: Record<string, THREE.IUniform>) {
    const kind = (id: LookId, name: string, n: number, paths: EmberPaths): Kind => {
      const u = { uKind: { value: n }, uSwitch: { value: 0 } };
      return { id, paths, u, batch: new Batch(name, FINE_VERT, EMBER_FRAG, { ...view, ...this.u, ...u }, STRIDE, PATH_PARTS, true, ORDER + 0.05) };
    };
    this.kinds = [kind('g13', 'g13 storm', 0, new EmberPaths(1.5, 12)), kind('j8', 'j8 ground', 1, new EmberPaths(0)), kind('j10', 'j10 edge', 2, new EmberPaths(1.5))];
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = new Set(on);
    for (const k of this.kinds) if (!on.has(k.id)) k.batch.mesh.visible = false;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      for (const k of this.kinds) scene.add(new THREE.Mesh(k.batch.mesh.geometry, k.batch.mesh.material));
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.compiling === 'done';
  }

  private seeds(id: LookId, inside: SceneInside, eye: [number, number], heightAt: (x: number, y: number) => number): Seeds {
    const { fire, embers, layers } = inside.snap!;
    const from = Math.min(inside.timeFrom, inside.timeTo);
    const air = embers ?? { count: 0, data: new Float32Array(0) };
    if (id === 'g13') return stormSeeds(fire, air, from, inside.timeTo, eye, heightAt);
    if (id === 'j8') return groundSeeds(layers?.landing, fire, this.wind?.read ?? null, eye, heightAt);
    return edgeSeeds(fire, air, this.wind?.read ?? null, from, inside.timeTo, eye, heightAt);
  }

  march(frame: LookFrame): void {
    const { inside, clock } = frame;
    const { x, y } = frame.view.uCameraPlace!.value as THREE.Vector3;
    const key = this.kinds.filter((k) => this.on.has(k.id)).map((k) => k.id).join(); // prettier-ignore
    const s = this.seen;
    const other = s?.snap !== inside.snap || s?.hf !== inside.hf || s?.from !== inside.timeFrom || s?.key !== key;
    if (inside.snap && (other || (Math.hypot(x - s.x, y - s.y) > MOVED && clock - s.clock > NOT_BEFORE_S))) {
      const { hf, sampler } = inside;
      const heightAt = (a: number, b: number): number => hf?.heightAt(a, b) ?? 0;
      if (this.wind?.of !== sampler) this.wind = sampler ? { of: sampler, read: coarse((a, b, z, above, out) => void sampler.wind(a, b, z, above, out)) } : null;
      // After a jump in time or place the old flights end at once.
      const jump = !s || s.hf !== inside.hf || Math.hypot(x - s.x, y - s.y) > 400 || (other && inside.timeFrom === inside.timeTo);
      for (const k of this.kinds) {
        if (k.batch.mesh.parent !== inside.scene) inside.scene.add(k.batch.mesh);
        if (!this.on.has(k.id)) continue;
        const seeds = this.seeds(k.id, inside, [x, y], heightAt);
        k.paths.set(seeds, this.wind?.read ?? null, heightAt, clock, jump, seeds.lift);
        k.batch.load(k.paths.data, k.paths.count);
        k.u.uSwitch!.value = k.paths.switchAt;
      }
      this.seen = { snap: inside.snap, hf: inside.hf, from: inside.timeFrom, key, x, y, clock };
    }
    fillScreen(this.u, frame, hasStyle(this.on, 'smoke'));
    const share = Math.min(1, Math.pow(2 * frame.detail.scale, 1.3));
    for (const k of this.kinds) k.batch.show(this.on.has(k.id) && inside.layers.embers !== false, share);
    this.shown = this.kinds.some((k) => k.batch.mesh.visible);
  }

  get moving(): boolean {
    return this.shown;
  }

  /** For tests and the measuring page: fine embers of each kind at the finest detail. */
  facts(): Record<string, number> {
    return Object.fromEntries(this.kinds.map((k) => [k.id, this.on.has(k.id) ? k.paths.simulated : 0]));
  }

  dispose(): void {
    for (const k of this.kinds) k.batch.dispose();
  }
}
