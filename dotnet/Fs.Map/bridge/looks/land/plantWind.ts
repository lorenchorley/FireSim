/**
 * H18 [wind in grass and trees]: the simulated wind near the ground (the 10 m wind of the air model, which the fire changes too), as one
 * picture that the shaders of the plants, of the grass and of the leaves in the air read at their own place. Gusts are decoration: a
 * pattern of stronger and weaker wind that travels with the mean of the simulated wind. The snapshot is read and never written.
 */
import * as THREE from 'three';
import type { AtmosphereSampler } from '../../../../../src/render/atmosphereSampler';

/** A new simulated wind comes in over this many seconds: a plant must not jump. */
export const BLEND_S = 1.5;
/** Size of the large and the small gusts (m), and the way after which the pattern repeats: 251 is the period of the noise. */
const GUST_M = [90, 30] as const;
export const REPEAT_M = GUST_M[0] * 251;

/** How far the top of a tree goes: a part of its height that no wind passes, and the wind (m/s) at which it is at 63 % of that. */
const BEND = 0.15;
const BEND_MS = 14;

/** The wind and the gusts at a place. */
export const WIND_READ = /* glsl */ `
uniform highp sampler2D uWindMap;   // east, north: the wind before, the wind now (m/s)
uniform vec4 uWindPlace;            // west edge, south edge, width, height
uniform float uWindMix;
uniform vec2 uGustShift;            // the way that the gusts have moved (m)
uniform float uWindClock;
uniform float uWindOn;
uniform float uWindMoves;           // 0: calm picture, nothing moves
vec2 windAt(vec2 p) { vec4 w = textureLod(uWindMap, (p - uWindPlace.xy) / uWindPlace.zw, 0.0); return mix(w.xy, w.zw, uWindMix); }
float gustHash(vec2 i) { vec2 q = fract(mod(i, 251.0) * vec2(0.1031, 0.1030)); q += dot(q, q.yx + 33.33); return fract((q.x + q.y) * q.x); }
float gustNoise(vec2 p) { vec2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f); return mix(mix(gustHash(i), gustHash(i + vec2(1.0, 0.0)), u.x), mix(gustHash(i + vec2(0.0, 1.0)), gustHash(i + vec2(1.0, 1.0)), u.x), u.y); }
/** 0 between two gusts, 1 in the middle of one, 0.5 on average. */
float gustAt(vec2 p) {
  if (uWindMoves < 0.5) return 0.5;
  vec2 q = p - uGustShift;
  return smoothstep(0.2, 0.8, 0.68 * gustNoise(q / ${GUST_M[0]}.0) + 0.32 * gustNoise(q / ${GUST_M[1]}.0));
}
`;

/** How a plant bends. After WIND_READ. The close mesh, the simple one, the far picture and the flames of a crown all use it, so none jumps against another. */
export const WIND_BEND = /* glsl */ `
/** Part of the wind that a plant still catches: a plant without its leaves much less. age: seconds since the fire came. */
float sailOf(float age, float crown, float low, float scorch) {
  if (age <= 0.0) return 1.0;
  return crown > 0.5 ? mix(1.0, low > 0.5 ? 0.15 : 0.3, smoothstep(10.0, 75.0, age)) : 1.0 - 0.25 * smoothstep(0.7, 0.8, scorch) * smoothstep(60.0, 400.0, age);
}
float windPull(float speed) { return 1.0 - exp(-speed / ${BEND_MS}.0); }
/** Where the wind of its place moves a point at the height h01 (0 to 1) of a plant of H metres. */
vec3 windBend(vec2 at, float h01, float H, vec2 chance, float sail) {
  vec2 w = windAt(at);
  float s = length(w);
  if (s < 0.05) return vec3(0.0);
  // Small plants bend further and swing faster.
  float k = ${BEND} * windPull(s) * mix(2.4, 1.0, smoothstep(0.6, 8.0, H)) * sail, gust = gustAt(at);
  float turn = uWindClock * mix(4.2, 1.1, smoothstep(1.0, 20.0, H)) * (0.85 + 0.3 * chance.y) + chance.x * 40.0;
  float along = 0.45 + 1.1 * gust + uWindMoves * 0.25 * sin(turn) * (0.4 + gust), across = uWindMoves * 0.12 * sin(turn * 0.77 + chance.y * 20.0) * (0.4 + gust);
  vec2 d = w / s, m = (d * along + vec2(-d.y, d.x) * across) * k;
  float part = pow(clamp(h01, 0.0, 1.0), 1.7) * H;
  return vec3(m.x, -0.5 * dot(m, m), -m.y) * part;
}
`;

