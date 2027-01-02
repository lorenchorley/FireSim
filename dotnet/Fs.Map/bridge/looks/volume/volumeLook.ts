/**
 * G4 [flames with volume] and G9 [smoke with volume], and what belongs to them: H1 [crown fire], J1 [head, flanks and rear],
 * J2 [fire in a gully] and J4 [two fronts meet] to G4, H4 [flames behind dark smoke]
 * to both, H6 [smoke that shows the fuel], H7 [smoke in the valley],
 * J5 [the long plume] and J7 [smoke under a lid] to G9.
 * The other styles go the same way with the same numbers and draw another shape: H5, G3 and G2 in place of G4 (flameStyles.ts), H10
 * and G8 in place of G9 (smokeStyles.ts). Each has a program of its own, prepared when it is first chosen.
 * One reduced picture for all, made in two walks (marchGlsl.ts): first the smoke with a quarter of the rays, then the flames, joined with it by distance.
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
import { FLAME_WORK, type FlameStyle } from './flameStyles';
import { SMOKE_WORK, type SmokeStyle } from './smokeStyles';
import { flameFrag, OVER_GLSL, smokeFrag } from './marchGlsl';

/** J5: how far beyond the model smoke is drawn (m), from which wind on, and from which wind on all of it (m/s). */
const LONG_M = 9000;
const LONG_FROM = 6;
const LONG_FULL = 12;

const PLAIN = { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.NearestFilter, magFilter: THREE.NearestFilter, depthBuffer: false } as const;
/** Side of the smoke picture, as a part of the side of the flame picture. */
const THIN = 0.5;

const FLAMES = Object.keys(FLAME_WORK) as FlameStyle[];
const SMOKES = Object.keys(SMOKE_WORK) as SmokeStyle[];

/** A program: asked for once, drawn with as soon as the browser has prepared it. */
interface Program {
  readonly material: THREE.RawShaderMaterial;
  ready: boolean;
}

export class VolumeLook implements Look {
  readonly ids: readonly LookId[] = ['g4', 'h5', 'g3', 'g2', 'g9', 'h10', 'g8', 'h1', 'h4', 'h6', 'h7', 'j7', 'j1', 'j2', 'j4', 'j5'];
  readonly compose: ComposePiece;
  /** The styles that are chosen, and those that are drawn: the one before stays until the new one is prepared. */
  private flames: FlameStyle | null = null;
  private smoke: SmokeStyle | null = null;
  private drawnFlames: FlameStyle | null = null;
  private drawnSmoke: SmokeStyle | null = null;
  private kindsOn = false;
  private longOn = false;
  /** Asks for one more frame: also in a view that holds still, a new style shows as soon as it is prepared. */
  private redraw = (): void => undefined;
  private leans: readonly FieldName[] = [];
  private readonly programs = new Map<FlameStyle | SmokeStyle, Program>();
  private readonly target: THREE.WebGLRenderTarget;
  /** The smoke alone: light and colour, and how much smoke lies before eight distances. */
  private readonly thin: THREE.WebGLRenderTarget;
  private readonly u: Record<string, THREE.IUniform>;
  /** Time from the first call of prepare until the look could be drawn (ms). */
  readyMs: number | null = null;
  private askedAt = 0;

