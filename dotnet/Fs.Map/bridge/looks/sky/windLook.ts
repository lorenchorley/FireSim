/**
 * J17 [the wind change]: dust and ash over the ground where the simulated wind has turned (windTurn.ts), in streaks that run with
 * the wind of the whole map. That the smoke swings round and that the long side of the fire becomes its front is in the simulated
 * smoke and fire: the looks of the lane of fire and smoke draw it, nothing is added here.
 */
import * as THREE from 'three';
import type { WeatherSeries } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { GROUND_READ, NOISE_READ } from '../fieldsGlsl';
import type { LookFields } from '../fields';
import type { LookId } from '../looks';
import type { ComposePiece, Look, TodayPart } from '../lookTypes';
import { dustOf, LOOK_BACK_S, WindBefore } from './windTurn';

/** A new snapshot comes in over this many seconds, as the smoke does. */
const FADE_S = 1.2;

const DUST_PIECE = /* glsl */ `
uniform sampler2D uDust;         // dust now, dust with the snapshot before
uniform vec4 uDustPlace;
uniform float uDustOn;           // 0: the wind has not turned
uniform float uDustMix;
uniform vec3 uDustWind;          // where the wind of the whole map goes now (east, north, length 1), and its speed (m/s)
uniform vec3 uDustWindOld;       // the same with the snapshot before
/** Long streaks that run with the wind. The streaks of the snapshot before keep their own way while they fade. */
float dustStreaks(vec2 p, vec3 wind) {
  float along = dot(p, wind.xy) - wind.z * uClock, across = dot(p, vec2(-wind.y, wind.x));
  float wide = textureLod(uNoise, vec3(along / 1500.0, across / 420.0, uClock * 0.004), 0.0).g;
  float fine = textureLod(uNoise, vec3(across / 130.0, along / 700.0, uClock * 0.007), 0.0).g;
  return smoothstep(0.30, 0.72, wide * 0.55 + fine * 0.45);
}
vec3 dustGround(vec3 c, vec3 place, float dist) {
  if (uDustOn <= 0.0) return c;
  vec2 uv = (place.xy - uDustPlace.xy) / uDustPlace.zw, rim = clamp(min(uv, 1.0 - uv) * 20.0, 0.0, 1.0);
  vec2 d = textureLod(uDust, uv, 0.0).rg * vec2(uDustMix, 1.0 - uDustMix) * rim.x * rim.y;
  if (d.x + d.y <= 0.004) return c;
  float amount = 0.0;
  if (d.x > 0.002) amount += d.x * (0.08 + 0.92 * dustStreaks(place.xy, uDustWind));
  if (d.y > 0.002) amount += d.y * (0.08 + 0.92 * dustStreaks(place.xy, uDustWindOld));
  // The layer is thin: a look along the ground goes through much of it, a look from above through little. Trees stand out of it.
  float above = max(place.z - groundAt(place.xy), 0.0);
  float down = max((uCameraPlace.z - place.z) / max(dist, 1.0), 0.0);
  float way = min(dist, 22.0 / max(down, 0.06)) * exp(-above / 14.0);
  // At most 32 % of what lies behind is hidden: burnt ground stays dark, because it can be a refuge; flames and roads stay visible.
  // Without daylight dust is hardly seen.
  float part = 0.32 * (1.0 - 0.6 * uNight) * (1.0 - exp(-amount * way * 0.022));
  vec3 dust = vec3(0.38, 0.32, 0.26) * (uSunLight * 0.55 + uSkyLight) * uLightExposure;
  return mix(c, dust, part);
}
`;

export class WindLook implements Look {
  readonly ids: readonly LookId[] = ['j17'];
  readonly compose: ComposePiece;
  private readonly before: WindBefore;
  private readonly u: Record<string, THREE.IUniform>;
  private texture: THREE.DataTexture;
  private of: unknown = null;
  private fuel: unknown = null;
  private lastMs = 0;
  private there = false;
  /** Time on the processor for the last snapshot (ms). */
  dataMs = 0;