export class PlantWind {
  readonly u: Record<string, THREE.IUniform>;
  /** The strongest wind of the map (m/s). */
  strongest = 0;
  /** Counts the new winds. */
  serial = 0;
  private map: THREE.DataTexture;
  private of: AtmosphereSampler | null = null;
  private calm = false;
  private on = false;

  constructor() {
    this.map = winds(new Float32Array(4), 1, 1);
    const v = (value: unknown): THREE.IUniform => ({ value });
    this.u = { uWindMap: v(this.map), uWindPlace: v(new THREE.Vector4(0, 0, 1, 1)), uWindMix: v(1), uGustShift: v(new THREE.Vector2()), uWindClock: v(0), uWindOn: v(0), uWindMoves: v(1) };
  }

  setOn(on: boolean): void {
    this.on = on;
    if (!on) this.u.uWindOn!.value = 0;
  }

  /** The plants move now. */
  get moving(): boolean {
    return this.on && !this.calm && this.strongest > 0.5;
  }

  /** Before each drawn frame. `dt`: seconds since the one before, 0 while the view holds still. `calm`: nothing may move. `whole`: a picture out of turn, without a slow change. */
  step(sampler: AtmosphereSampler | null, dt: number, calm: boolean, whole = false): void {
    const { u } = this;
    u.uWindOn!.value = this.on && sampler ? 1 : 0;
    if (!this.on || !sampler) return;
    this.calm = calm;
    u.uWindMoves!.value = calm ? 0 : 1;
    if (sampler !== this.of) this.take(sampler);
    const still = calm || whole || dt === 0;
    u.uWindMix!.value = still ? 1 : Math.min(1, (u.uWindMix!.value as number) + dt / BLEND_S);
    if (calm) return;
    u.uWindClock!.value = (u.uWindClock!.value as number) + dt;
    const shift = u.uGustShift!.value as THREE.Vector2;
    shift.set((shift.x + this.mean[0] * dt) % REPEAT_M, (shift.y + this.mean[1] * dt) % REPEAT_M);
  }

  /** Mean of the simulated wind near the ground (m/s, east and north). */
  mean: [number, number] = [0, 0];

  private take(sampler: AtmosphereSampler): void {
    const { atm } = sampler;
    const cells = (atm?.grid.nx ?? 0) * (atm?.grid.ny ?? 0);
    // The rule of surfaceWind: without a wind near the ground that of the weather stands for the whole map.
    const g = atm && atm.grid.nx >= 2 && atm.surfaceU.length >= cells && atm.surfaceV.length >= cells ? atm.grid : null;
    const [nx, ny] = g ? [g.nx, g.ny] : [1, 1];
    const old = this.map.image as unknown as { data: Float32Array<ArrayBuffer>; width: number; height: number };
    const same = this.of !== null && old.width === nx && old.height === ny;
    const mix = this.u.uWindMix!.value as number;
    const data = same ? old.data : new Float32Array(nx * ny * 4);
    const wind = [0, 0];
    let [east, north] = [0, 0];
    this.strongest = 0;
    for (let k = 0; k < nx * ny; k++) {
      if (g) sampler.surfaceWind(g.x0 + (k % nx) * g.cellSize, g.y0 + Math.floor(k / nx) * g.cellSize, wind);
      else [wind[0], wind[1]] = sampler.ambient;
      // What is shown now is where the change starts from.
      for (const c of [0, 1]) data[k * 4 + c] = same ? data[k * 4 + c]! + (data[k * 4 + c + 2]! - data[k * 4 + c]!) * mix : wind[c]!;
      data.set(wind, k * 4 + 2);
      east += wind[0]!;
      north += wind[1]!;
      this.strongest = Math.max(this.strongest, Math.hypot(wind[0]!, wind[1]!));
    }
    this.of = sampler;
    this.serial++;
    this.mean = [east / (nx * ny), north / (nx * ny)];
    if (same) this.map.needsUpdate = true;
    else {
      this.map.dispose();
      this.map = this.u.uWindMap!.value = winds(data, nx, ny);
      const place = this.u.uWindPlace!.value as THREE.Vector4;
      if (g) place.set(g.x0 - g.cellSize / 2, g.y0 - g.cellSize / 2, nx * g.cellSize, ny * g.cellSize);
      else place.set(0, 0, 1, 1);
    }
    this.u.uWindMix!.value = same ? 0 : 1;
  }

  dispose(): void {
    this.map.dispose();
  }
}

function winds(data: Float32Array<ArrayBuffer>, w: number, h: number): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, THREE.RGBAFormat, THREE.FloatType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