  constructor(private readonly view: Record<string, THREE.IUniform>, private readonly fields: LookFields) {
    this.target = new THREE.WebGLRenderTarget(1, 1, { ...PLAIN, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter });
    this.thin = new THREE.WebGLRenderTarget(1, 1, { ...PLAIN, count: 3 });
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = {
      uFlamesOn: v(false), uSmokeOn: v(false), uSteps: v(100), uStride: v(1), uSmokeSteps: v(40), uCrowns: v(0), uRanks: v(0), uAway: v(new THREE.Vector4()), uFarLow: v(new THREE.Vector3()), uFarHigh: v(new THREE.Vector3()), uVeilOn: v(false), uFullSize: v(new THREE.Vector2(1, 1)), uLowSize: v(new THREE.Vector2(1, 1)), uThinSize: v(new THREE.Vector2(1, 1)),
    }; // prettier-ignore
    this.compose = {
      glsl: [SMOKE_READ, OVER_GLSL],
      uniforms: { uVolume: v(this.target.texture), uVolumeSize: v(new THREE.Vector2(1, 1)), uVolumeFull: v(new THREE.Vector2(1, 1)), uVolumeFour: v(false), uShadeOn: v(false), uShadeSun: v(0) },
      surface: 'volumeShade',
      over: 'volumeOver',
    };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.flames = FLAMES.find((id) => on.has(id)) ?? null;
    this.smoke = SMOKES.find((id) => on.has(id)) ?? null;
    this.kindsOn = on.has('h6');
    this.u.uCrowns!.value = on.has('h1') ? 1 : 0;
    this.u.uVeilOn!.value = on.has('h4');
    this.u.uRanks!.value = on.has('j1') ? 1 : 0;
    this.longOn = on.has('j5');
    this.leans = [...(on.has('j4') ? (['leanWind'] as const) : []), ...(on.has('j2') ? (['leanSlope'] as const) : [])];
    (this.view.uStill!.value as THREE.Vector2).set(on.has('h7') ? 1 : 0, on.has('j7') ? 1 : 0);
  }

  needs(): readonly FieldName[] {
    // The smoke glows near the flames, also when the flames themselves are today's.
    if (!this.smoke) return this.flames ? ['flames', ...this.leans] : [];
    return ['flames', 'smoke', ...(this.kindsOn ? (['smokeKinds'] as const) : []), ...this.leans];
  }

  replaces(): readonly TodayPart[] {
    return [...(this.flames ? (['flames'] as const) : []), ...(this.smoke && this.drawnSmoke ? (['smoke'] as const) : [])];
  }

  /** The program of a style; it is asked for at the first call. */
  private program(style: FlameStyle | SmokeStyle, renderer: THREE.WebGLRenderer, camera: THREE.Camera): Program {
    const made = this.programs.get(style);
    if (made) return made;
    const [light, a, b] = this.thin.textures;
    const flames = style in FLAME_WORK;
    const material = new THREE.RawShaderMaterial({
      glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: flames ? flameFrag(style as FlameStyle) : smokeFrag(style as SmokeStyle), depthTest: false, depthWrite: false,
      uniforms: { ...this.view, ...this.u, ...(flames ? { uThinLight: { value: light }, uThinA: { value: a }, uThinB: { value: b } } : {}) },
    }); // prettier-ignore
    const program: Program = { material, ready: false };
    this.programs.set(style, program);
    const scene = new THREE.Scene();
    scene.add(new THREE.Mesh(new THREE.PlaneGeometry(2, 2), material));
    // The browser prepares the program beside the drawing; asking for the result before it is done would stop the picture.
    void prepareShaders(renderer, scene, camera).then(() => {
      program.ready = true;
      this.redraw();
    });
    return program;
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    this.askedAt ||= performance.now();
    // The flame walk also joins the smoke with the picture: smoke alone needs it too, in any style.
    const flames = this.flames ?? this.drawnFlames ?? 'g4';
    if (this.program(flames, renderer, camera).ready) this.drawnFlames = flames;
    if (this.smoke && this.program(this.smoke, renderer, camera).ready) this.drawnSmoke = this.smoke;
    if (!this.fields.noiseReady() || !this.drawnFlames || (!this.flames && this.smoke && !this.drawnSmoke)) return false;
    this.readyMs ??= performance.now() - this.askedAt;
    return true;
  }

  /** A style was chosen and is not prepared yet: the one before is still drawn. */
  get making(): boolean {
    return (this.flames !== null && this.flames !== this.drawnFlames) || (this.smoke !== null && this.smoke !== this.drawnSmoke);
  }

