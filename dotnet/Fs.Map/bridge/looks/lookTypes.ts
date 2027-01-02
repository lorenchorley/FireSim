/**
 * What a look is, seen from the frame (lookHost.ts). A look reads the simulation and draws; it writes nothing back.
 *
 * One drawn frame, when at least one look is on and ready:
 *   1. ground, trees, sky and what today draws below the smoke -> picture with its depth
 *   2. `march`: a look that needs its own reduced picture draws it (flames and smoke with volume)
 *   3. the pieces of `compose`, in one pass: bend, surface, volume, picture -> screen
 *      (when a look has `develop`: first everything but `finish` -> a picture that keeps what is brighter than the screen, then
 *      `develop`, then `finish` -> screen)
 *   4. embers, arrows, names and icons, over it
 * With no look on, the frame is today's, untouched.
 */
import type * as THREE from 'three';
import type { SceneInside } from '../air/sceneInside';
import type { DetailLevel } from './stepDown';
import type { LookFields } from './fields';
import type { LookId } from './looks';

/**
 * What today draws and a look can stand in for: its own objects in the scene, or a piece of the pass. The coloured layers of the
 * map are painted on today's ground: a look may leave `ground` out only while none of them is shown (rule 3).
 */
export type TodayPart = 'flames' | 'smoke' | 'embers' | 'sky' | 'trees' | 'ground';

/** Values of the simulation that a look reads in its shaders (fields.ts). The height of the ground is always there. */
export type FieldName = 'flames' | 'smoke' | 'smokeKinds' | 'leanWind' | 'leanSlope';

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
  /** Uniforms that every look may use: VIEW_GLSL in viewGlsl.ts and the blocks of fieldsGlsl.ts. */
  readonly view: Record<string, THREE.IUniform>;
  readonly fields: LookFields;
  readonly detail: DetailLevel;
  /** The switches that are really drawn in this frame: one that is on can still be in preparation, or broken. */
  readonly drawn: ReadonlySet<LookId>;
  /** Draw one full-screen material into a target (null: the screen). */
  pass(material: THREE.Material, target: THREE.WebGLRenderTarget | null): void;
}

/**
 * A piece of the pass that puts the picture on the screen. `glsl` declares its uniforms and functions (prefix every name with
 * the look's id; a block of fieldsGlsl.ts is an entry of its own); the other fields name the functions that the pass calls, in this order:
 *   bend     vec2 f(vec2 uv, float dist)                 moves the place where the picture is read (hot air)
 *   surface  vec3 f(vec3 colour, vec3 place, float dist) light or shade on ground and trees; place in metres: east, north, height
 *   over     vec3 f(vec3 colour, vec2 uv, float dist)    volume in front of the picture; dist is a large number for the sky
 *   finish   vec3 f(vec3 colour, vec2 uv)                the whole picture
 * Colours are linear, 0 to 1 for what a screen can show. In `over`, DEVELOPED is defined when a look has `develop`: then leave
 * colours above 1 as they are, the camera brings them to the screen.
 */
export interface ComposePiece {
  readonly glsl: string | readonly string[];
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
  /** Drawn already, but a part of it is still being prepared: a measurement waits for it. */
  readonly making?: boolean;
  /** Values of the simulation that its shaders read, for the switches that are on. */
  needs?(): readonly FieldName[];
  /**
   * Another light: called before each frame with the light of today in uSunLight, uSkyLight, uLightExposure, uFogColour, uFogDensity
   * and uSmokeNear. What it writes there is used by the smoke and by every look, not by the materials of src/render.
   */
  light?(view: Record<string, THREE.IUniform>, inside: SceneInside): void;
  /** True: its `finish` replaces the whole picture now (the heat camera). The costly walk through flames and smoke is then left out. */
  covers?(inside: SceneInside): boolean;
  /** Its own reduced picture, before the pieces are put together. */
  march?(frame: LookFrame): void;
  readonly compose?: ComposePiece;
  /**
   * The camera: makes its own small pictures (glare, brightness) from the joined picture, before `finish` is called. The joined
   * picture is linear and keeps what is brighter than the screen; bringing that to 0 to 1 is then the work of `finish`.
   */
  develop?(frame: LookFrame, joined: THREE.Texture): void;
  /**
   * True: it draws with objects of the scene and pictures of its own only, and never reads uPicture, uDepth or `scene` of the frame.
   * When this holds for every look that is on, the scene goes straight to the screen, without the full-screen pass.
   */
  readonly plain?: boolean;
  /** True: it can never be prepared on this map. The host then stops asking for frames for it. */
  readonly broken?: boolean;
  /** Something of it moves by itself now: the view keeps drawing. */
  readonly moving: boolean;
  dispose(): void;
}
