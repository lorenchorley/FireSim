/**
 * What rises from ground that has burnt, in one draw: thin threads of smoke (G16), the last of them hours later with veils of haze
 * low over the ground (H17), and steam while it rains (J13). Ribbons that lean with the simulated wind. Where they may stand comes
 * from the fire field (burnt, how long ago, how much fuel is gone) and the simulated rain; which places have one, and their curls, are decoration.
 */
import * as THREE from 'three';
import type { FireField } from '../../../../../src/core/types';
import { FOG, TONEMAP } from '../../../../../src/render/glsl';
import { fuelGone } from './burnField';

/** The most threads at one time, and how many parts a ribbon has. */
const MOST = 3000;
const PARTS = 8;

/** Places (local metres) in burnt cells, one in a cell: east, north, height, rank 0 to 1, time of arrival, fuel gone (kg/m2). */
export function threadPlaces(fire: FireField, time: number, heightAt: (x: number, y: number) => number, most = MOST): Float32Array<ArrayBuffer> {
  const { nx, cellSize: h, x0, y0 } = fire.grid;
  const found: number[] = [];
  for (let k = 0; k < fire.arrivalTime.length; k++) if (fire.arrivalTime[k]! <= time) found.push(k);
  // Ranks belong to the cell, so a thread stays where it is from one snapshot to the next.
  const rank = (k: number, salt: number): number => {
    let v = Math.imul(k + 1, 0x9e3779b1) ^ Math.imul(salt, 0x85ebca6b);
    v = Math.imul(v ^ (v >>> 15), 0x2c1b3c6d);
    v = Math.imul(v ^ (v >>> 12), 0x297a2d39);
    return ((v ^ (v >>> 15)) >>> 0) / 4294967296;
  };
  const kept = found.length > most ? found.filter((k) => rank(k, 1) < most / found.length).slice(0, most) : found;
  const out = new Float32Array(kept.length * 6);
  kept.forEach((k, i) => {
    const x = x0 + ((k % nx) + 0.8 * (rank(k, 2) - 0.5)) * h;
    const y = y0 + (Math.floor(k / nx) + 0.8 * (rank(k, 3) - 0.5)) * h;
    out.set([x, y, heightAt(x, y), rank(k, 1), fire.arrivalTime[k]!, fuelGone(fire.intensity[k]!, fire.ros[k]!)], i * 6);
  });
  return out;
}

