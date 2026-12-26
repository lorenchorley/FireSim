/**
 * G5 [light from the fire]: the flames light the ground and the trees from the side where they are, and a ridge between them and a
 * place keeps it dark. Worked out once for a snapshot into a small picture of the ground (fireLightGlsl.ts), in parts over a few
 * frames. It stands in for today's `uGlow`, so everything that reads today's light of the fire follows it.
 */
import * as THREE from 'three';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFrame } from '../lookTypes';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { fireLamps, lightPlace, mapSides, MOST_LAMPS } from './fireLamps';
import { LAMPS_FRAG, LIGHT_MIX_FRAG, litTreeText } from './fireLightGlsl';

const SIZE = 320;
/** The new light is worked out in so many parts, one in a frame. */
const PARTS = 8;
/** Seconds in which the shown light goes most of the way to the new one. */
const FOLLOW_S = 0.45;

export class FireLight {
  readonly lit: THREE.IUniform = { value: 0 };
  lamps = 0;
  private readonly lampsMaterial: THREE.RawShaderMaterial;
  private readonly mixMaterial: THREE.RawShaderMaterial;
  private readonly fresh = target();
  private shown = target();
  private spare = target();
  private readonly freshPlace = new THREE.Vector4(0, 0, 1, 1);
  private readonly shownPlace = new THREE.Vector4(0, 0, 1, 1);
  /** Parts of the new light that are still to do; then seconds until the shown one has arrived. */
  private todo = 0;
  private left = 0;
  private has = false;
  private seen: SimSnapshot | null = null;
  private readonly trees = new Map<THREE.Material, THREE.ShaderMaterial>();
  private treeText: { vert: string; frag: string } | null = null;
  /** Our own tree materials, and whether their program is prepared: until then the trees keep today's. */
  private readonly ours = new Set<THREE.Material>();
  private treesReady: 'no' | 'yes' | 'done' = 'no';
  private today: { texture: unknown; place: THREE.Vector4 } | null = null;
  /** Today's picture for the trees: crowns thin out where it says that flames are near, not where our light reaches. */
  private readonly near: THREE.IUniform = { value: null };
  private readonly nearPlace: THREE.IUniform<THREE.Vector4> = { value: new THREE.Vector4(0, 0, 1, 1) };

