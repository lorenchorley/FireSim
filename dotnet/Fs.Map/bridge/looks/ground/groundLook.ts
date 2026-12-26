/**
 * G16 [burnt ground], J12 [what the fire left], G5 [light from the fire], H17 [the morning after] and J13 [rain on the burnt ground], and G17 [real ground and rock] with H16 [fire at the cliff] of
 * land/realGround.ts: one object, because all change the same ground. Today's ground keeps its mesh,
 * its uniforms and its whole text; the material is changed for one with the text of groundGlsl.ts while a look is on, and put
 * back when it goes off. What is simulated and what is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { RealGround } from '../land/realGround';
import { realGroundText } from '../land/realGroundGlsl';
import { prepareShaders } from '../prepare';
import { burnField } from './burnField';
import { FireLight } from './fireLight';
import { burntGroundText } from './groundGlsl';
import { fuelOf, groundOf, type GroundInside } from './groundInside';
import { threadPlaces, Threads } from './threads';
import { wetField } from './wetField';

export class GroundLook implements Look {
  readonly ids: readonly LookId[] = ['g16', 'j12', 'g5', 'h17', 'j13', 'g17', 'h16'];
  /** It changes the ground and the trees themselves and adds threads of smoke: the picture is not needed. */
  readonly plain = true;
  private on: ReadonlySet<LookId> = new Set();
  /** Today's ground that the material below was made for: a new scenario has a new one. */
  private ground: GroundInside | null = null;
  private material: THREE.ShaderMaterial | null = null;
  private ready = false;
  /** The ground that could not be changed: today's stays, and the message is written once. */
  private brokenGround: unknown = null;
  private readonly fireLight: FireLight;
  /** The snapshot that the pictures below hold. */
  private seen: SimSnapshot | null = null;
  private readonly u: Record<string, THREE.IUniform>;
  private burn: THREE.DataTexture;
  private aux: THREE.DataTexture;
  /** Today's bytes for the trees, while ours stand in for them. */
  private auxToday: unknown = null;
  private readonly real = new RealGround();
  private wet: THREE.DataTexture;
  /** The snapshot whose rain `wet` holds: read only while J13 is on. */
  private wetOf: SimSnapshot | null = null;
  private readonly threads: Threads;
  private burnt = 0;

  constructor(private readonly inside: SceneInside, view: Record<string, THREE.IUniform>) {
    this.burn = bytes(new Uint8Array(4), 1, 1);
    this.aux = bytes(new Uint8Array(4), 1, 1);
    this.u = { uBurn: { value: this.burn }, uBurntOn: { value: 0 }, uLeftOn: { value: 0 }, uMove: view.uClock!, uWetOn: { value: 0 }, ...this.real.u };
    this.threads = new Threads(view.uClock!);
    this.wet = bytes(new Uint8Array(1), 1, 1, THREE.RedFormat);
    this.u.uWet = { value: this.wet };
    this.u.uAfterOn = this.threads.after;
    this.fireLight = new FireLight(inside, view);
    this.u.uFireLit = this.fireLight.lit;
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on;
    this.u.uBurntOn!.value = on.has('g16') ? 1 : 0;
    this.u.uLeftOn!.value = on.has('j12') ? 1 : 0;
    this.u.uWetOn!.value = on.has('j13') ? 1 : 0;
    this.threads.smoke.value = on.has('g16') ? 1 : 0;
    this.threads.after.value = on.has('h17') ? 1 : 0;
    this.real.setOn(on);
    if (!this.ids.some((id) => on.has(id))) this.putBack();
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  get broken(): boolean {
    return this.brokenGround !== null && this.brokenGround === this.inside.terrainLayer;
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.broken) return false;
    try {
      return this.make(renderer, camera);
    } catch (e) {
      this.brokenGround = this.inside.terrainLayer;
      this.putBack();
      console.error(e);
      return false;
    }
  }

  private make(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    const now = groundOf(this.inside);
    if (!now) return false;
    if (this.ground?.mesh !== now.mesh) {
      this.putBack();
      this.material?.dispose();
      this.ground = now;
      this.ready = false;
      this.seen = null;
      this.fireLight.forget();
      const today = now.material;
      const material = new THREE.ShaderMaterial({
        vertexShader: today.vertexShader, fragmentShader: realGroundText(burntGroundText(today.fragmentShader)), defines: { ...today.defines }, uniforms: { ...now.uniforms, ...this.u }, toneMapped: false,
      }); // prettier-ignore
      this.material = material;
      this.threads.share(now.uniforms);
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(now.mesh.geometry, material), new THREE.Mesh(this.threads.mesh.geometry, this.threads.mesh.material), ...this.fireLight.objects());
      void prepareShaders(renderer, scene, camera).then(() => {
        if (this.material === material) this.ready = true;
      });
    }
    if (this.on.has('g5')) this.fireLight.prepareTrees(renderer, camera);
    if (!this.ready) return false;
    const snap = this.inside.snap;
    if (snap && snap !== this.seen) {
      this.seen = snap;
      this.auxBack();
      this.fill(snap);
    }
    if (this.seen) {
      this.real.fill(this.inside, this.seen);
      this.rain(this.seen);
      this.putIn();
    }
    return true;
  }

  private fill(snap: SimSnapshot): void {
    const { inside } = this;
    const { fire } = snap;
    const f = burnField(fire, fuelOf(inside), snap.time);
    this.burnt = f.burnt;
    this.burn = this.swap(this.burn, f.data, fire.grid.nx, fire.grid.ny);
    this.u.uBurn!.value = this.burn;
    this.aux = this.swap(this.aux, f.aux, fire.grid.nx, fire.grid.ny);
    const hf = inside.hf;
    this.threads.set(hf ? threadPlaces(fire, snap.time, (x, y) => hf.heightAt(x, y)) : new Float32Array(0));
    const [u, v] = inside.sampler?.ambient ?? [0, 0];
    this.threads.wind.set(u, v);
  }

  /** J13: how wet the ground is and how hard it rains, both as simulated. */
  private rain(snap: SimSnapshot): void {
    const on = this.on.has('j13');
    this.threads.rain.value = on ? (snap.stats?.weather.precipitation ?? 0) : 0;
    if (!on || snap === this.wetOf) return;
    this.wetOf = snap;
    const { nx, ny } = snap.fire.grid;
    this.wet = this.swap(this.wet, wetField(snap.moisture), nx, ny, THREE.RedFormat);
    this.u.uWet!.value = this.wet;
  }

  private swap(old: THREE.DataTexture, data: Uint8Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat = THREE.RGBAFormat): THREE.DataTexture {
    const image = old.image as { data: Uint8Array; width: number; height: number };
    if (image.width === w && image.height === h) {
      image.data = data;
      old.needsUpdate = true;
      return old;
    }
    old.dispose();
    return bytes(data, w, h, format);
  }

  /** The changed ground, the crown state for the trees and the threads, as far as they are switched on. */
  private putIn(): void {
    const { uniforms, mesh } = this.ground!;
    const aux = uniforms.uFireAux!;
    mesh.material = this.material!;
    if (!this.on.has('j12')) this.auxBack();
    else if (aux.value !== this.aux) {
      this.auxToday = aux.value;
      aux.value = this.aux;
    }
    if (this.on.has('g5')) this.fireLight.putIn(uniforms);
    else this.fireLight.putBack(uniforms);
    if (!this.on.has('g16') && !this.on.has('h17') && !this.on.has('j13')) this.threads.mesh.removeFromParent();
    else if (!this.threads.mesh.parent) this.inside.scene.add(this.threads.mesh);
    // As in groundGlsl.ts: nothing of the look lies over the colours of a layer.
    this.threads.mesh.visible = (uniforms.uOverlayScale!.value as THREE.Vector4).z < 0.5 && (uniforms.uPlainBase!.value as number) < 0.5;
  }

  private auxBack(): void {
    const aux = this.ground?.uniforms.uFireAux;
    if (aux && aux.value === this.aux) aux.value = this.auxToday;
  }

  /** Today's ground and trees, as src/render made them. */
  private putBack(): void {
    this.threads.mesh.removeFromParent();
    this.fireLight.putBack(this.ground?.uniforms);
    if (!this.ground) return;
    this.auxBack();
    this.ground.mesh.material = this.ground.material;
  }

  march(frame: LookFrame): void {
    if (this.on.has('g5')) this.fireLight.step(frame);
  }

  get moving(): boolean {
    return ((this.on.has('g16') || this.on.has('h16') || this.on.has('h17') || this.threads.rain.value > 0) && this.burnt > 0) || (this.on.has('g5') && this.fireLight.lamps > 0);
  }

  dispose(): void {
    this.putBack();
    this.material?.dispose();
    this.burn.dispose();
    this.aux.dispose();
    this.wet.dispose();
    this.threads.dispose();
    this.fireLight.dispose();
    this.real.dispose();
  }
}

function bytes(data: Uint8Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat = THREE.RGBAFormat): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, format, THREE.UnsignedByteType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
