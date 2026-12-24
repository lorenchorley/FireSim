/**
 * Draws the particles of particles.ts: one curved, fading trail each, in one draw call. The trail points sit in a texture
 * and only the newest row of it is sent to the graphics card per frame; the vertex shader reads the others.
 */
import * as THREE from 'three';
import { FOG, TONEMAP } from '../../../../src/render/glsl';
import { STREAK, STREAK_FULL_MS, linear } from './airColours';
import { TRAIL_POINTS, type AirParticles } from './particles';

/** Points per texture line. */
const LINE = 1024;

const VERT = /* glsl */ `
uniform sampler2D uTrail;
uniform int uHead;
uniform int uLines;
uniform float uVex;
uniform vec2 uViewport;
uniform float uWidthPx;
uniform float uFocus;
uniform float uFullSinking;
uniform float uFullRising;
attribute vec2 aNow; // strength, trail points of its own
varying float vRise;
varying float vAlpha;
varying float vAcross;
varying float vHalf;
varying float vDist;
const int POINTS = ${TRAIL_POINTS};
vec4 point(int back) {
  int b = clamp(back, 0, int(aNow.y + 0.5));
  int row = (uHead - b + POINTS) % POINTS;
  vec4 t = texelFetch(uTrail, ivec2(gl_InstanceID % ${LINE}, row * uLines + gl_InstanceID / ${LINE}), 0);
  return vec4(t.x, t.y * uVex, t.z, t.w);
}
void main() {
  int back = int(position.x + 0.5);
  vec4 here = point(back);
  mat4 pv = projectionMatrix * viewMatrix;
  vec4 c = pv * vec4(here.xyz, 1.0);
  vec4 n = pv * vec4(point(back - 1).xyz, 1.0);
  vec4 o = pv * vec4(point(back + 1).xyz, 1.0);
  if (aNow.x <= 0.0 || c.w <= 0.01 || n.w <= 0.01 || o.w <= 0.01) {
    gl_Position = vec4(0.0, 0.0, -2.0, 1.0);
    return;
  }
  vec2 d = (n.xy / n.w - o.xy / o.w) * uViewport;
  float len = length(d);
  d = len > 1e-3 ? d / len : vec2(1.0, 0.0);
  float tail = position.x / float(POINTS - 1);
  // Up and down stand out; level air stays thin and pale so that thousands of lines can be read.
  vRise = here.w > 0.0 ? min(1.0, here.w / uFullRising) : max(-1.0, here.w / uFullSinking);
  float strong = smoothstep(0.1, 0.8, abs(vRise));
  float width = uWidthPx * mix(0.8, 1.35, strong) * mix(1.0, 0.35, tail);
  vHalf = width * 0.5 + 0.75;
  vAcross = position.y * vHalf;
  c.xy += vec2(-d.y, d.x) * vAcross / (uViewport * 0.5) * c.w;
  gl_Position = c;
  // Air close to the camera is left out: it would hide the ground and the fire that the person looks at.
  vAlpha = aNow.x * (1.0 - tail) * mix(0.5, 1.0, strong) * smoothstep(0.35, 0.8, c.w / uFocus);
  vDist = c.w;
}
`;

const FRAG = /* glsl */ `
${TONEMAP}
${FOG}
uniform vec3 uSinking;
uniform vec3 uLevel;
uniform vec3 uRising;
varying float vRise;
varying float vAlpha;
varying float vAcross;
varying float vHalf;
varying float vDist;
void main() {
  float edge = vHalf - abs(vAcross);
  float a = vAlpha * smoothstep(0.0, 1.0, edge);
  if (a < 0.01) discard;
  vec3 c = vRise < 0.0 ? mix(uLevel, uSinking, -vRise) : mix(uLevel, uRising, vRise);
  c *= mix(0.35, 1.0, smoothstep(0.4, 1.3, edge)); // a dark edge keeps the pale lines readable on bright ground
  gl_FragColor = vec4(fsFog(c, vDist * 0.5), a);
  #include <colorspace_fragment>
}
`;

