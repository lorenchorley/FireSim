/**
 * H20 [heat camera] and J19 [heat lens]: how hot each place is, seen through the smoke. H20 fills the view; J19 is a round window
 * that follows the mouse and stands in the middle without one. The heat comes from the simulated fire (front, flame height, cells
 * that still burn); how ground cools is an assumption, and the scale has no degrees. See LOOKS.md.
 * While a coloured layer with a key is shown neither is drawn (rule 3): two scales of colour at once would be read wrongly.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFields } from '../fields';
import type { ComposePiece, FieldName, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT } from '../viewGlsl';
import { flameStyleOf, type FlameStyle } from '../volume/flameStyles';
import { coloursShown, LiftedLines } from './cameraInside';
import { FireRead } from './fireRead';
import { heatFrag, HEAT_GLSL } from './heatGlsl';

/** Lines of the heat picture: such cameras have few. The lens shows a part of the view, so it needs more for the same detail. */
const LINES = { view: 300, lens: 540 };
/** Radius of the lens in heights of the view. */
const LENS = 0.22;
/** Pictures of the grain in a second. */
const GRAIN_FPS = 9;

/** A program for one style of the flames. */
interface Program {
  readonly material: THREE.RawShaderMaterial;
  ready: boolean;
}

export class HeatLook implements Look {
  readonly ids: readonly LookId[] = ['h20', 'j19'];
  readonly compose: ComposePiece;
  private whole = false;
  private lens = false;
  private drawn = false;
  /** J2 and J4: the flames of the heat picture lean as those of the picture do. */
  private leans: readonly FieldName[] = [];
  /** The style of the flames in use (today's flames: that of G4), and the one that is drawn: the one before stays until the new one is prepared. */
  private style: FlameStyle = 'g4';
  private drawnStyle: FlameStyle | null = null;
  private readonly programs = new Map<FlameStyle, Program>();
  private readonly fire = new FireRead();
  private readonly lifted = new LiftedLines();
  private readonly target = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter, depthBuffer: false });
  private readonly u: Record<string, THREE.IUniform>;
  /** The lens, or for the whole view its middle with radius 0. */
  private readonly place = new THREE.Vector3(0.5, 0.5, 0);
  private readonly canvas: HTMLCanvasElement | undefined;

  constructor(private readonly inside: SceneInside, view: Record<string, THREE.IUniform>, private readonly fields: LookFields) {
    const v = (value: unknown): THREE.IUniform => ({ value });
    const own = { uLowSize: v(new THREE.Vector2(1, 1)), uFullSize: v(new THREE.Vector2(1, 1)), uFires: v(false), uCrowns: v(0), uRanks: v(0), uLens: v(this.place) };
    this.u = { ...view, ...this.fire.u, ...own };
    this.compose = { glsl: HEAT_GLSL, uniforms: { uHeatOn: v(false), uHeat: v(this.target.texture), uHeatLens: v(this.place), uHeatView: v(new THREE.Vector3(1, 1, 0)) }, finish: 'heatFinish' };
    this.canvas = inside.renderer?.domElement;
    this.canvas?.addEventListener?.('pointermove', this.follow);
  }

  private readonly follow = (e: PointerEvent): void => {
    // A finger moves the map under the lens; a mouse moves the lens.
    if (!this.lens || this.whole || e.pointerType === 'touch') return;
    const r = this.canvas!.getBoundingClientRect();
    if (r.width === 0 || r.height === 0) return;
    this.place.set((e.clientX - r.left) / r.width, 1 - (e.clientY - r.top) / r.height, LENS);
    this.inside.dirty = true;
  };

  setOn(on: ReadonlySet<LookId>): void {
    const whole = on.has('h20');
    const lens = on.has('j19') && !whole;
    if (whole !== this.whole || lens !== this.lens) this.place.set(0.5, 0.5, lens ? LENS : 0);
    this.whole = whole;
    this.lens = lens;
    if (!whole) this.lifted.down();
    this.style = flameStyleOf(on) ?? 'g4';
    this.u.uCrowns!.value = on.has('h1') ? 1 : 0;
    this.u.uRanks!.value = on.has('j1') ? 1 : 0;
    this.leans = [...(on.has('j4') ? (['leanWind'] as const) : []), ...(on.has('j2') ? (['leanSlope'] as const) : [])];
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  needs(): readonly FieldName[] {
    return ['flames', ...this.leans];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    let program = this.programs.get(this.style);
    if (!program) {
      const material = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: heatFrag(this.style), uniforms: this.u, depthTest: false, depthWrite: false });
      const made: Program = { material, ready: false };
      program = made;
      this.programs.set(this.style, made);
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(new THREE.PlaneGeometry(2, 2), material));
      void prepareShaders(renderer, scene, camera).then(() => {
        made.ready = true;
        // Also in a view that holds still the new style shows as soon as it is there.
        this.inside.dirty = true;
      });
    }
    if (program.ready) this.drawnStyle = this.style;
    return this.fields.noiseReady() && this.drawnStyle !== null;
  }

  /** Another style of the flames is on and not prepared yet: the heat still has the shape of the one before. */
  get making(): boolean {
    return (this.whole || this.lens) && this.style !== this.drawnStyle;
  }

  /** The wind lines stay on the map under the full heat camera too, with and without the film camera. */
  light(_view: Record<string, THREE.IUniform>, inside: SceneInside): void {
    if (this.covers(inside)) this.lifted.up(inside);
    else this.lifted.down();
  }

  covers(inside: SceneInside): boolean {
    return this.whole && !coloursShown(inside);
  }

  march(frame: LookFrame): void {
    const { inside, width, height } = frame;
    const program = this.drawnStyle && this.programs.get(this.drawnStyle);
    this.drawn = !!program && (this.whole || this.lens) && !coloursShown(inside);
    this.compose.uniforms.uHeatOn!.value = this.drawn;
    if (!program || !this.drawn) return;
    this.fire.fill(inside);
    const h = Math.min(height, this.whole ? LINES.view : LINES.lens);
    const w = Math.max(1, Math.round((width * h) / height));
    this.target.setSize(w, h);
    const { u } = this;
    (u.uLowSize!.value as THREE.Vector2).set(w, h);
    (u.uFullSize!.value as THREE.Vector2).set(width, height);
    u.uFires!.value = inside.layers.flames && this.fields.flames > 0;
    const calm = !!inside.motionQuery?.matches;
    (this.compose.uniforms.uHeatView!.value as THREE.Vector3).set(width / height, h, calm ? 0 : Math.floor(frame.clock * GRAIN_FPS) % 1024);
    frame.pass(program.material, this.target);
  }

  get moving(): boolean {
    return this.drawn && this.fields.flames > 0;
  }

  dispose(): void {
    this.lifted.down();
    this.canvas?.removeEventListener?.('pointermove', this.follow);
    this.target.dispose();
    for (const p of this.programs.values()) p.material.dispose();
    this.programs.clear();
  }
}
