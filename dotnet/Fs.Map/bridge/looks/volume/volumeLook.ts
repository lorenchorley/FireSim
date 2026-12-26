/**
 * G4 [flames with volume] and G9 [smoke with volume]: one reduced picture for both, made by one walk along each ray (marchGlsl.ts).
 * The numbers come from the simulation through flameField.ts and smokeField.ts. What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import { fireCentroid } from '../../../../../src/render/fields';
import { plumeColumn } from '../../../../../src/render/smokeLayer';
import type { FireField, SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { ComposePiece, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { DETAIL } from '../stepDown';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { flameField } from './flameField';
import { MARCH_FRAG, OVER_GLSL } from './marchGlsl';
import { NoiseMaker } from './noise3d';
import { carryOver, LEVELS, lightSmoke, smokeFromAir, smokeFromPuffs, type SmokeField } from './smokeField';

/** The new smoke comes in over this many seconds, as today's puffs do. */
const FADE_S = 1.2;

export class VolumeLook implements Look {
  readonly ids: readonly LookId[] = ['g4', 'g9'];
  readonly compose: ComposePiece;
  private flamesOn = false;
  private smokeOn = false;
  private readonly noise = new NoiseMaker();
  private noiseReady = false;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private readonly target: THREE.WebGLRenderTarget;
  private readonly material: THREE.RawShaderMaterial;
  private readonly u: Record<string, THREE.IUniform>;
  private readonly noiseTex: THREE.Data3DTexture;
  private ground: THREE.DataTexture | null = null;
  private groundOf: object | null = null;
  private time: THREE.DataTexture;
  private body: THREE.DataTexture;
  private free: THREE.DataTexture;
  private smokeTex: THREE.Data3DTexture;
  private smokeGround: THREE.DataTexture;
  private flames = 0;
  private smoke: SmokeField | null = null;
  private mix = 1;
  private sunKey = '';
  private readonly toSun = new THREE.Vector3(0, 0, 1);
  /** Time spent on the processor for the last snapshot (ms). */
  dataMs = 0;
  /** Time from the first call of prepare until the look could be drawn (ms). */
  readyMs: number | null = null;
  private askedAt = 0;
  private gone = false;

