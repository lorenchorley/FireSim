/** Shader text of the flames at the plants (H3): cards that face the eye, with the shape of a flame from the shared noise. */
import { FOG, TONEMAP } from '../../../../../src/render/glsl';
import { PLANT_READ } from './plantsGlsl';
import { WIND_BEND, WIND_READ } from './plantWind';

export const FLAMES_VERT = /* glsl */ `
${PLANT_READ}
${WIND_READ}
${WIND_BEND}
uniform float uVex; uniform float uTime; uniform float uClock; uniform float uPxPerRad;
uniform vec2 uTopFade; uniform vec2 uLean; uniform float uLasts[4];
uniform float uSway; uniform vec2 uWindDir; uniform vec3 uSwayAmp;
attribute vec4 aFlame;           // plant, kind: 0 grass 1 shrub 2 bark 3 crown, number of the flame
varying vec2 vAt;                // across -1 to 1, up 0 to 1
varying vec4 vFlame;             // chance, width and height (m), strength
varying vec2 vMore;              // kind, distance
float chanceOf(float a, float b) { return fract(sin(a * 127.1 + b * 311.7) * 43758.5453); }
void main() {
  ivec2 id = plantAt(aFlame.x);
  vec4 place = texelFetch(uPlantPlace, id, 0), shape = texelFetch(uPlantShape, id, 0), fire = texelFetch(uPlantFire, id, 0);
  float H = place.w, W = shape.x, kind = aFlame.y;
  float r1 = chanceOf(aFlame.z + 1.0, shape.y * 19.0), r2 = chanceOf(aFlame.z + 5.0, shape.z * 23.0), r3 = chanceOf(aFlame.z + 9.0, shape.y * 31.0 + shape.z);
  float last = uLasts[int(kind + 0.5)];
  vec3 at = vec3(0.0);
  float age = uTime - fire.x, wide, high;
  if (kind < 0.5) { high = min(fire.y, 1.5 * H + 0.5); wide = max(0.8 * W, 0.7 * high); }
  else if (kind < 1.5) {
    float a = r1 * 6.28;
    at = vec3(cos(a), 0.0, sin(a)) * W * 0.25 * min(aFlame.z, 1.0);
    high = min(fire.y, 1.9 * H + 0.6) * (0.75 + 0.35 * r2); wide = max(0.62 * W, 0.42 * high); age -= 6.0 * r3;
  } else if (kind < 2.5) {
    // Up the bark: as high as the bark turns black.
    float black = clamp(fire.y, 0.6, 0.85 * H);
    high = black * smoothstep(0.0, 16.0, age) * (0.72 + 0.4 * r2); wide = clamp(0.085 * W + 0.05 * high, 0.35, 1.5);
  } else {
    float a = aFlame.z * 2.39996 + r1, out2 = 0.40 * sqrt((aFlame.z + 0.5) / 9.0) + 0.06 * r2;
    float up = mix(0.42, 0.80, r3);
    at = vec3(cos(a) * out2 * W, up * H, sin(a) * out2 * W);
    age -= 5.0 + 34.0 * (up - 0.42) / 0.38;                 // from below upwards
    last = 48.0;
    high = max(min(max(fire.y, 1.05 * H) - at.y, 0.62 * H), 1.5) * (0.65 + 0.5 * r2); wide = 0.30 * high * (0.8 + 0.6 * r1) + 0.05 * W;
  }
  float strong = smoothstep(0.0, 6.0, age) * (1.0 - smoothstep(0.62 * last, last, age));
  vec3 foot = vec3(place.x, place.z * uVex, -place.y) + at, toCam = cameraPosition - foot;
  float dist = length(toCam), down = max(toCam.y / max(dist, 1e-3), viewMatrix[1][2]);
  strong *= 1.0 - smoothstep(uTopFade.x, uTopFade.y, down);
  if (strong <= 0.01 || high < 0.05 || fire.x > 1.0e8) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  high *= 0.35 + 0.65 * smoothstep(0.0, 14.0, age) * (1.0 - 0.6 * smoothstep(0.5 * last, last, age));
  // Leaning with the wind by today's rule; fire that climbs the bark stays at the trunk.
  float lean = kind > 1.5 && kind < 2.5 ? 0.12 : 0.85;
  vec3 up = normalize(vec3(uLean.x * lean, 1.0, -uLean.y * lean));
  vec3 right = normalize(cross(up, toCam / dist));
  if (kind > 2.5 && uSway > 0.5) {
    // With the crown that it burns in.
    if (uWindOn > 0.5) foot += windBend(place.xy, at.y / H, H, shape.yz, sailOf(uTime - fire.x, 1.0, 0.0, 1.0));
    else foot.xz += uWindDir * uSwayAmp.x * pow(at.y / H, 1.7) * H;
  }
  vec3 world = foot + right * position.x * wide + up * (position.y * 1.12 - 0.06) * high + toCam / dist * 0.25 * wide;
  vAt = vec2(position.x, position.y);
  vFlame = vec4(r1 * 7.0 + shape.y * 13.0 + aFlame.z, wide, high, strong);
  vMore = vec2(kind, dist);
  gl_Position = projectionMatrix * viewMatrix * vec4(world, 1.0);
}
`;

