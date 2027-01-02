/**
 * G6 [hot air]: what lies behind the flames trembles a little, as through the air over a fire. A small picture holds how far each
 * place of the view is moved (`march`); the joining pass reads the drawn picture there (`bend`). Hot air stands only over cells
 * where the simulation has flames; its height comes from the simulated flame height. The movement is decoration.
 */
import * as THREE from 'three';
import type { LookFields } from '../fields';
import { FLAME_READ, GROUND_READ, NOISE_READ } from '../fieldsGlsl';
import type { ComposePiece, FieldName, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { prepareShaders } from '../prepare';
import { FULL_SCREEN_VERT, VIEW_GLSL } from '../viewGlsl';

/** The small picture has a quarter of the side of the map. */
const SCALE = 0.25;

export const HOT_FRAG = /* glsl */ `
${VIEW_GLSL}
${NOISE_READ}
${GROUND_READ}
${FLAME_READ}
uniform vec2 uLowSize;
uniform vec2 uFullSize;
out vec4 result;                 // how far to move (parts of the view), distance of the hot air (m), how much of it

vec2 cells(vec3 p, float size) { return textureLod(uNoise, vec3(p.xy, (p.z - uClock * 3.2) * 0.45) / size, 0.0).ba - 0.5; }

void main() {
  vec2 uv = (floor(gl_FragCoord.xy) + 0.5) / uLowSize;
  float dist;
  vec3 ro = uCameraPlace, rd = viewRay(uv, texelFetch(uDepth, ivec2(uv * uFullSize), 0).r, dist);
  float leanMost = uLeanMost * 0.85, reach = min(3.2 * uTallest + 6.0, 90.0);
  float t = 0.0, end = min(dist, 3000.0), hot = 0.0, where = 0.0;
  vec2 bend = vec2(0.0);
  for (int i = 0; i < 30; i++) {
    if (t >= end) break;
    vec3 p = ro + rd * t;
    float h = p.z - groundAt(p.xy);
    // The lean of the flames at this place, and what stands below along it.
    if (uLeanOn) freeAround(p.xy); else lean = uLean;
    vec2 q = p.xy - lean * max(h, 0.0) * 0.85;
    float gap = freeAround(q) / (1.0 + leanMost);
    if (gap <= 0.0) gap = (h - reach) * 0.6;
    if (gap > 0.0) { t += max(gap, 0.5 + 0.004 * t); continue; }
    vec2 at = (q - uFlamePlace.xy) / uFlamePlace.zw;
    vec4 a = textureLod(uFlameTime, at, 0.0), b = textureLod(uFlameBody, at, 0.0);
    float since = uTime - uFlameZero - a.x, tall = max(b.x, 0.3);
    float here = smoothstep(0.0, 0.22, a.w) * smoothstep(0.0, 20.0, since) * (1.0 - smoothstep(a.z * 0.55, a.z * 1.35, since));
    float front = 1.0 - smoothstep(0.55, 1.35, since / clamp(a.y, 1.0, a.z * 0.9));
    float way = max(0.3 * (tall + 2.0), 0.02 * t);
    float air = here * (0.25 + 0.75 * front) * (0.4 + 0.6 * b.y) * smoothstep(0.0, 0.6 * tall, h) * exp(-max(h - tall, 0.0) / (1.3 * tall + 1.5)) * way / (tall + 3.0);
    if (air > 0.001) {
      // Rising cells of air of about three metres, larger far away so that they stay larger than a point of this picture.
      float k = log2(max(11.0, 0.08 * t)), size = exp2(floor(k)), part = fract(k);
      vec2 w = 0.5 * (1.0 - part) * cells(p, size) + mix(1.0, 0.5, part) * cells(p.yxz, size * 2.0) + part * cells(p, size * 4.0);
      // What stands close behind the hot air moves less than what is far behind it.
      bend += w * air * clamp((dist - t) / (0.25 * t + 20.0), 0.0, 1.0);
      hot += air;
      where += air * t;
    }
    t += way;
  }
  if (hot < 0.002) { result = vec4(0.0); return; }
  float amount = 1.0 - exp(-1.4 * hot);
  where /= hot;
  // About three points of a picture that is 720 high when the fire is 100 m away, less when it is farther.
  vec2 shift = bend / hot * amount * vec2(0.8, 1.0) * 0.032 / (1.0 + where / 220.0);
  result = vec4(shift * vec2(uFullSize.y / uFullSize.x, 1.0), where, amount);
}
`;

export const BEND_GLSL = /* glsl */ `
uniform bool uG6On;
uniform sampler2D uG6Air;
vec2 g6Bend(vec2 uv, float dist) {
  if (!uG6On) return uv;
  vec4 air = textureLod(uG6Air, uv, 0.0);
  if (air.a < 0.002) return uv;
  // What stands before the hot air stays where it is, and is not drawn a second time behind it.
  vec2 to = clamp(uv + air.xy * smoothstep(0.9 * air.z, 1.1 * air.z, dist), vec2(0.001), vec2(0.999));
  float there;
  viewRay(to, textureLod(uDepth, to, 0.0).r, there);
  return there < 0.85 * air.z ? uv : to;
}
`;

export class HotAirLook implements Look {
  readonly ids: readonly LookId[] = ['g6'];
  readonly compose: ComposePiece;
  private on = false;
  private calm = false;
  private compiling: 'no' | 'yes' | 'done' = 'no';
  private readonly target = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, format: THREE.RGBAFormat, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter, depthBuffer: false });
  private readonly material: THREE.RawShaderMaterial;

  constructor(view: Record<string, THREE.IUniform>, private readonly fields: LookFields) {
    const own = { uLowSize: { value: new THREE.Vector2(1, 1) }, uFullSize: { value: new THREE.Vector2(1, 1) } };
    this.material = new THREE.RawShaderMaterial({ glslVersion: THREE.GLSL3, vertexShader: FULL_SCREEN_VERT, fragmentShader: HOT_FRAG, uniforms: { ...view, ...own }, depthTest: false, depthWrite: false });
    this.compose = { glsl: BEND_GLSL, uniforms: { uG6On: { value: false }, uG6Air: { value: this.target.texture } }, bend: 'g6Bend' };
  }

  setOn(on: ReadonlySet<LookId>): void {
    this.on = on.has('g6');
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  needs(): readonly FieldName[] {
    return ['flames'];
  }

  prepare(renderer: THREE.WebGLRenderer, camera: THREE.Camera): boolean {
    if (this.compiling === 'no') {
      this.compiling = 'yes';
      const scene = new THREE.Scene();
      scene.add(new THREE.Mesh(new THREE.PlaneGeometry(2, 2), this.material));
      void prepareShaders(renderer, scene, camera).then(() => (this.compiling = 'done'));
    }
    return this.fields.noiseReady() && this.compiling === 'done';
  }

  march(frame: LookFrame): void {
    // With less motion asked for there is nothing to see here: the look is only movement.
    this.calm = !!frame.inside.motionQuery?.matches;
    const now = !this.calm && this.fields.flames > 0;
    this.compose.uniforms.uG6On!.value = now;
    if (!now) return;
    const w = Math.max(1, Math.round(frame.width * SCALE));
    const h = Math.max(1, Math.round(frame.height * SCALE));
    this.target.setSize(w, h);
    (this.material.uniforms.uLowSize!.value as THREE.Vector2).set(w, h);
    (this.material.uniforms.uFullSize!.value as THREE.Vector2).set(frame.width, frame.height);
    frame.pass(this.material, this.target);
  }

  get moving(): boolean {
    return this.on && !this.calm && this.fields.flames > 0;
  }

  dispose(): void {
    this.target.dispose();
    this.material.dispose();
  }
}
