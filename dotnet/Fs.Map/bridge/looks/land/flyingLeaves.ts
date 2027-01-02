/**
 * H18: leaves that turn over and dust that a gust lifts, near the eye. Each one keeps its place in a square that goes with the eye and is moved by
 * the simulated wind there. Where there are trees there are leaves, on open ground there is dust (windPlaces.ts); which one is where is decoration.
 */
import * as THREE from 'three';
import { FOG, TONEMAP } from '../../../../../src/render/glsl';
import { GROUND_READ } from '../fieldsGlsl';
import { WIND_READ } from './plantWind';

/** Side of the square around the eye (m). */
export const SQUARE_M = 110;
/** Parts of the speed of the wind that they move with. */
const SPEEDS = [0.5, 0.7, 0.9] as const;
/** Higher above the ground than this the eye sees none of them (m). */
const EYE_M = 90;

const VERT = /* glsl */ `
${GROUND_READ}
${WIND_READ}
uniform float uVex;
uniform vec2 uEye;
uniform vec2 uFlown[3];
uniform sampler2D uWindPlaces; uniform vec4 uWindPlacesAt;
attribute vec4 aSeed;
varying vec2 vAt; varying float vDust; varying float vSeed; varying float vPart; varying float vDist;
void main() {
  const float B = ${SQUARE_M}.0;
  float rank = fract(aSeed.w * 17.31), dust = step(0.62, aSeed.w);
  vec2 p = uEye + mod(aSeed.xy * B + uFlown[int(aSeed.w * 2.999)] - uEye + 0.5 * B, B) - 0.5 * B;
  vec2 w = windAt(p);
  float s = length(w), gust = gustAt(p), t = uWindClock * (3.0 + 4.0 * rank) + aSeed.z * 40.0;
  vec3 here = texture2D(uWindPlaces, (p - uWindPlacesAt.xy) / uWindPlacesAt.zw).rgb;
  // A few at 4 m/s, all of them in the gusts of a strong wind.
  float strong = smoothstep(4.0, 13.0, s) * smoothstep(0.35, 0.85, gust) * uWindMoves;
  float shown = smoothstep(0.0, 0.2, (dust > 0.5 ? here.b : here.g) * strong - rank * 0.8);
  vec3 at = vec3(p.x, 0.0, -p.y);
  float up = dust > 0.5 ? 0.35 : 0.15 + (0.6 + 4.5 * aSeed.z * aSeed.z) * abs(sin(t * 0.19));
  if (dust < 0.5) at.xz += 0.5 * vec2(sin(t * 0.41), cos(t * 0.33));
  at.y = (groundAt(vec2(at.x, -at.z)) * uVex) + up;
  vec3 toCam = cameraPosition - at;
  vDist = length(toCam);
  shown *= smoothstep(1.2, 3.0, vDist) * (1.0 - smoothstep(0.38 * B, 0.5 * B, max(abs(p.x - uEye.x), abs(p.y - uEye.y))));
  if (shown <= 0.01) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  vec3 world;
  if (dust > 0.5) {
    vec3 look = toCam / vDist, along = vec3(w.x, 0.0, -w.y) / max(s, 0.1);
    vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), look) + vec3(1e-5, 0.0, 0.0));
    float wide = (1.6 + 1.6 * rank) * (1.0 + 0.8 * abs(dot(right, along)));
    world = at + right * position.x * wide + vec3(0.0, 1.0, 0.0) * (position.y + 0.25) * (0.7 + 0.6 * rank);
  } else {
    float a = t, b = t * 0.63;
    vec3 x = vec3(cos(a), sin(a), 0.0), y = vec3(-sin(a) * cos(b), cos(a) * cos(b), sin(b));
    world = at + (x * position.x + y * position.y * 0.42) * (0.09 + 0.07 * rank) * shown;
  }
  vAt = position.xy * 2.0; vDust = dust; vSeed = aSeed.w * 40.0; vPart = shown;
  gl_Position = projectionMatrix * viewMatrix * vec4(world, 1.0);
}
`;

const FRAG = /* glsl */ `
${TONEMAP}
${FOG}
uniform vec3 uSunColour; uniform float uSunI; uniform vec3 uSkyAmb; uniform float uAmbI;
varying vec2 vAt; varying float vDust; varying float vSeed; varying float vPart; varying float vDist;
void main() {
  float r = dot(vAt, vAt), a;
  vec3 c;
  if (vDust > 0.5) {
    if (r >= 1.0) discard;
    a = 0.13 * (1.0 - r) * (1.0 - r) * vPart;
    c = vec3(0.60, 0.49, 0.36);
  } else {
    // Pointed at both ends.
    if (abs(vAt.y) > 1.0 - vAt.x * vAt.x) discard;
    a = 1.0;
    float one = fract(vSeed * 3.7);
    c = one < 0.5 ? vec3(0.20, 0.085, 0.03) : one < 0.75 ? vec3(0.30, 0.20, 0.085) : vec3(0.10, 0.12, 0.04);
  }
  c = fsDisplay(c * (uSunColour * uSunI * 0.55 + uSkyAmb * uAmbI) / LIGHT_REF);
  gl_FragColor = vec4(fsFog(c, vDist), a);
  #include <colorspace_fragment>
}
`;

export class FlyingLeaves {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;
  private readonly flown = SPEEDS.map(() => new THREE.Vector2());

  constructor(uniforms: Record<string, THREE.IUniform>, count: number) {
    const card = new THREE.PlaneGeometry(1, 1);
    const g = new THREE.InstancedBufferGeometry();
    g.setIndex(card.getIndex());
    g.setAttribute('position', card.getAttribute('position'));
    // Spread without chance: no two of them together, and the same each time.
    const seeds = Float32Array.from({ length: count * 4 }, (_, k) => ((Math.floor(k / 4) + 1) * [0.7548777, 0.5698403, 0.3819661, 0.8566749][k % 4]!) % 1);
    g.setAttribute('aSeed', new THREE.InstancedBufferAttribute(seeds, 4));
    g.instanceCount = count;
    const own = { uEye: { value: new THREE.Vector2() }, uFlown: { value: this.flown } };
    this.mesh = new THREE.Mesh(g, new THREE.ShaderMaterial({ vertexShader: VERT, fragmentShader: FRAG, uniforms: { ...uniforms, ...own }, transparent: true, depthWrite: false, side: THREE.DoubleSide, toneMapped: false }));
    this.mesh.name = 'look-flying-leaves';
    this.mesh.frustumCulled = false;
    // As the threads of smoke: over the ground and the plants, below the flames.
    this.mesh.renderOrder = 4.1;
  }

  /** `eye`: east, north, metres above the ground. `wind`: the simulated wind near the ground there (m/s). */
  step(eye: readonly [number, number, number], wind: readonly number[], dt: number): void {
    (this.mesh.material.uniforms.uEye!.value as THREE.Vector2).set(eye[0], eye[1]);
    this.mesh.visible = eye[2] < EYE_M;
    this.flown.forEach((f, k) => f.set((f.x + wind[0]! * SPEEDS[k]! * dt) % SQUARE_M, (f.y + wind[1]! * SPEEDS[k]! * dt) % SQUARE_M));
  }

  dispose(): void {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}
