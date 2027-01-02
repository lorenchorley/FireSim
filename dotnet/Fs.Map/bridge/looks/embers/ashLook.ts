/**
 * H13 [falling ash]: the ground and the plants turn pale by the ash that the simulation laid there (layer `ash`, g/m2,
 * dotnet/Fs.Solver/Derived), and grey flakes sink past the eye where that ash grows. LOOKS.md says what is decoration.
 */
import * as THREE from 'three';
import { FuelType, type SimSnapshot } from '../../../../../src/core/types';
import { hash01 } from '../../../../../src/render/fields';
import { coloursShown } from '../camera/cameraInside';
import { GROUND_READ } from '../fieldsGlsl';
import type { ComposePiece, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { ASH_LAYER, layerOf, SIM_LAYER_GLSL, SimLayer } from '../simLayer';
import { Batch, ORDER, screenUniforms, fillScreen } from './batch';

/**
 * Ground that one gram of flakes hides (m2/g). Round flakes of 300 kg/m3, as much mass in each step of the logarithm of the size
 * from 0.1 to 2 mm (the flakes of AshFall.cs): 1.5 / density x the mean of 1 / size.
 */
const HIDES = ((1.5 / 300) * ((1 / 0.1e-3 - 1 / 2e-3) / Math.log(20))) / 1000;
/** Ash on burnt ground shows this much less (chosen): black ground must stay black for the eye, it says where the fire was. */
const ON_BURNT = 0.35;
/** Flakes in the box around the eye, and its side (m). */
const MOST = 9000;
const BOX = 40;
/** New ash (g/m2 in a minute) with which all flakes are drawn. */
const MANY = 2;
/** Fall of a drawn flake (m/s): the middle of the settling speeds of the calculation. */
const FALL = 1;
/** Two pictures farther apart than this (s) say nothing about how fast ash falls now. */
const APART = 600;
/** Flakes end at this height of the eye over the ground (m): about the height to which the calculation lifts ash. */
const HIGH = 250;

/** Part of a cell that the ash hides, 0 to 1. */
export function ashCover(ash: number, burnt: boolean, water: boolean): number {
  return water ? 0 : (1 - Math.exp(-HIDES * ash)) * (burnt ? ON_BURNT : 1);
}

/** Part of the flakes to draw for this much new ash (g/m2 in a minute), with the eye this high over the ground (m). */
export function flakesShown(rate: number, above: number): number {
  return rate > 0 ? Math.min(1, Math.sqrt(rate / MANY)) * (1 - THREE.MathUtils.smoothstep(above, 0.6 * HIGH, HIGH)) : 0;
}

const ASH_GLSL = /* glsl */ `
uniform sampler2D uH13Ash; uniform vec4 uH13Box; uniform float uH13On;
vec3 h13Surface(vec3 c, vec3 place, float dist) {
  if (uH13On < 0.5) return c;
  float cover = simLayer(uH13Ash, uH13Box, place.xy);
  if (cover < 0.004) return c;
  // It lies on ground and plants, not on a rock wall and not on the cut side of the map.
  float ground = groundAt(place.xy);
  if (place.z < ground - 12.0) return c;
  vec2 rise = vec2(groundAt(place.xy + vec2(5.0, 0.0)) - groundAt(place.xy - vec2(5.0, 0.0)), groundAt(place.xy + vec2(0.0, 5.0)) - groundAt(place.xy - vec2(0.0, 5.0))) / 10.0;
  cover *= 1.0 - smoothstep(0.8, 1.6, length(rise));
  float fine = 1.0 - smoothstep(60.0, 250.0, dist);
  cover = clamp(cover * (0.75 + 0.5 * simNoise(place.xy * 0.13) + fine * 0.5 * (simNoise(place.xy * 2.3) - 0.5)), 0.0, 1.0);
  // What glows or burns shows through: far redder than the reddest soil and rock.
  cover *= 1.0 - smoothstep(3.0, 4.5, c.r / max(c.b, 1e-3)) * smoothstep(0.08, 0.25, c.r);
  vec3 ash = vec3(0.44, 0.43, 0.41) * (0.55 * uSunLight + uSkyLight) * uLightExposure / 1.45;
  vec3 eye = vec3(0.30, 0.59, 0.11);
  // The shape below stays to be seen: what is dark between the leaves stays darker.
  ash *= 0.6 + 0.5 * smoothstep(0.0, 0.5, dot(c, eye) / max(dot(ash, eye), 1e-4));
  ash = mix(ash, uFogColour * uLightExposure, fogPart(dist));
  return mix(c, ash, 0.9 * cover);
}
`;

const FLAKE_VERT = /* glsl */ `
precision highp float;
uniform mat4 projectionMatrix; uniform mat4 viewMatrix; uniform vec3 cameraPosition;
uniform vec3 uH13Drift; uniform float uClock; uniform float uPxPerRad;
in vec3 position; in vec4 aSeed;
out vec2 vAt; out float vPart;
void main() {
  // The same flakes stand in every box of space: the eye can move through them.
  vec3 at = mod(aSeed.xyz * ${BOX}.0 + uH13Drift - cameraPosition, ${BOX}.0) - ${BOX / 2}.0;
  float turn = uClock * (1.5 + 3.0 * aSeed.w) + 40.0 * aSeed.w;
  at += 0.25 * vec3(sin(turn * 0.7), 0.0, cos(turn * 0.6));
  float dist = length(at);
  vec4 v = viewMatrix * vec4(cameraPosition + at, 1.0);
  float size = 0.012 + 0.030 * aSeed.w * aSeed.w, least = 0.8 * dist / uPxPerRad;
  vPart = min(1.0, size / least) * smoothstep(0.8, 2.5, dist) * (1.0 - smoothstep(${0.35 * BOX}.0, ${0.5 * BOX}.0, dist));
  size = max(size, least);
  vec2 p = position.xy * vec2(size * (0.35 + 0.65 * abs(sin(turn))), size);
  float s = sin(turn * 0.5), c = cos(turn * 0.5);
  v.xy += vec2(c * p.x - s * p.y, s * p.x + c * p.y);
  vAt = position.xy;
  gl_Position = projectionMatrix * v;
}
`;

const FLAKE_FRAG = /* glsl */ `
precision highp float;
uniform vec3 uSunLight; uniform vec3 uSkyLight; uniform float uLightExposure;
in vec2 vAt; in float vPart;
out vec4 result;
void main() {
  float a = (1.0 - smoothstep(0.55, 1.0, length(vAt))) * vPart * 0.85;
  if (a < 0.01) discard;
  vec3 c = clamp(vec3(0.50, 0.49, 0.47) * (0.55 * uSunLight + uSkyLight) * uLightExposure / 1.45, 0.0, 1.0);
  result = vec4(pow(c, vec3(1.0 / 2.2)) * a, a);
}
`;

export class AshLook implements Look {
  readonly ids: readonly LookId[] = ['h13'];
  private readonly layer = new SimLayer();
  private readonly shown: THREE.IUniform<number> = { value: 0 };
  private readonly screen = screenUniforms();
  private readonly drift = new THREE.Vector3();
  private readonly wind = new Float32Array(3);
  private readonly flakes: Batch;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private seen: SimSnapshot | null = null;
  /** New ash in each cell (g/m2 in a minute), from the last two pictures. */
  private rate: Float32Array | null = null;
  private clock = 0;
  /** Part of the flakes that is drawn now. */
  falling = 0;
  readonly compose: ComposePiece = {
    glsl: [GROUND_READ, SIM_LAYER_GLSL, ASH_GLSL], surface: 'h13Surface',
    uniforms: { uH13Ash: this.layer.texture, uH13Box: { value: this.layer.box }, uH13On: this.shown },
  }; // prettier-ignore

  constructor(view: Record<string, THREE.IUniform>) {
    this.flakes = new Batch('h13 flakes', FLAKE_VERT, FLAKE_FRAG, { ...view, ...this.screen, uH13Drift: { value: this.drift } }, 4, [['aSeed', 4]], true, ORDER + 0.06);
    const seeds = new Float32Array(MOST * 4);
    for (let i = 0; i < seeds.length; i++) seeds[i] = hash01(i, 51 + (i % 4));
    this.flakes.load(seeds, MOST);
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.seen = null;
    this.rate = null;
    if (!on.has('h13')) this.flakes.mesh.visible = false;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene().add(new THREE.Mesh(this.flakes.mesh.geometry, this.flakes.mesh.material));
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.compiling === 'done';
  }

  private read(snap: SimSnapshot, ash: Float32Array, fuel: { type: ArrayLike<number> } | null): void {
    const before = layerOf(this.seen, ASH_LAYER);
    const minutes = (snap.time - (this.seen?.time ?? 0)) / 60;
    // After a jump in time nothing falls until the next picture.
    this.rate = before && before.length === ash.length && minutes > 0 && minutes <= APART / 60 ? ash.map((v, k) => Math.max(0, v - before[k]!) / minutes) : null;
    const type = fuel?.type.length === ash.length ? fuel.type : null;
    this.layer.fill(snap.fire, (k) => ashCover(ash[k]!, snap.fire.arrivalTime[k]! <= snap.time, type?.[k] === FuelType.Water));
  }

  /** New ash at a place (g/m2 in a minute). */
  rateAt(x: number, y: number): number {
    const g = this.seen?.fire.grid;
    if (!g || !this.rate) return 0;
    const i = Math.round((x - g.x0) / g.cellSize);
    const j = Math.round((y - g.y0) / g.cellSize);
    return i < 0 || j < 0 || i >= g.nx || j >= g.ny ? 0 : this.rate[j * g.nx + i]!;
  }

  march(frame: LookFrame): void {
    const { inside, clock } = frame;
    const { snap, hf, sampler } = inside;
    const ash = layerOf(snap, ASH_LAYER);
    if (ash && snap !== this.seen) this.read(snap!, ash, inside.fuel);
    this.seen = snap;
    const on = ash !== null && !coloursShown(inside);
    this.shown.value = on ? 1 : 0;
    const eye = frame.view.uCameraPlace!.value as THREE.Vector3;
    const above = Math.max(1, eye.z - (hf?.heightAt(eye.x, eye.y) ?? 0));
    // Calm picture, or a system that asks for less motion: no flakes, the pale ground stays.
    this.falling = on && !inside.motionQuery?.matches ? flakesShown(this.rateAt(eye.x, eye.y), above) : 0;
    const dt = Math.min(0.1, Math.max(0, clock - this.clock));
    this.clock = clock;
    if (this.falling === 0) return;
    if (this.flakes.mesh.parent !== inside.scene) inside.scene.add(this.flakes.mesh);
    if (sampler) sampler.wind(eye.x, eye.y, eye.z, above, this.wind);
    // Drawn world: east, up, south.
    this.drift.add(new THREE.Vector3(this.wind[0]!, this.wind[2]! - FALL, -this.wind[1]!).multiplyScalar(dt));
    for (const a of ['x', 'y', 'z'] as const) this.drift[a] = THREE.MathUtils.euclideanModulo(this.drift[a], BOX);
    fillScreen(this.screen, frame, false);
    this.flakes.show(true, this.falling);
  }

  get moving(): boolean {
    return this.falling > 0;
  }

  dispose(): void {
    this.layer.dispose();
    this.flakes.dispose();
  }
}
