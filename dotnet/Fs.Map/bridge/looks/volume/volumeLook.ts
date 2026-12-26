/**
 * G4 [flames with volume] and G9 [smoke with volume], and what belongs to them: H1 [crown fire] to G4, H4 [flames behind dark smoke]
 * to both, H6 [smoke that shows the fuel], H7 [smoke in the valley] and J7 [smoke under a lid] to G9. One reduced picture for all, made by one walk along each ray (marchGlsl.ts).
 * The numbers come from the simulation through the shared fields (../fields.ts). What is decoration is listed in LOOKS.md.
 */
import * as THREE from 'three';
import type { ComposePiece, FieldName, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import { SMOKE_READ } from '../fieldsGlsl';
import { DETAIL } from '../stepDown';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { MARCH_FRAG, OVER_GLSL } from './marchGlsl';

export class VolumeLook implements Look {
  readonly ids: readonly LookId[] = ['g4', 'g9', 'h1', 'h4', 'h6', 'h7', 'j7'];
  readonly compose: ComposePiece;
  private flamesOn = false;
  private smokeOn = false;
  private kindsOn = false;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private readonly target: THREE.WebGLRenderTarget;
  private readonly material: THREE.RawShaderMaterial;
  private readonly u: Record<string, THREE.IUniform>;
  /** Time from the first call of prepare until the look could be drawn (ms). */
  readyMs: number | null = null;
  private askedAt = 0;

  constructor(view: Record<string, THREE.IUniform>, private readonly fields: LookFields) {
    this.target = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.NearestFilter, magFilter: THREE.NearestFilter, depthBuffer: false });
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = {
      uFlamesOn: v(false), uSmokeOn: v(false), uSteps: v(100), uStride: v(1), uSmokeSteps: v(40), uCrowns: v(0), uVeilOn: v(false), uStill: v(new THREE.Vector2()), uFullSize: v(new THREE.Vector2(1, 1)), uLowSize: v(new THREE.Vector2(1, 1)),
    }; // prettier-ignore
    this.material = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: MARCH_FRAG, uniforms: { ...view, ...this.u }, depthTest: false, depthWrite: false });
    this.compose = {
      glsl: [SMOKE_READ, OVER_GLSL],
      uniforms: { uVolume: v(this.target.texture), uVolumeSize: v(new THREE.Vector2(1, 1)), uVolumeFull: v(new THREE.Vector2(1, 1)), uShadeOn: v(false), uShadeSun: v(0) },
      surface: 'volumeShade',
      over: 'volumeOver',
    };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.flamesOn = on.has('g4');
    this.smokeOn = on.has('g9');
    this.kindsOn = on.has('h6');
    this.u.uCrowns!.value = on.has('h1') ? 1 : 0;
    this.u.uVeilOn!.value = on.has('h4');
    (this.u.uStill!.value as THREE.Vector2).set(on.has('h7') ? 1 : 0, on.has('j7') ? 1 : 0);
  }

  needs(): readonly FieldName[] {
    // The smoke glows near the flames, also when the flames themselves are today's.
    if (!this.smokeOn) return this.flamesOn ? ['flames'] : [];
    return this.kindsOn ? ['flames', 'smoke', 'smokeKinds'] : ['flames', 'smoke'];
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
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    if (!this.fields.noiseReady() || this.compiling !== 'done') return false;
    this.readyMs ??= performance.now() - this.askedAt;
    return true;
  }

  march(frame: LookFrame): void {
    const { inside, detail, width, height } = frame;
    const smokeNow = this.smokeOn && inside.layers.smoke && this.fields.smoke !== null;
    this.u.uFlamesOn!.value = this.flamesOn && inside.layers.flames && this.fields.flames > 0;
    this.u.uSmokeOn!.value = smokeNow;
    // Far from the fire flames are small and smoke is soft: a slightly smaller picture shows the same.
    const far = this.farness(frame);
    const scale = Math.min(detail.scale, Math.sqrt(detail.maxPixels / (width * height))) * (1 - 0.1 * far);
    const w = Math.max(1, Math.round(width * scale));
    const h = Math.max(1, Math.round(height * scale));
    this.target.setSize(w, h);
    const { uVolumeFull, uVolumeSize, uShadeOn, uShadeSun } = this.compose.uniforms as Record<string, THREE.IUniform>;
    (this.u.uFullSize!.value as THREE.Vector2).set(width, height);
    (uVolumeFull!.value as THREE.Vector2).set(width, height);
    (this.u.uLowSize!.value as THREE.Vector2).set(w, h);
    (uVolumeSize!.value as THREE.Vector2).set(w, h);
    this.u.uSteps!.value = detail.steps;
    this.u.uStride!.value = DETAIL[0]!.steps / detail.steps;
    this.u.uSmokeSteps!.value = detail.smokeSteps;
    uShadeOn!.value = smokeNow;
    const sun = inside.smoke.uniforms.uSunI!.value as number;
    const sky = inside.smoke.uniforms.uAmbI!.value as number;
    uShadeSun!.value = sun > 0.05 ? (0.8 * sun) / (sun + sky) : 0;
    frame.pass(this.material, this.target);
  }

  /** 0 up to 500 m from the nearest flames, 1 from 1500 m on. */
  private farness({ view, inside }: LookFrame): number {
    if (this.fields.flames === 0 || !inside.hf) return 0;
    const eye = view.uCameraPlace!.value as THREE.Vector3;
    const [x, y, w, h] = (this.fields.u.uFlamePlace!.value as THREE.Vector4).toArray() as [number, number, number, number];
    const side = Math.hypot(Math.max(x - eye.x, 0, eye.x - x - w), Math.max(y - eye.y, 0, eye.y - y - h));
    const up = eye.z - inside.hf.heightAt(x + w / 2, y + h / 2);
    return Math.min(1, Math.max(0, (Math.hypot(side, up) - 500) / 1000));
  }

  get moving(): boolean {
    return (this.flamesOn && this.fields.flames > 0) || (this.smokeOn && this.fields.smoke !== null);
  }

  /** For the debug statistics and the measuring page. */
  facts(): { flameCells: number; smoke: 'none' | 'simulated' | 'estimated'; width: number; height: number; dataMs: number; readyMs: number | null } {
    const { flames, smoke, dataMs } = this.fields;
    return { flameCells: flames, smoke: smoke ? (smoke.estimated ? 'estimated' : 'simulated') : 'none', width: this.target.width, height: this.target.height, dataMs, readyMs: this.readyMs };
  }

  dispose(): void {
    this.target.dispose();
    this.material.dispose();
  }
}
