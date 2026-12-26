/** Shader text of the sky: the dome behind everything, the haze in front of far ground, daylight through smoke, and the sun itself. */
import { NOISE_READ, SMOKE_READ } from '../fieldsGlsl';
import { VIEW_GLSL } from '../viewGlsl';
import { SKY_H, SKY_W } from './airLight';
import { LOST } from './smokeShade';

const f = (n: number): string => n.toFixed(5);

/** Reading the table of airLight.ts. Directions here are those of the drawn world: east, north, up, length 1. */
export const SKY_READ = /* glsl */ `
uniform sampler2D uSkyTable;
uniform vec3 uSkySun;            // to the sun, also when it is under the horizon
uniform vec3 uSkyGain;           // how far the eye is open, and the colour of the smoke around it
uniform vec3 uSkyNight;          // light of a clear night
vec3 skyLight(vec3 d) {
  float mu = dot(d, uSkySun);
  float side = acos(clamp(dot(normalize(d.xy + 1.0e-5), normalize(uSkySun.xy + 1.0e-5)), -1.0, 1.0)) / 3.14159265;
  float high = sqrt(clamp(asin(clamp(d.z, 0.0, 1.0)) / 1.57079633, 0.0, 1.0));
  vec2 at = (vec2(side, high) * vec2(${f(SKY_W - 1)}, ${f(SKY_H - 1)}) + 0.5) / vec2(${f(SKY_W * 2)}, ${f(SKY_H)});
  vec3 air = textureLod(uSkyTable, at, 0.0).rgb, haze = textureLod(uSkyTable, at + vec2(0.5, 0.0), 0.0).rgb;
  float m = 1.0 + mu * mu;
  float glare = 0.0504195 * m / (2.5776 * pow(1.5776 - 1.52 * mu, 1.5));
  // Softer than real close to the sun: a true glare would hide a large part of the map in the evening.
  glare /= 1.0 + glare * 3.0;
  return air * 0.0596831 * m + haze * glare;
}
vec3 skyShown(vec3 light) { return 1.0 - exp(-light * uSkyGain - uSkyNight); }
`;

export const DOME_VERT = /* glsl */ `
precision highp float;
uniform mat4 projectionMatrix;
uniform mat4 viewMatrix;
uniform vec3 cameraPosition;
in vec3 position;
out vec3 vWay;
void main() {
  vWay = vec3(position.x, -position.z, position.y);
  vec4 p = projectionMatrix * viewMatrix * vec4(position + cameraPosition, 1.0);
  gl_Position = p.xyww;
}
`;

export const DOME_FRAG = /* glsl */ `
${VIEW_GLSL}
${NOISE_READ}
${SKY_READ}
uniform float uCover;            // clouds of the simulated weather, 0 to 1
uniform vec3 uCloudSun;
uniform vec3 uCloudSky;
uniform vec3 uFarGround;         // light from ground that is too far away to be drawn
uniform vec3 uHazeLoss;          // per km
uniform float uEyeHigh;          // km over the lowest ground
in vec3 vWay;
out vec4 result;
float cell(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
void main() {
  vec3 d = normalize(vWay);
  vec3 up = vec3(d.xy, max(d.z, 0.0));
  vec3 light = skyLight(normalize(up));
  vec3 c;
  if (d.z > 0.0) {
    c = skyShown(light);
    float stars = smoothstep(0.35, 0.95, uNight) * smoothstep(0.02, 0.35, d.z);
    if (stars > 0.0) {
      vec3 q = d * 170.0, at = floor(q), in3 = fract(q) - 0.5;
      float pick = cell(at), size = fwidth(d.x) + fwidth(d.y) + fwidth(d.z);
      float there = step(0.9965, pick) * (1.0 - smoothstep(0.10, 0.10 + 170.0 * size, length(in3)));
      c += vec3(0.80, 0.86, 1.0) * there * stars * (0.15 + 0.75 * fract(pick * 7919.0) * fract(pick * 104729.0));
    }
    if (uCover > 0.02) {
      // One layer of cloud, thin at its edges. How much of the sky it covers is simulated, its shapes are not.
      vec2 q = d.xy / (d.z + 0.075);
      vec3 p = vec3(q * vec2(0.115, 0.19) + vec2(0.0011, 0.0004) * uClock, 0.37);
      float n = textureLod(uNoise, p, 0.0).b * 0.58 + textureLod(uNoise, p * 3.1 + 0.2, 0.0).g * 0.28 + textureLod(uNoise, p * 9.7, 0.0).g * 0.14;
      float edge = mix(0.74, 0.16, uCover);
      float thick = smoothstep(edge - 0.05, edge + 0.26, n);
      float toSun = textureLod(uNoise, p + vec3(uSkySun.xy * 0.018, 0.0), 0.0).b;
      float bright = clamp(0.62 + 2.2 * (n - toSun) + 0.25 * (1.0 - thick), 0.25, 1.15);
      float mu = max(dot(d, uSkySun), 0.0);
      vec3 cloud = uCloudSky * (0.75 + 0.25 * bright) + uCloudSun * bright * (0.55 + 0.9 * pow(mu, 8.0) * (1.0 - 0.6 * thick));
      c = mix(c, 1.0 - exp(-1.35 * cloud), thick * mix(0.80, 0.97, uCover) * smoothstep(0.0, 0.10, d.z));
    }
  } else {
    // Under the horizon the land of the model ends: haze over even ground, without any detail.
    // Four times the haze of the drawn land: clear and even it would look like the sea.
    vec3 through = exp(-uHazeLoss * 4.0 * uEyeHigh / max(-d.z, 0.004));
    c = mix(skyShown(light), uFarGround, through);
  }
  c += (fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))) - 0.5) / 255.0 * 0.6;
  result = vec4(toScreen(c), 1.0);
}
`;