  constructor(private readonly fields: LookFields, weather: () => { series: WeatherSeries; start: number } | null) {
    this.before = new WindBefore(weather);
    this.texture = picture(new Float32Array(2), 1, 1);
    this.u = { uDust: { value: this.texture }, uDustPlace: { value: new THREE.Vector4(0, 0, 1, 1) }, uDustOn: { value: 0 }, uDustMix: { value: 1 }, uDustWind: { value: new THREE.Vector3(1, 0, 0) }, uDustWindOld: { value: new THREE.Vector3(1, 0, 0) } };
    this.compose = { glsl: [NOISE_READ, GROUND_READ, DUST_PIECE], uniforms: this.u, surface: 'dustGround' };
  }

  setOn(): void {
    // One switch: the host asks for this look only while it is on.
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(): boolean {
    return this.fields.noiseReady();
  }

  light(_view: Record<string, THREE.IUniform>, inside: SceneInside): void {
    const now = performance.now();
    this.u.uDustMix!.value = Math.min(1, (this.u.uDustMix!.value as number) + Math.min(0.25, (now - this.lastMs) / 1000) / FADE_S);
    this.lastMs = now;
    const { snap, fuel, layers } = inside;
    if (snap && (this.of !== snap || this.fuel !== fuel)) {
      this.of = snap;
      this.fuel = fuel;
      this.before.note(snap);
      const w = snap.stats?.weather;
      this.fill(dustOf(snap, fuel, this.before.at(snap.time - LOOK_BACK_S)), w?.windDir10 ?? 0, w?.windSpeed10 ?? 0);
      this.dataMs = performance.now() - now;
    }
    // The coloured layers keep the colours of their keys (GRAPHICS.md rule 3).
    const coloured = layers.overlay !== 'none' || layers.zones || (layers.vegetation && layers.canopyStyle === 'coded');
    this.u.uDustOn!.value = this.there && !coloured ? 1 : 0;
  }

  /** The new dust comes in and the old goes out over FADE_S, also when the new or the old is none. */
  private fill(f: ReturnType<typeof dustOf>, from: number, speed: number): void {
    const old = this.texture.image as { data: Float32Array; width: number; height: number };
    const mix = this.u.uDustMix!.value as number;
    const place = this.u.uDustPlace!.value as THREE.Vector4;
    const kept = this.there && (!f || (old.width === f.nx && old.height === f.ny && place.x === f.place[0] && place.y === f.place[1]));
    const data = f?.data ?? new Float32Array(old.data.length);
    let left = 0;
    for (let o = 0; kept && o < data.length; o += 2) left = Math.max(left, (data[o + 1] = old.data[o + 1]! * (1 - mix) + old.data[o]! * mix));
    this.there = f !== null || left > 0.004;
    if (!this.there) return;
    if (f && (old.width !== f.nx || old.height !== f.ny)) {
      this.texture.dispose();
      this.texture = this.u.uDust!.value = picture(f.data, f.nx, f.ny);
    } else {
      old.data = data;
      this.texture.needsUpdate = true;
    }
    if (f) place.set(...f.place);
    const a = (from * Math.PI) / 180;
    const wind = this.u.uDustWind!.value as THREE.Vector3;
    (this.u.uDustWindOld!.value as THREE.Vector3).copy(wind);
    wind.set(-Math.sin(a), -Math.cos(a), speed);
    this.u.uDustMix!.value = 0;
  }

  get moving(): boolean {
    return (this.u.uDustOn!.value as number) > 0;
  }

  dispose(): void {
    this.texture.dispose();
  }
}

function picture(data: Float32Array, w: number, h: number): THREE.DataTexture {
  const t = new THREE.DataTexture(data as Float32Array<ArrayBuffer>, w, h, THREE.RGFormat, THREE.FloatType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.needsUpdate = true;
  return t;
}
