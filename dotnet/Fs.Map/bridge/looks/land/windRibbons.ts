/**
 * G18 [wind you can see]: ribbons that run along the simulated wind near the ground. Each one follows that wind from a place in front of the
 * eye for some seconds, at its real speed. Where it starts and how high over the ground it runs is decoration.
 */
import * as THREE from 'three';
import { FOG, TONEMAP } from '../../../../../src/render/glsl';

export const POINTS = 24;
/** Seconds that a ribbon runs; slower wind than LEAST_MS has none. */
const LASTS_S = 6;
const LEAST_MS = 0.7;
/** Higher above the ground than this the eye sees none (m). */
const EYE_M = 700;

/** East, north, height above sea level for each point, from a place along the wind; the last number of each point is the speed there (m/s). */
export function ribbonPath(x: number, y: number, over: number, seconds: number, windAt: (x: number, y: number, out: number[]) => void, heightAt: (x: number, y: number) => number): Float32Array<ArrayBuffer> {
  const out = new Float32Array(POINTS * 4);
  const w = [0, 0];
  const half = [0, 0];
  const dt = seconds / (POINTS - 1);
  for (let k = 0; k < POINTS; k++) {
    windAt(x, y, w);
    out.set([x, y, heightAt(x, y) + over, Math.hypot(w[0]!, w[1]!)], k * 4);
    windAt(x + (w[0]! * dt) / 2, y + (w[1]! * dt) / 2, half);
    x += half[0]! * dt;
    y += half[1]! * dt;
  }
  return out;
}

const VERT = /* glsl */ `
uniform highp sampler2D uPaths;
uniform float uVex; uniform float uPxPerRad; uniform float uWindClock;
const float LONG = 0.55;         // part of its way that a ribbon covers
attribute vec3 aRibbon;          // row, start (s), chance
varying vec2 vAt; varying float vPart; varying float vDist;
vec3 pointOf(float s) {
  float q = clamp(s, 0.0, 1.0) * ${POINTS - 1}.0;
  int i = min(int(q), ${POINTS - 2}), row = int(aRibbon.x + 0.5);
  vec3 p = mix(texelFetch(uPaths, ivec2(i, row), 0).xyz, texelFetch(uPaths, ivec2(i + 1, row), 0).xyz, q - float(i));
  p.z += 0.8 * sin(s * 9.0 + aRibbon.z * 40.0);
  return vec3(p.x, p.z * uVex, -p.y);
}
void main() {
  float speed = texelFetch(uPaths, ivec2(0, int(aRibbon.x + 0.5)), 0).w, t = (uWindClock - aRibbon.y) / ${LASTS_S}.0;
  float s = t * (1.0 + LONG) - LONG + LONG * position.y;
  vec3 at = pointOf(s), ahead = pointOf(s + 0.03) - pointOf(s - 0.03), look = cameraPosition - at;
  vDist = length(look);
  vPart = step(${LEAST_MS}, speed) * smoothstep(0.0, 0.12, t) * (1.0 - smoothstep(0.85, 1.0, t)) * step(0.0, s) * step(s, 1.0) * smoothstep(3.0, 9.0, vDist);
  if (vPart <= 0.0 && (t < 0.0 || t > 1.0)) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  float wide = max(0.11, 1.3 * vDist / uPxPerRad) * (0.25 + 0.75 * position.y);
  at += normalize(cross(ahead, look) + vec3(0.0, 1e-5, 0.0)) * position.x * wide;
  vAt = vec2(position.x, position.y);
  gl_Position = projectionMatrix * viewMatrix * vec4(at, 1.0);
}
`;

