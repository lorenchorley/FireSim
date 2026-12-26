/**
 * What a look is, seen from the frame (lookHost.ts). A look reads the simulation and draws; it writes nothing back.
 *
 * One drawn frame, when at least one look is on and ready:
 *   1. ground, trees, sky and what today draws below the smoke -> picture with its depth
 *   2. `march`: a look that needs its own reduced picture draws it (flames and smoke with volume)
 *   3. the pieces of `compose`, in one pass: bend, surface, volume, picture -> screen
 *   4. embers, arrows, names and icons, over it
 * With no look on, the frame is today's, untouched.
 */
import type * as THREE from 'three';
import type { SimSnapshot } from '../../../../src/core/types';
import type { SceneInside } from '../air/sceneInside';
import type { DetailLevel } from './stepDown';
import type { LookId } from './looks';

/** What today draws and a look can stand in for. */
export type TodayPart = 'flames' | 'smoke' | 'embers' | 'sky';

export interface LookFrame {
  readonly inside: SceneInside;
  readonly camera: THREE.PerspectiveCamera;
  /** Seconds, for movement that is decoration. Slow when the computer asks for less motion, still when the view holds still. */
  readonly clock: number;
  /** Seconds since the drawn frame before. */
  readonly dt: number;
  /** The drawn picture in pixels. */
  readonly width: number;
  readonly height: number;
  readonly scene: { readonly picture: THREE.Texture; readonly depth: THREE.DepthTexture };
  /** Uniforms that every look may use: see VIEW_GLSL in viewGlsl.ts. */
  readonly view: Record<string, THREE.IUniform>;
  readonly detail: DetailLevel;
  /** Draw one full-screen material into a target (null: the screen). */
  pass(material: THREE.Material, target: THREE.WebGLRenderTarget | null): void;
}

/**
 * A piece of the pass that puts the picture on the screen. `glsl` declares its uniforms and functions (prefix every name with
 * the look's id); the other fields name the functions that the pass calls, in this order:
 *   bend     vec2 f(vec2 uv, float dist)                 moves the place where the picture is read (hot air)
 *   surface  vec3 f(vec3 colour, vec3 place, float dist) light or shade on ground and trees; place in metres: east, north, height
 *   over     vec3 f(vec3 colour, vec2 uv, float dist)    volume in front of the picture; dist is a large number for the sky
 *   finish   vec3 f(vec3 colour, vec2 uv)                the whole picture
 * Colours are linear, 0 to 1 for what a screen can show.
 */
export interface ComposePiece {
  readonly glsl: string;
  readonly uniforms: Record<string, THREE.IUniform>;
  readonly bend?: string;
  readonly surface?: string;
  readonly over?: string;
  readonly finish?: string;
}

export interface Look {
  /** The switches that this object serves: one march can draw two of them. */
  readonly ids: readonly LookId[];
  /** Which of them are on. Called before the first frame and at each change. */
  setOn(on: ReadonlySet<LookId>): void;
  /** Today's drawing that is left out while these switches are on. */
  replaces(on: ReadonlySet<LookId>): readonly TodayPart[];
  /** Prepare a few milliseconds of work; true when the look can be drawn. Until then today's look stays on the screen. */
  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean;
  /** A new snapshot, or a new scenario. */
  data(inside: SceneInside, snap: SimSnapshot): void;
  /** Its own reduced picture, before the pieces are put together. */
  march?(frame: LookFrame): void;
  readonly compose?: ComposePiece;
  /** Something of it moves by itself now: the view keeps drawing. */
  readonly moving: boolean;
  dispose(): void;
}
