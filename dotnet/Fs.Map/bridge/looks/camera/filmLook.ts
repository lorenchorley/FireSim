/**
 * G20 [film camera]: an exposure that follows the brightness slowly, glare round the brightest fire, a little grain and darker
 * corners. It works on the finished picture and reads nothing of the simulation, except whether there are flames at all.
 * While a coloured layer with a key is shown it changes nothing (rule 3).
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { ComposePiece, FieldName, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { coloursShown, LiftedLines } from './cameraInside';
import { ADAPT_FRAG, BRIGHT_FRAG, DOWN_FRAG, FILM_GLSL, UP_FRAG } from './filmGlsl';

/** The glare is made at a quarter, an eighth ... of the side: five sizes. */
const SIZES = 5;
/** Pictures of the grain in a second. */
const GRAIN_FPS = 12;
/** After a change of the view the exposure needs this long to settle (s): the map keeps drawing. */
const SETTLE_S = 6;

export class FilmLook implements Look {
  readonly ids: readonly LookId[] = ['g20'];
  readonly compose: ComposePiece;
  private on = false;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private readonly down: THREE.WebGLRenderTarget[];
  private readonly up: THREE.WebGLRenderTarget[];
  /** The exposure of this frame and of the one before: one point each. */
  private exposure: [THREE.WebGLRenderTarget, THREE.WebGLRenderTarget];
  private started = false;
  private settle = 0;
  private place = '';
  private readonly lifted = new LiftedLines();
  private readonly bright: THREE.RawShaderMaterial;
  private readonly half: THREE.RawShaderMaterial;
  private readonly wide: THREE.RawShaderMaterial;
  private readonly adapt: THREE.RawShaderMaterial;

  constructor() {
    const v = (value: unknown): THREE.IUniform => ({ value });
    const soft = (): THREE.WebGLRenderTarget => new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter, depthBuffer: false });
    this.down = Array.from({ length: SIZES }, soft);
    this.up = Array.from({ length: SIZES - 1 }, soft);
    this.exposure = [soft(), soft()];
    const from = (): Record<string, THREE.IUniform> => ({ uFrom: v(null), uTexel: v(new THREE.Vector2(1, 1)) });
    const material = (fragmentShader: string, uniforms: Record<string, THREE.IUniform>): THREE.RawShaderMaterial =>
      new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader, uniforms, depthTest: false, depthWrite: false });
    this.bright = material(BRIGHT_FRAG, { ...from(), uFires: v(false) });
    this.half = material(DOWN_FRAG, from());
    this.wide = material(UP_FRAG, { ...from(), uHere: v(null) });
    this.adapt = material(ADAPT_FRAG, { ...from(), uBefore: v(null), uDt: v(-1) });
    this.compose = { glsl: FILM_GLSL, uniforms: { uG20On: v(false), uG20Glare: v(this.up[0]!.texture), uG20Exposure: v(this.exposure[0].texture), uG20Tick: v(0) }, finish: 'g20Finish' };
  }

  setOn(on: ReadonlySet<LookId>): void {
    const now = on.has('g20');
    if (now && !this.on) this.started = false;
    if (!now) this.lifted.down();
    this.on = now;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  needs(): readonly FieldName[] {
    return ['flames'];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      const plane = new THREE.PlaneGeometry(2, 2);
      for (const m of [this.bright, this.half, this.wide, this.adapt]) scene.add(new THREE.Mesh(plane, m));
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.compiling === 'done';
  }

  /** Called before the scene is drawn: the last moment to say what is drawn after the camera. */
  light(_view: Record<string, THREE.IUniform>, inside: SceneInside): void {
    if (coloursShown(inside)) this.lifted.down();
    else this.lifted.up(inside);
  }

  develop(frame: LookFrame, joined: THREE.Texture): void {
    const { inside, dt } = frame;
    const u = this.compose.uniforms as Record<string, THREE.IUniform>;
    const on = !coloursShown(inside);
    u.uG20On!.value = on;
    this.settle = Math.max(0, this.settle - dt);
    if (!on) return;
    const p = frame.camera.matrixWorld.elements;
    const place = `${p.map((e) => e.toFixed(2)).join()} ${inside.snap?.time ?? 0} ${frame.fields.flames}`;
    if (place !== this.place) this.settle = SETTLE_S;
    this.place = place;

    let w = Math.max(1, Math.ceil(frame.width / 4));
    let h = Math.max(1, Math.ceil(frame.height / 4));
    this.bright.uniforms.uFires!.value = frame.fields.flames > 0;
    for (let i = 0; i < SIZES; i++) {
      const material = i === 0 ? this.bright : this.half;
      this.down[i]!.setSize(w, h);
      this.up[i]?.setSize(w, h);
      if (i === 0) this.read(material, joined, frame.width, frame.height);
      else this.read(material, this.down[i - 1]!.texture, this.down[i - 1]!.width, this.down[i - 1]!.height);
      frame.pass(material, this.down[i]!);
      w = Math.max(1, Math.ceil(w / 2));
      h = Math.max(1, Math.ceil(h / 2));
    }
    for (let i = SIZES - 2; i >= 0; i--) {
      const wide = i === SIZES - 2 ? this.down[SIZES - 1]! : this.up[i + 1]!;
      this.read(this.wide, wide.texture, wide.width, wide.height);
      this.wide.uniforms.uHere!.value = this.down[i]!.texture;
      frame.pass(this.wide, this.up[i]!);
    }

    const last = this.down[SIZES - 1]!;
    this.exposure.reverse();
    this.read(this.adapt, last.texture, last.width, last.height);
    this.adapt.uniforms.uBefore!.value = this.exposure[1].texture;
    // Switched on: the right exposure at once. From then on it only glides; with less motion asked for, it stays.
    this.adapt.uniforms.uDt!.value = !this.started ? -1 : inside.motionQuery?.matches ? 0 : dt;
    this.started = true;
    frame.pass(this.adapt, this.exposure[0]);
    u.uG20Exposure!.value = this.exposure[0].texture;
    u.uG20Tick!.value = Math.floor(frame.clock * GRAIN_FPS) % 1024;
  }

  private read(material: THREE.RawShaderMaterial, from: THREE.Texture, w: number, h: number): void {
    material.uniforms.uFrom!.value = from;
    (material.uniforms.uTexel!.value as THREE.Vector2).set(1 / w, 1 / h);
  }

  get moving(): boolean {
    return this.on && this.settle > 0;
  }

  dispose(): void {
    this.lifted.down();
    for (const t of [...this.down, ...this.up, ...this.exposure]) t.dispose();
    for (const m of [this.bright, this.half, this.wide, this.adapt]) m.dispose();
  }
}