export class ParticleLayer {
  readonly mesh: THREE.Mesh;
  private readonly geometry = new THREE.InstancedBufferGeometry();
  private readonly material: THREE.ShaderMaterial;
  private readonly texture: THREE.DataTexture;
  private readonly now: THREE.InstancedBufferAttribute;
  private readonly lines: number;
  private readonly image: Float32Array;
  /** Rows still to be sent: all of them after a new start, else only the newest. */
  private lastHead = -1;

  /** `shared` are the uniforms of the scene: viewport, exposure, fog, vertical exaggeration. */
  constructor(private readonly particles: AirParticles, shared: Record<string, THREE.IUniform>) {
    const n = particles.capacity;
    this.lines = Math.ceil(n / LINE);
    this.image = new Float32Array(LINE * this.lines * TRAIL_POINTS * 4);
    this.texture = new THREE.DataTexture(this.image, LINE, this.lines * TRAIL_POINTS, THREE.RGBAFormat, THREE.FloatType);
    this.texture.needsUpdate = true;
    const at: number[] = [];
    const index: number[] = [];
    for (let i = 0; i < TRAIL_POINTS; i++) {
      at.push(i, -1, 0, i, 1, 0);
      if (i > 0) index.push(i * 2 - 2, i * 2 - 1, i * 2, i * 2, i * 2 - 1, i * 2 + 1);
    }
    this.geometry.setAttribute('position', new THREE.Float32BufferAttribute(at, 3));
    this.geometry.setIndex(index);
    this.now = new THREE.InstancedBufferAttribute(particles.now, 2).setUsage(THREE.DynamicDrawUsage);
    this.geometry.setAttribute('aNow', this.now);
    this.geometry.instanceCount = 0;
    const colour = (hex: string): THREE.IUniform => ({ value: new THREE.Vector3(...linear(hex)) });
    this.material = new THREE.ShaderMaterial({
      uniforms: {
        uViewport: shared.uViewport!,
        uExposure: shared.uExposure!,
        uFogColour: shared.uFogColour!,
        uFogDensity: shared.uFogDensity!,
        uVex: shared.uVex!,
        uTrail: { value: this.texture },
        uHead: { value: 0 },
        uLines: { value: this.lines },
        uWidthPx: { value: 2 },
        uFocus: { value: 1 },
        uFullSinking: { value: STREAK_FULL_MS.sinking },
        uFullRising: { value: STREAK_FULL_MS.rising },
        uSinking: colour(STREAK.sinking),
        uLevel: colour(STREAK.level),
        uRising: colour(STREAK.rising),
      },
      vertexShader: VERT,
      fragmentShader: FRAG,
      transparent: true,
      depthWrite: false,
      side: THREE.DoubleSide,
      toneMapped: false,
    });
    this.mesh = new THREE.Mesh(this.geometry, this.material);
    this.mesh.name = 'air-particles';
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 5;
  }

  /** Send what the last step wrote. `focus`: metres from the camera to the place it looks at. `all` after a new start (every trail point changed). */
  commit(pixelRatio: number, focus: number, all = false): void {
    const p = this.particles;
    const cap = p.capacity;
    const rows = all || this.lastHead < 0 ? Array.from({ length: TRAIL_POINTS }, (_, r) => r) : this.lastHead === p.head ? [p.head] : [this.lastHead, p.head];
    this.lastHead = p.head;
    this.texture.clearUpdateRanges();
    for (const r of rows) {
      const from = r * cap * 4;
      const to = r * this.lines * LINE * 4;
      this.image.set(p.trail.subarray(from, from + p.count * 4), to);
      for (let l = 0; l * LINE < p.count; l++) this.texture.addUpdateRange(to + l * LINE * 4, LINE * 4);
    }
    this.texture.needsUpdate = true;
    this.now.clearUpdateRanges();
    this.now.addUpdateRange(0, p.count * 2);
    this.now.needsUpdate = true;
    this.geometry.instanceCount = p.count;
    this.material.uniforms.uHead!.value = p.head;
    this.material.uniforms.uWidthPx!.value = 2 * pixelRatio;
    this.material.uniforms.uFocus!.value = focus;
  }

  dispose(): void {
    this.geometry.dispose();
    this.material.dispose();
    this.texture.dispose();
  }
}