const FRAG = /* glsl */ `
${TONEMAP}
${FOG}
uniform vec3 uSunColour; uniform float uSunI; uniform vec3 uSkyAmb; uniform float uAmbI;
varying vec2 vAt; varying float vPart; varying float vDist;
void main() {
  float a = 0.5 * vPart * smoothstep(0.0, 0.85, vAt.y) * (1.0 - smoothstep(0.93, 1.0, vAt.y)) * (1.0 - smoothstep(0.6, 1.0, abs(vAt.x)));
  if (a < 0.01) discard;
  vec3 c = fsDisplay(vec3(0.86, 0.90, 0.94) * (uSunColour * uSunI * 0.55 + uSkyAmb * uAmbI) / LIGHT_REF);
  gl_FragColor = vec4(fsFog(c, vDist), a * exp(-vDist / 1500.0));
  #include <colorspace_fragment>
}
`;

export class WindRibbons {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;
  private readonly paths: THREE.DataTexture;
  private readonly data: Float32Array<ArrayBuffer>;
  private readonly about: THREE.InstancedBufferAttribute;
  private started = 0;
  private serial = -1;

  constructor(uniforms: Record<string, THREE.IUniform>, private readonly count: number) {
    this.data = new Float32Array(count * POINTS * 4);
    this.paths = new THREE.DataTexture(this.data, POINTS, count, THREE.RGBAFormat, THREE.FloatType);
    this.paths.unpackAlignment = 1;
    const g = new THREE.InstancedBufferGeometry();
    const at: number[] = [];
    const index: number[] = [];
    for (let i = 0; i < POINTS; i++) at.push(-1, i / (POINTS - 1), 0, 1, i / (POINTS - 1), 0);
    for (let i = 0; i < POINTS - 1; i++) index.push(2 * i, 2 * i + 1, 2 * i + 2, 2 * i + 1, 2 * i + 3, 2 * i + 2);
    g.setAttribute('position', new THREE.Float32BufferAttribute(at, 3));
    g.setIndex(index);
    this.about = new THREE.InstancedBufferAttribute(new Float32Array(count * 3).fill(-1e6), 3);
    g.setAttribute('aRibbon', this.about);
    g.instanceCount = count;
    this.mesh = new THREE.Mesh(g, new THREE.ShaderMaterial({ vertexShader: VERT, fragmentShader: FRAG, uniforms: { ...uniforms, uPaths: { value: this.paths } }, transparent: true, depthWrite: false, side: THREE.DoubleSide, toneMapped: false }));
    this.mesh.name = 'look-wind-ribbons';
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 4.2;
  }

  /**
   * Starts a new ribbon for each that has ended. `eye`: east, north, metres above the ground; `way`: where it looks, seen from above (length 1).
   * `serial`: number of the simulated wind; with `still` nothing ends, so a new wind starts all of them again.
   */
  step(clock: number, serial: number, still: boolean, eye: readonly [number, number, number], way: readonly [number, number], windAt: (x: number, y: number, out: number[]) => void, heightAt: (x: number, y: number) => number): void {
    this.mesh.visible = eye[2] < EYE_M;
    if (!this.mesh.visible) return;
    const all = this.started === 0 || (still && serial !== this.serial);
    this.serial = serial;
    const a = this.about.array as Float32Array;
    let changed = false;
    for (let k = 0; k < this.count; k++) {
      if (!all && clock - a[k * 3 + 1]! <= LASTS_S) continue;
      const n = this.started++;
      const [r1, r2, r3] = [(n * 0.7548777) % 1, (n * 0.5698403) % 1, (n * 0.3819661) % 1];
      // Farther away from a high place, and most of them in front of the eye.
      const reach = Math.min(700, 90 + 1.6 * eye[2]);
      const ahead = reach * (-0.25 + 1.5 * r1);
      const side = reach * 1.6 * (r2 - 0.5);
      const path = ribbonPath(eye[0] + way[0] * ahead - way[1] * side, eye[1] + way[1] * ahead + way[0] * side, 1.5 + 9 * r3 * r3, LASTS_S, windAt, heightAt);
      this.data.set(path, k * POINTS * 4);
      // The first ones are on their way already.
      a.set([k, clock - (all ? r3 * LASTS_S : 0), r2], k * 3);
      changed = true;
    }
    if (!changed) return;
    this.about.needsUpdate = true;
    this.paths.needsUpdate = true;
  }

  dispose(): void {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
    this.paths.dispose();
  }
}