export const FLAMES_FRAG = /* glsl */ `
precision highp sampler3D;
${TONEMAP}
${FOG}
uniform sampler3D uNoise;
uniform float uLookClock;
varying vec2 vAt; varying vec4 vFlame; varying vec2 vMore;
/** The colours of hot soot of the flames with volume (volume/marchGlsl.ts). */
vec3 glow(float k) { return vec3(1.75, 0.80, 0.24) * pow(vec3(k), vec3(1.5, 2.7, 4.6)); }
void main() {
  float seed = vFlame.x, wide = vFlame.y, high = vFlame.z, u = vAt.y;
  // Folds have about the same size in metres in every flame, and rise faster in larger ones.
  float size = 0.9 + 0.55 * sqrt(high), rise = uLookClock * (1.5 + 0.55 * sqrt(high)) / size;
  vec3 q = vec3(vAt.x * wide / size * 0.8 + seed * 0.37, u * high / size * 0.42 - rise * 0.42, seed * 0.61 + uLookClock * 0.06);
  vec4 broad = textureLod(uNoise, q * vec3(0.45, 0.5, 1.0), 0.0);
  q.xy += (broad.ba - 0.5) * vec2(0.34, 0.20) * (0.4 + u);
  float fold = textureLod(uNoise, q, 0.0).r;
  float x = vAt.x + (broad.a - 0.5) * 1.3 * u;
  // A foot that is round, a body that narrows, tongues that tear off.
  // In a crown it has no foot: it comes out of the leaves, thin and in tongues.
  float inCrown = step(2.5, vMore.x), foot = mix(0.10, 0.42, inCrown);
  float body = smoothstep(-0.02, foot, u) * pow(max(1.0 - u, 0.0), mix(0.62, 0.85, inCrown)) * 0.95;
  float side = 1.0 - abs(x) / max(body, 0.02);
  float g = side * 0.95 + (0.5 - abs(2.0 * fold - 1.0)) * (0.75 + 0.7 * u + 0.55 * inCrown) - 0.55 * u * u - 0.10 - 0.16 * inCrown;
  g *= 1.0 - smoothstep(0.80, 1.0, abs(vAt.x));
  float a = smoothstep(0.0, 0.42, g) * vFlame.w * (1.0 - smoothstep(0.86, 1.0, u)) * smoothstep(0.0, mix(0.02, 0.32, inCrown), u);
  if (a < 0.01) discard;
  float heat = clamp(0.44 + 0.52 * clamp(g, 0.0, 1.0) + 0.26 * (1.0 - u) * (1.0 - u) - 0.20 * u, 0.0, 1.1);
  vec3 c = glow(heat) * 1.25;
  c = min(c, vec3(0.8)) + 0.2 * (1.0 - exp(-max(c - 0.8, 0.0) / 0.35));
  a *= 0.90;
  gl_FragColor = vec4(c, 1.0);
  #include <colorspace_fragment>
  float f = vMore.y * uFogDensity;
  gl_FragColor = vec4(gl_FragColor.rgb * a, a) * exp(-f * f);
}
`;