const VERT = /* glsl */ `
uniform float uVex; uniform float uTime; uniform float uMove; uniform float uPixelMetres; uniform vec2 uWind;
uniform float uSmokeOn; uniform float uAfterOn; uniform float uRain; // G16, H17, simulated rain now (mm/h) while J13 is on
attribute vec3 aFoot; attribute vec3 aWhat; // rank, arrival, fuel gone
varying vec2 vAt; varying float vSeed; varying float vPart; varying float vDist; varying float vSteam; varying float vHaze;
void main() {
  vec3 foot = vec3(aFoot.x, aFoot.z * uVex, -aFoot.y);
  float dist = distance(cameraPosition, foot), rank = aWhat.x, age = uTime - aWhat.y;
  // Dies down with the time since the fire; more fuel gone, more to smoulder. Few and tall far away, more and small close by.
  float fuel = smoothstep(0.5, 1.6, aWhat.z), speed = length(uWind);
  float left = uSmokeOn * smoothstep(60.0, 240.0, age) * exp(-age / 5400.0) * fuel;
  // The morning after: what smokes after an hour dies down over a day and more, not over hours.
  left = max(left, uAfterOn * 0.6 * smoothstep(1800.0, 5400.0, age) * exp(-age / 150000.0) * fuel);
  // Rain on ground that is still hot: many short white plumes, more in stronger rain, fewer as the ground cools. Most places steam then and do not smoke.
  float steam = min(1.0, uRain / 6.0) * smoothstep(20.0, 90.0, age) * exp(-age / 2400.0) * fuel;
  vSteam = step(fract(rank * 53.7), 2.0 * steam);
  left = mix(left, steam, vSteam);
  float near = 1.0 - smoothstep(140.0, 420.0, dist);
  float big = step(rank, mix(0.035, 0.12, vSteam) * left);
  float shown = max(big, near * step(rank, mix(0.55, 2.0, vSteam) * left));
  // Haze: a few wide veils close to the ground, only in weak wind, hours after the fire.
  // A number of its own: in a large fire only places with a low rank are kept (threadPlaces).
  vHaze = step(0.92, fract(rank * 211.7)) * uAfterOn * smoothstep(7200.0, 14400.0, age) * (1.0 - smoothstep(1.5, 4.5, speed));
  // Steam also lies in banks over the hot ground.
  float bank = vSteam * step(0.6, fract(rank * 313.3)) * min(1.0, 2.0 * steam);
  vHaze = max(bank, vHaze);
  if (vHaze > 0.0) { big = 1.0; vSteam = step(0.001, bank); shown = vHaze; }
  if (shown < 0.01) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  float seed = fract(rank * 971.3);
  float tall = mix(mix(7.0, 20.0, seed), mix(50.0, 110.0, seed), big) * mix(1.0, 0.4, vSteam);
  if (vHaze > 0.0) tall = mix(mix(20.0, 38.0, seed), mix(7.0, 13.0, seed), vSteam); // the haze must rise over the trees to be seen
  float h = position.y * tall;
  vec2 lean = uWind * min(0.7, 0.10 * speed) / max(speed, 0.1);
  float s = seed * 40.0, curl = (sin(h * 0.33 - uMove * 0.7 + s) + 0.5 * sin(h * 0.81 - uMove * 1.1 + 2.0 * s)) * 0.035 * h * (big > 0.5 ? 0.35 : 1.0);
  vec2 side0 = vec2(-uWind.y, uWind.x) / max(speed, 0.1);
  vec3 at = foot + vec3(lean.x * h, h, -lean.y * h) + vec3(side0.x, 0.0, -side0.y) * curl;
  vec3 look = cameraPosition - at, side = normalize(cross(vec3(lean.x, 1.0, -lean.y), look));
  float wide = mix(0.10, 1.2, big) + mix(0.10, 0.13, big) * h, least = 0.9 * uPixelMetres * dist;
  wide *= 1.0 + 1.8 * vSteam;
  if (vHaze > 0.0) wide = mix(35.0, 75.0, seed) * mix(1.0, 0.4, vSteam);
  vPart = shown * mix(0.55, 0.62 * (1.0 - smoothstep(1800.0, 4500.0, dist)), big) * min(1.0, wide / least) * (big > 0.5 ? 1.0 : near) * (1.0 + 0.5 * vSteam);
  if (vHaze > 0.0) vPart = 0.55 * vHaze * smoothstep(mix(60.0, 12.0, vSteam), mix(180.0, 50.0, vSteam), dist) * (1.0 - smoothstep(1500.0, 3500.0, dist));
  at += side * position.x * max(wide, least) * 2.0;
  vAt = vec2(position.x, position.y); vSeed = s; vDist = dist;
  gl_Position = projectionMatrix * viewMatrix * vec4(at, 1.0);
}
`;

const FRAG = /* glsl */ `
${TONEMAP}
${FOG}
uniform vec3 uSunColour; uniform float uSunI; uniform vec3 uSkyAmb; uniform float uAmbI; uniform float uMove;
varying vec2 vAt; varying float vSeed; varying float vPart; varying float vDist; varying float vSteam; varying float vHaze;
float tdHash(vec2 i) { vec2 q = fract(mod(i, 251.0) * vec2(0.1031, 0.1030)); q += dot(q, q.yx + 33.33); return fract((q.x + q.y) * q.x); }
float tdNoise(vec2 p) { vec2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f); return mix(mix(tdHash(i), tdHash(i + vec2(1, 0)), u.x), mix(tdHash(i + vec2(0, 1)), tdHash(i + vec2(1, 1)), u.x), u.y); }
void main() {
  float x = vAt.x * 2.0, y = vAt.y;
  float a = exp(-3.2 * x * x) * (1.0 - smoothstep(0.8, 1.0, abs(x)));
  bool haze = vHaze > 0.0;
  a *= haze ? 0.55 + 0.6 * tdNoise(vec2(x * 3.0 + vSeed + 0.02 * uMove, y * 1.5)) : 0.35 + 0.9 * tdNoise(vec2(x * 1.6 + vSeed, y * 9.0 - uMove * 0.55 + vSeed));
  a *= smoothstep(0.0, haze ? 0.35 : 0.05, y) * (1.0 - smoothstep(haze ? 0.4 : 0.25, 1.0, y)) * vPart;
  if (a < 0.004) discard;
  vec3 c = fsDisplay(mix(vec3(0.62, 0.60, 0.58), vec3(0.86, 0.87, 0.88), vSteam) * (uSunColour * uSunI * 0.55 + uSkyAmb * uAmbI) / LIGHT_REF);
  gl_FragColor = vec4(fsFog(c, vDist), min(a, 0.75));
  #include <colorspace_fragment>
}
`;