  constructor(private readonly inside: SceneInside, private readonly view: Record<string, THREE.IUniform>) {
    const list = (): THREE.Vector4[] => Array.from({ length: MOST_LAMPS }, () => new THREE.Vector4());
    const v = (value: unknown): THREE.IUniform => ({ value });
    const pass = (fragmentShader: string, uniforms: Record<string, THREE.IUniform>): THREE.RawShaderMaterial =>
      new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader, uniforms, depthTest: false, depthWrite: false });
    this.lampsMaterial = pass(LAMPS_FRAG, { ...view, uLampA: v(list()), uLampB: v(list()), uLampCount: v(0), uLightPlace: v(this.freshPlace), uMapSides: v(new THREE.Vector4()) });
    this.mixMaterial = pass(LIGHT_MIX_FRAG, { uShown: v(null), uNew: v(this.fresh.texture), uShownPlace: v(this.shownPlace), uLightPlace: v(this.freshPlace), uPart: v(1) });
  }

  /** What has to be prepared before the first frame. */
  objects(): THREE.Object3D[] {
    const flat = new THREE.PlaneGeometry(2, 2);
    return [new THREE.Mesh(flat, this.lampsMaterial), new THREE.Mesh(flat, this.mixMaterial)];
  }

  /** The trees come later than the ground: their program is prepared when the first of them stands there. */
  prepareTrees(renderer: THREE.WebGLRenderer, camera: THREE.Camera): void {
    const first = this.treesReady === 'no' ? this.treeMeshes()[0] : undefined;
    if (!first) return;
    this.treesReady = 'yes';
    const scene = new THREE.Scene();
    scene.add(new THREE.Mesh(first.geometry, this.litTree(first.material as THREE.ShaderMaterial)));
    void prepareShaders(renderer, scene, camera).then(() => {
      this.treesReady = 'done';
      this.inside.dirty = true;
    });
  }

  /** Before each frame: our light in place of today's, once there is one, and the trees that take it from one side. */
  putIn(uniforms: Record<string, THREE.IUniform>): void {
    // Today's trees would lose their crowns in our light: it waits until our trees are ready.
    if (!this.has || this.treesReady === 'yes') return;
    const { uGlow, uGlowXf } = uniforms as { uGlow: THREE.IUniform; uGlowXf: THREE.IUniform<THREE.Vector4> };
    if (uGlow.value !== this.shown.texture) {
      // Today's code writes both at each snapshot. What it wrote is kept for the way back.
      if (uGlow.value !== this.spare.texture) {
        this.today = { texture: uGlow.value, place: uGlowXf.value.clone() };
        this.near.value = uGlow.value;
        this.nearPlace.value.copy(uGlowXf.value);
      }
      uGlow.value = this.shown.texture;
    }
    uGlowXf.value.copy(this.shownPlace);
    this.lit.value = 1;
    if (this.treesReady === 'done') for (const m of this.treeMeshes()) m.material = this.litTree(m.material as THREE.ShaderMaterial);
  }

  putBack(uniforms: Record<string, THREE.IUniform> | undefined): void {
    this.lit.value = 0;
    if (uniforms && this.today && (uniforms.uGlow!.value === this.shown.texture || uniforms.uGlow!.value === this.spare.texture)) {
      uniforms.uGlow!.value = this.today.texture;
      (uniforms.uGlowXf!.value as THREE.Vector4).copy(this.today.place);
    }
    this.today = null;
    const back = new Map([...this.trees].map(([today, lit]) => [lit as THREE.Material, today]));
    this.inside.vegetation?.group.traverse((o) => {
      const today = o instanceof THREE.Mesh ? back.get(o.material as THREE.Material) : undefined;
      if (today) (o as THREE.Mesh).material = today;
    });
  }

  /** After the scene is drawn: a part of the new light. It is seen from the next frame on. */
  step({ inside, dt, pass }: LookFrame): void {
    const { snap, hf } = inside;
    if (snap && hf && snap !== this.seen && this.todo === 0) {
      this.seen = snap;
      this.load(snap, hf);
    }
    const still = inside.heldStill || inside.motionQuery?.matches === true;
    for (let n = still ? this.todo : Math.min(1, this.todo); n > 0; n--) {
      const row = Math.round((SIZE * (PARTS - this.todo)) / PARTS);
      this.fresh.scissor.set(0, row, SIZE, Math.round((SIZE * (PARTS - this.todo + 1)) / PARTS) - row);
      pass(this.lampsMaterial, this.fresh);
      if (--this.todo === 0) this.left = 6 * FOLLOW_S;
    }
    if (this.todo > 0 || this.left <= 0) return;
    const u = this.mixMaterial.uniforms;
    u.uShown!.value = this.shown.texture;
    u.uPart!.value = still || !this.has ? 1 : 1 - Math.exp(-dt / FOLLOW_S);
    pass(this.mixMaterial, this.spare);
    [this.shown, this.spare] = [this.spare, this.shown];
    this.shownPlace.copy(this.freshPlace);
    this.left = still || !this.has ? 0 : this.left - dt;
    this.has = true;
    // A view that holds still draws one more frame, with the light that is ready now.
    if (still) setTimeout(() => (inside.dirty = true), 0);
  }

  private load(snap: SimSnapshot, hf: NonNullable<SceneInside['hf']>): void {
    const lamps = fireLamps(snap.fire, snap.time);
    const u = this.lampsMaterial.uniforms;
    const g = hf.grid;
    this.lamps = lamps.length;
    u.uLampCount!.value = lamps.length;
    const map = [g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, g.nx * g.cellSize, g.ny * g.cellSize] as const;
    if (lamps.length > 0) {
      const place = lightPlace(lamps, map);
      this.freshPlace.set(...place);
      (u.uMapSides!.value as THREE.Vector4).set(...mapSides(place, map));
    }
    lamps.forEach((l, i) => {
      const up = 0.5 * l.tall;
      const long = Math.max(1, Math.hypot(l.bx - l.ax, l.by - l.ay));
      (u.uLampA!.value as THREE.Vector4[])[i]!.set(l.ax, l.ay, hf.heightAt(l.ax, l.ay) + up, l.tall);
      (u.uLampB!.value as THREE.Vector4[])[i]!.set(l.bx, l.by, hf.heightAt(l.bx, l.by) + up, l.area / long);
    });
    this.todo = PARTS;
  }

  /** Today's tree meshes that carry today's material. */
  private treeMeshes(): THREE.Mesh[] {
    const found: THREE.Mesh[] = [];
    this.inside.vegetation?.group.traverse((o) => {
      if (o instanceof THREE.Mesh && o.material instanceof THREE.ShaderMaterial && o.material.uniforms.uGlow && !this.ours.has(o.material)) found.push(o);
    });
    return found;
  }

  /** The same tree with our text. It shares every value with today's; all of them are one program on the card. */
  private litTree(today: THREE.ShaderMaterial): THREE.ShaderMaterial {
    let m = this.trees.get(today);
    if (!m) {
      this.treeText ??= litTreeText();
      m = new THREE.ShaderMaterial({
        vertexShader: this.treeText.vert, fragmentShader: this.treeText.frag, uniforms: { ...today.uniforms, uFireLit: this.lit, uMove: this.view.uClock!, uFlNear: this.near, uFlNearXf: this.nearPlace },
        toneMapped: today.toneMapped, side: today.side, alphaToCoverage: today.alphaToCoverage,
        polygonOffset: today.polygonOffset, polygonOffsetFactor: today.polygonOffsetFactor, polygonOffsetUnits: today.polygonOffsetUnits,
      }); // prettier-ignore
      this.trees.set(today, m);
      this.ours.add(m);
    }
    return m;
  }

  /** A new scenario: other trees, another ground. */
  forget(): void {
    for (const m of this.trees.values()) m.dispose();
    this.trees.clear();
    this.ours.clear();
    this.treesReady = 'no';
    this.seen = null;
    this.has = false;
    this.todo = this.left = 0;
  }

  dispose(): void {
    this.forget();
    for (const t of [this.fresh, this.shown, this.spare]) t.dispose();
    this.lampsMaterial.dispose();
    this.mixMaterial.dispose();
  }
}

function target(): THREE.WebGLRenderTarget {
  const t = new THREE.WebGLRenderTarget(SIZE, SIZE, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter, depthBuffer: false });
  t.scissorTest = true;
  return t;
}