export const SKY_PIECE = /* glsl */ `
uniform bool uSkyAir;            // haze of G19 in front of the ground
uniform bool uSkyDay;            // H9 or J6
uniform vec3 uSkyHaze;           // loss per km
uniform vec4 uSkyDisc;           // colour of the sun on the screen, and whether it is up
uniform sampler2D uSkyLoss;      // loss towards the sun and towards the sky: now, and with the snapshot before
uniform vec3 uSkySunPart;        // the light that today's ground is drawn with
uniform vec3 uSkySkyPart;
uniform vec4 uSkyTint;           // how much of each colour smoke holds back; w 1: it also makes the place darker
uniform float uSkyOpen;          // the eye opens in the dark
vec3 skyLeft(float loss) {
  vec3 l = exp(-${f(LOST)} * loss * uSkyTint.rgb);
  return uSkyTint.w > 0.5 ? l : l / dot(l, vec3(0.2126, 0.7152, 0.0722));
}
vec3 skyGround(vec3 c, vec3 place, float dist) {
  if (uSkyDay) {
    vec2 uv = (place.xy - uSmokePlace.xy) / uSmokePlace.zw;
    vec2 rim = clamp(min(uv, 1.0 - uv) * 12.0, 0.0, 1.0);
    vec4 all = textureLod(uSkyLoss, uv, 0.0);
    vec2 loss = mix(all.ba, all.rg, uSmokeMix) * min(rim.x, rim.y);
    c *= (uSkySunPart * skyLeft(loss.x) + uSkySkyPart * skyLeft(loss.y)) / (uSkySunPart + uSkySkyPart) * uSkyOpen;
  }
  if (uSkyAir) {
    vec3 d = normalize((place - uCameraPlace) * vec3(1.0, 1.0, uVex));
    vec3 through = exp(-uSkyHaze * dist * 0.001);
    c = c * through + skyShown(skyLight(normalize(vec3(d.xy, 0.012)))) * (1.0 - through);
  }
  return c;
}
/** The sun: seen through all smoke that stands before it, as a small red disc when there is much. */
vec3 skyDisc(vec3 c, vec2 uv, float dist) {
  if (dist < SKY || uSkyDisc.a <= 0.0) return c;
  float none;
  vec3 d = viewRay(uv, 1.0, none);
  d = normalize(vec3(d.xy, d.z * uVex));
  float disc = smoothstep(0.999978, 0.999988, dot(d, uSkySun)) * smoothstep(-0.002, 0.004, d.z);
  return mix(c, max(c, uSkyDisc.rgb), disc * uSkyDisc.a);
}
`;

export const SKY_BLOCKS: readonly string[] = [SMOKE_READ, SKY_READ, SKY_PIECE];