  constructor(view: Record<string, THREE.IUniform>) {
    this.noiseTex = new THREE.Data3DTexture(this.noise.data, this.noise.size, this.noise.size, this.noise.size);
    this.noiseTex.format = THREE.RGBAFormat;
    this.noiseTex.minFilter = this.noiseTex.magFilter = THREE.LinearFilter;
    this.noiseTex.wrapS = this.noiseTex.wrapT = this.noiseTex.wrapR = THREE.RepeatWrapping;
    this.noiseTex.unpackAlignment = 1;
    this.time = floats(new Float32Array(4), 1, 1, THREE.RGBAFormat);
    this.body = floats(new Float32Array(4), 1, 1, THREE.RGBAFormat);
    this.free = floats(new Float32Array([1e6]), 1, 1, THREE.RedFormat, THREE.NearestFilter);
    this.smokeGround = floats(new Float32Array(1), 1, 1, THREE.RedFormat);
    this.smokeTex = bytes3d(new Uint8Array(4), 1, 1, 1);
    this.target = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.NearestFilter, magFilter: THREE.NearestFilter, depthBuffer: false });
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = {
      uNoise: v(this.noiseTex), uGround: v(null), uGroundPlace: v(new THREE.Vector4()),
      uFlamesOn: v(false), uFlameTime: v(this.time), uFlameBody: v(this.body), uFree: v(this.free), uFlamePlace: v(new THREE.Vector4(0, 0, 1, 1)),
      uFlameZero: v(0), uTallest: v(0), uFlameHeat: v(0), uLeastAngle: v(0), uLean: v(new THREE.Vector2()),
      uSmokeOn: v(false), uSmoke: v(this.smokeTex), uSmokeGround: v(this.smokeGround), uSmokePlace: v(new THREE.Vector4(0, 0, 1, 1)), uSmokeTop: v(1), uSmokeMix: v(1),
      uBoxLow: v(new THREE.Vector3()), uBoxHigh: v(new THREE.Vector3()), uDrift: v(new THREE.Vector3()),
      uSteps: v(100), uStride: v(1), uSmokeSteps: v(40), uFullSize: v(new THREE.Vector2(1, 1)), uLowSize: v(new THREE.Vector2(1, 1)),
      uVolume: v(this.target.texture), uVolumeSize: v(new THREE.Vector2(1, 1)), uVolumeFull: v(new THREE.Vector2(1, 1)), uShadeOn: v(false), uShadeSun: v(0),
    }; // prettier-ignore
    this.material = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: MARCH_FRAG, uniforms: { ...view, ...this.u }, depthTest: false, depthWrite: false });
    const { uSmoke, uSmokeGround, uSmokePlace, uSmokeTop, uSmokeMix, uVolume, uVolumeSize, uVolumeFull, uShadeOn, uShadeSun } = this.u as Record<string, THREE.IUniform>;
    this.compose = {
      glsl: OVER_GLSL,
      uniforms: { uSmoke: uSmoke!, uSmokeGround: uSmokeGround!, uSmokePlace: uSmokePlace!, uSmokeTop: uSmokeTop!, uSmokeMix: uSmokeMix!, uVolume: uVolume!, uVolumeSize: uVolumeSize!, uVolumeFull: uVolumeFull!, uShadeOn: uShadeOn!, uShadeSun: uShadeSun! },
      surface: 'volumeShade',
      over: 'volumeOver',
    };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.flamesOn = on.has('g4');
    this.smokeOn = on.has('g9');
  }

  replaces(on: ReadonlySet<LookId>): readonly TodayPart[] {
    return [...(on.has('g4') ? (['flames'] as const) : []), ...(on.has('g9') ? (['smoke'] as const) : [])];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    this.askedAt ||= performance.now();
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(new THREE.PlaneGeometry(2, 2), this.material));
      // The browser prepares the program beside the drawing; asking for the result before it is done would stop the picture.
      void renderer.compileAsync(scene, camera).then(() => (this.compiling = 'done'));
      this.makeNoise();
    }
    if (!this.noiseReady || this.compiling !== 'done') return false;
    this.readyMs ??= performance.now() - this.askedAt;
    return true;
  }

  /** A few milliseconds at a time, between the frames: a slow map does not make the look wait longer. */
  private makeNoise(): void {
    if (this.gone) return;
    if (this.noise.step(4)) {
      this.noiseReady = true;
      this.noiseTex.needsUpdate = true;
    } else setTimeout(() => this.makeNoise(), 0);
  }

  data(inside: SceneInside, snap: SimSnapshot): void {
    const t0 = performance.now();
    if (inside.hf && this.groundOf !== inside.hf) {
      this.groundOf = inside.hf;
      this.ground?.dispose();
      const g = inside.hf.grid;
      this.ground = floats(inside.hf.elevation as Float32Array<ArrayBuffer>, g.nx, g.ny, THREE.RedFormat);
      this.u.uGround!.value = this.ground;
      (this.u.uGroundPlace!.value as THREE.Vector4).set(g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, g.nx * g.cellSize, g.ny * g.cellSize);
      this.smoke = null;
    }
    this.setFlames(snap.fire, inside.timeFrom, inside.timeTo);
    this.setSmoke(inside, snap);
    this.dataMs = performance.now() - t0;
  }

  private setFlames(fire: FireField, from: number, to: number): void {
    const f = flameField(fire, Math.min(from, to), to);
    this.flames = f.cells;
    this.u.uTallest!.value = f.tallest;
    this.u.uFlameHeat!.value = f.cells > 0 ? 0.35 + 0.65 * f.heat : 0;
    if (f.cells === 0) return;
    this.time = this.swap('uFlameTime', this.time, f.time, f.width, f.height, THREE.RGBAFormat);
    this.body = this.swap('uFlameBody', this.body, f.body, f.width, f.height, THREE.RGBAFormat);
    this.free = this.swap('uFree', this.free, f.free, f.freeW, f.freeH, THREE.RedFormat, THREE.NearestFilter);
    this.u.uFlameZero!.value = f.zero;
    (this.u.uFlamePlace!.value as THREE.Vector4).set(...f.place);
  }

  private setSmoke(inside: SceneInside, snap: SimSnapshot): void {
    let f = snap.atmosphere ? smokeFromAir(snap.atmosphere, inside.atmBase) : null;
    if (!f && inside.hf && inside.sampler) {
      const c = fireCentroid(snap.fire, snap.time);
      const hf = inside.hf;
      const groundAt = (x: number, y: number): number => hf.heightAt(x, y);
      if (c) f = smokeFromPuffs(plumeColumn({ x: c.x, y: c.y, ground: hf.heightAt(c.x, c.y) }, c.maxIntensity, inside.sampler), groundAt);
    }
    if (!f || f.nx === 0) {
      this.smoke = null;
      return;
    }
    this.mix = carryOver(f, this.smoke, this.mix) ? 0 : 1;
    this.smoke = f;
    this.readSun(inside);
    lightSmoke(f, [this.toSun.x, this.toSun.y, this.toSun.z]);
    this.smokeTex.dispose();
    this.smokeTex = bytes3d(f.data, f.nx, f.ny, LEVELS);
    this.u.uSmoke!.value = this.smokeTex;
    this.smokeGround = this.swap('uSmokeGround', this.smokeGround, f.ground, f.nx, f.ny, THREE.RedFormat);
    (this.u.uSmokePlace!.value as THREE.Vector4).set(...f.place);
    this.u.uSmokeTop!.value = f.top;
    let low = Infinity;
    let high = -Infinity;
    for (const g of f.ground) {
      low = Math.min(low, g);
      high = Math.max(high, g);
    }
    (this.u.uBoxLow!.value as THREE.Vector3).set(f.box[0], f.box[2], low - 60);
    (this.u.uBoxHigh!.value as THREE.Vector3).set(f.box[1], f.box[3], high + f.box[5]);
  }

  private readSun(inside: SceneInside): boolean {
    const s = inside.sky.uniforms.uSunDir!.value as THREE.Vector3;
    this.toSun.set(s.x, -s.z, s.y);
    const key = `${s.x.toFixed(2)} ${s.y.toFixed(2)} ${s.z.toFixed(2)}`;
    const changed = key !== this.sunKey;
    this.sunKey = key;
    return changed;
  }

  private swap(name: string, old: THREE.DataTexture, data: Float32Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat, filter: THREE.MagnificationTextureFilter = THREE.LinearFilter): THREE.DataTexture {
    const image = old.image as { data: Float32Array; width: number; height: number };
    if (image.width === w && image.height === h) {
      image.data = data;
      old.needsUpdate = true;
      return old;
    }
    old.dispose();
    const t = floats(data, w, h, format, filter);
    this.u[name]!.value = t;
    return t;
  }

  march(frame: LookFrame): void {
    const { inside, detail, width, height, dt } = frame;
    const flamesNow = this.flamesOn && inside.layers.flames && this.flames > 0;
    const smokeNow = this.smokeOn && inside.layers.smoke && this.smoke !== null;
    this.u.uFlamesOn!.value = flamesNow;
    this.u.uSmokeOn!.value = smokeNow;
    this.u.uShadeOn!.value = smokeNow;
    this.mix = Math.min(1, this.mix + dt / FADE_S);
    this.u.uSmokeMix!.value = this.mix;
    const scale = Math.min(detail.scale, Math.sqrt(detail.maxPixels / (width * height)));
    const w = Math.max(1, Math.round(width * scale));
    const h = Math.max(1, Math.round(height * scale));
    this.target.setSize(w, h);
    (this.u.uFullSize!.value as THREE.Vector2).set(width, height);
    (this.u.uVolumeFull!.value as THREE.Vector2).set(width, height);
    (this.u.uLowSize!.value as THREE.Vector2).set(w, h);
    (this.u.uVolumeSize!.value as THREE.Vector2).set(w, h);
    this.u.uSteps!.value = detail.steps;
    this.u.uStride!.value = DETAIL[0]!.steps / detail.steps;
    this.u.uSmokeSteps!.value = detail.smokeSteps;
    this.u.uLeastAngle!.value = inside.flames.uniforms.uMinAngle!.value;
    (this.u.uLean!.value as THREE.Vector2).copy(inside.flames.uniforms.uLean!.value as THREE.Vector2);
    if (smokeNow) {
      const [ua, va] = inside.sampler?.ambient ?? [0, 0];
      (this.u.uDrift!.value as THREE.Vector3).set(ua * frame.clock, va * frame.clock, 5 * frame.clock);
      if (this.readSun(inside)) {
        lightSmoke(this.smoke!, [this.toSun.x, this.toSun.y, this.toSun.z]);
        this.smokeTex.needsUpdate = true;
      }
      const sun = inside.smoke.uniforms.uSunI!.value as number;
      const sky = inside.smoke.uniforms.uAmbI!.value as number;
      this.u.uShadeSun!.value = sun > 0.05 ? (0.8 * sun) / (sun + sky) : 0;
    }
    frame.pass(this.material, this.target);
  }

  get moving(): boolean {
    return (this.flamesOn && this.flames > 0) || (this.smokeOn && this.smoke !== null);
  }

  /** For the debug statistics and the measuring page. */
  facts(): { flameCells: number; smoke: 'none' | 'simulated' | 'estimated'; width: number; height: number; dataMs: number; readyMs: number | null } {
    return { flameCells: this.flames, smoke: this.smoke ? (this.smoke.estimated ? 'estimated' : 'simulated') : 'none', width: this.target.width, height: this.target.height, dataMs: this.dataMs, readyMs: this.readyMs };
  }

  dispose(): void {
    this.gone = true;
    for (const t of [this.noiseTex, this.ground, this.time, this.body, this.free, this.smokeTex, this.smokeGround]) t?.dispose();
    this.target.dispose();
    this.material.dispose();
  }
}

function floats(data: Float32Array<ArrayBuffer>, w: number, h: number, format: THREE.PixelFormat, filter: THREE.MagnificationTextureFilter = THREE.LinearFilter): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, format, THREE.FloatType);
  t.minFilter = t.magFilter = filter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}

function bytes3d(data: Uint8Array<ArrayBuffer>, w: number, h: number, d: number): THREE.Data3DTexture {
  const t = new THREE.Data3DTexture(data, w, h, d);
  t.format = THREE.RGBAFormat;
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