export class Threads {
  readonly mesh: THREE.Mesh;
  private readonly material: THREE.ShaderMaterial;
  private readonly geometry = new THREE.InstancedBufferGeometry();
  readonly wind = new THREE.Vector2();
  /** G16 and H17 on (1 or 0), and the rain now (mm/h, 0 while J13 is off). */
  readonly smoke: THREE.IUniform<number> = { value: 0 };
  readonly after: THREE.IUniform<number> = { value: 0 };
  readonly rain: THREE.IUniform<number> = { value: 0 };
  private buffer: THREE.InstancedInterleavedBuffer | null = null;

  constructor(move: THREE.IUniform) {
    const at: number[] = [];
    const index: number[] = [];
    for (let i = 0; i <= PARTS; i++) at.push(-0.5, i / PARTS, 0, 0.5, i / PARTS, 0);
    for (let i = 0; i < PARTS; i++) index.push(2 * i, 2 * i + 1, 2 * i + 2, 2 * i + 1, 2 * i + 3, 2 * i + 2);
    this.geometry.setAttribute('position', new THREE.Float32BufferAttribute(at, 3));
    this.geometry.setIndex(index);
    this.geometry.instanceCount = 0;
    this.material = new THREE.ShaderMaterial({ vertexShader: VERT, fragmentShader: FRAG, uniforms: { uMove: move, uWind: { value: this.wind }, uSmokeOn: this.smoke, uAfterOn: this.after, uRain: this.rain }, transparent: true, depthWrite: false, side: THREE.DoubleSide, toneMapped: false });
    this.mesh = new THREE.Mesh(this.geometry, this.material);
    this.mesh.name = 'looks-threads';
    this.mesh.frustumCulled = false;
    // Over the ground and the trees, below the flames (5), the embers and the smoke (8) of today.
    this.mesh.renderOrder = 4;
  }

  /** Light, time and relief come from today's uniforms: the same objects. */
  share(today: Record<string, THREE.IUniform>): void {
    for (const k of ['uVex', 'uTime', 'uPixelMetres', 'uSunColour', 'uSunI', 'uSkyAmb', 'uAmbI', 'uExposure', 'uFogColour', 'uFogDensity']) this.material.uniforms[k] = today[k]!;
  }

  set(places: Float32Array<ArrayBuffer>): void {
    const count = places.length / 6;
    if (count === 0) {
      this.geometry.instanceCount = 0;
      return;
    }
    if (!this.buffer || this.buffer.array.length < places.length) {
      // A larger buffer needs new attributes; the old ones go with the geometry's memory on the card.
      this.geometry.dispose();
      this.buffer = new THREE.InstancedInterleavedBuffer(new Float32Array(Math.max(places.length, 6 * 256) * 2), 6);
      this.geometry.setAttribute('aFoot', new THREE.InterleavedBufferAttribute(this.buffer, 3, 0));
      this.geometry.setAttribute('aWhat', new THREE.InterleavedBufferAttribute(this.buffer, 3, 3));
    }
    (this.buffer.array as Float32Array).set(places);
    this.buffer.needsUpdate = true;
    this.geometry.instanceCount = count;
  }

  get count(): number {
    return this.geometry.instanceCount;
  }

  dispose(): void {
    this.geometry.dispose();
    this.material.dispose();
  }
}