  march(frame: LookFrame): void {
    const { inside, detail, width, height } = frame;
    this.redraw = () => void (inside.dirty = true);
    const smokeNow = this.smoke !== null && this.drawnSmoke !== null && inside.layers.smoke && this.fields.smoke !== null;
    this.u.uFlamesOn!.value = this.flames !== null && inside.layers.flames && this.fields.flames > 0;
    const work = this.flames ? FLAME_WORK[this.drawnFlames!] : { steps: 1, side: 1 };
    this.u.uSmokeOn!.value = smokeNow;
    // Far from the fire flames are small and smoke is soft: a slightly smaller picture shows the same.
    const far = this.farness(frame);
    const scale = Math.min(detail.scale, Math.sqrt(detail.maxPixels / (width * height))) * (1 - 0.1 * far);
    const w = Math.max(1, Math.round(width * scale * work.side));
    const h = Math.max(1, Math.round(height * scale * work.side));
    this.target.setSize(w, h);
    const { uVolumeFull, uVolumeSize, uShadeOn, uShadeSun } = this.compose.uniforms as Record<string, THREE.IUniform>;
    (this.u.uFullSize!.value as THREE.Vector2).set(width, height);
    (uVolumeFull!.value as THREE.Vector2).set(width, height);
    (this.u.uLowSize!.value as THREE.Vector2).set(w, h);
    (uVolumeSize!.value as THREE.Vector2).set(w, h);
    this.u.uSteps!.value = Math.round(detail.steps * work.steps);
    this.u.uStride!.value = DETAIL[0]!.steps / (detail.steps * work.steps);
    uShadeOn!.value = smokeNow;
    this.compose.uniforms.uVolumeFour!.value = this.drawnFlames !== 'g4';
    // It takes up to 28 steps more for each ray: only at the finest level.
    this.goOn(inside.sampler?.ambient ?? [0, 0], smokeNow && detail === DETAIL[0]);
    const sun = inside.smoke.uniforms.uSunI!.value as number;
    const sky = inside.smoke.uniforms.uAmbI!.value as number;
    uShadeSun!.value = sun > 0.05 ? (0.8 * sun) / (sun + sky) : 0;
    if (smokeNow) {
      const { steps, least, side } = SMOKE_WORK[this.drawnSmoke!];
      this.u.uSmokeSteps!.value = Math.max(least, Math.round(detail.smokeSteps * steps));
      const thinW = Math.max(1, Math.round(width * scale * THIN * side));
      const thinH = Math.max(1, Math.round(height * scale * THIN * side));
      this.thin.setSize(thinW, thinH);
      (this.u.uThinSize!.value as THREE.Vector2).set(thinW, thinH);
      frame.pass(this.programs.get(this.drawnSmoke!)!.material, this.thin);
    }
    frame.pass(this.programs.get(this.drawnFlames!)!.material, this.target);
  }

  /** J5: with strong wind the smoke that leaves the model is drawn on beyond it. */
  private goOn(wind: readonly [number, number], may: boolean): void {
    const [u, v] = wind;
    const speed = Math.hypot(u, v);
    const far = this.longOn && may && !this.fields.smoke!.estimated ? LONG_M * Math.min(1, Math.max(0, (speed - LONG_FROM) / (LONG_FULL - LONG_FROM))) : 0;
    const away = this.u.uAway!.value as THREE.Vector4;
    const low = (this.u.uFarLow!.value as THREE.Vector3).copy(this.fields.u.uBoxLow!.value as THREE.Vector3);
    const high = (this.u.uFarHigh!.value as THREE.Vector3).copy(this.fields.u.uBoxHigh!.value as THREE.Vector3);
    if (far <= 0) return void away.set(0, 0, 0, 0);
    const { nx, place } = this.fields.smoke!;
    away.set(u / speed, v / speed, 0.6 * far, (2.5 * place[2]) / nx);
    low.x += Math.min(0, away.x) * far;
    low.y += Math.min(0, away.y) * far;
    high.x += Math.max(0, away.x) * far;
    high.y += Math.max(0, away.y) * far;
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
    return (this.flames !== null && this.fields.flames > 0) || (this.smoke !== null && this.fields.smoke !== null);
  }

  /** For the debug statistics and the measuring page. */
  facts(): { flameCells: number; smoke: 'none' | 'simulated' | 'estimated'; width: number; height: number; dataMs: number; readyMs: number | null } {
    const { flames, smoke, dataMs } = this.fields;
    return { flameCells: flames, smoke: smoke ? (smoke.estimated ? 'estimated' : 'simulated') : 'none', width: this.target.width, height: this.target.height, dataMs, readyMs: this.readyMs };
  }

  dispose(): void {
    this.target.dispose();
    this.thin.dispose();
    for (const p of this.programs.values()) p.material.dispose();
    this.programs.clear();
  }
}
