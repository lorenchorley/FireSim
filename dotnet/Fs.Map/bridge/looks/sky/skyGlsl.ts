/** Shader text of the sky: the dome behind everything, the haze in front of far ground, daylight through smoke, and the sun itself. */
import { BEAM_READ, NOISE_READ, SMOKE_READ } from '../fieldsGlsl';
import { VIEW_GLSL } from '../viewGlsl';
import { SKY_H, SKY_W } from './airLight';
import { DARKNESS, MOST } from '../volume/smokeField';
import { LOST, SMOKE_TINT } from './smokeShade';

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
/** At night the sky is a little brighter low down: ridges stand out before it. */
vec3 skyLow(float up) { return uSkyNight * 1.6 * exp(-max(up, 0.0) * 7.0); }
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
uniform vec4 uCloudFire;         // J3: where the fire burns, from the eye (km east, km north, km under the cloud), and its strength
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
    c = skyShown(light) + skyLow(d.z);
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
      if (uCloudFire.w > 0.0) {
        // Red light of the fire on the underside of the cloud, over the place where it burns.
        vec2 way = q * uCloudFire.z - uCloudFire.xy;
        cloud += vec3(1.0, 0.20, 0.028) * uCloudFire.w * (0.45 + 0.75 * thick) / (1.0 + dot(way, way) / (uCloudFire.z * uCloudFire.z));
      }
      c = mix(c, 1.0 - exp(-1.35 * cloud), thick * mix(0.80, 0.97, uCover) * smoothstep(0.0, 0.10, d.z));
    }
  } else {
    // Under the horizon the land of the model ends: haze over even ground, without any detail.
    // Seven times the haze of the drawn land: clear and even it would look like the sea.
    vec3 through = exp(-uHazeLoss * 7.0 * uEyeHigh / max(-d.z, 0.004));
    c = mix(skyShown(light) + skyLow(0.0), uFarGround, through);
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
    c = c * through + (skyShown(skyLight(normalize(vec3(d.xy, 0.012)))) + skyLow(0.0)) * (1.0 - through);
  }
  return c;
}
uniform float uInside;            // G10: 1 when the eye stands in smoke
uniform vec3 uInsideSun;         // daylight that reaches the eye through the smoke
uniform vec3 uInsideSky;
uniform vec4 uInsideFire;        // the nearest flames, and how bright they are
/**
 * G10: the smoke within 700 m of the eye, which the walk of G9 draws thin (uSmokeNear) so that the fire can be seen. This adds most
 * of the rest, as banks that drift past. At least 40 % of what lies behind always stays visible.
 */
vec3 skyInside(vec3 c, vec2 uv, float dist) {
  if (uInside <= 0.0) return c;
  float none, end = min(dist, 700.0);
  vec3 way = viewRay(uv, 1.0, none), d = normalize(vec3(way.xy, way.z * uVex));
  float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
  float mu = max(dot(d, uSkySun), 0.0), phase = 0.55 + 0.9 * pow(mu, 5.0) + 1.6 * pow(mu, 40.0), last = 0.0;
  vec3 light = vec3(0.0), through = vec3(1.0);
  for (int i = 0; i < 10; i++) {
    float k = float(i) + 1.0, t1 = end * k * k / 100.0, t = mix(last, t1, 0.2 + 0.6 * jitter), above;
    vec3 p = uCameraPlace + way * t;
    vec4 s = smokeRead(p, above);
    float amount = mix(s.r * s.r, s.g * s.g, uSmokeMix) * ${f(MOST)};
    vec3 q = p - uDrift;
    float bank = textureLod(uNoise, q / vec3(330.0, 330.0, 150.0), 0.0).g * 0.6 + textureLod(uNoise, q.yxz / vec3(85.0, 85.0, 48.0), 0.0).g * 0.4;
    bank = smoothstep(0.34, 0.66, bank);
    float missing = (1.0 - uSmokeNear) * (1.0 - smoothstep(80.0, 700.0, t)) * 0.6;
    vec3 stop = 1.0 - exp(-amount * (0.12 + 1.5 * bank) * missing * uInside * ${f(DARKNESS)} * (t1 - last) * vec3(${SMOKE_TINT.map(f).join(', ')}));
    vec3 away = p - uInsideFire.xyz;
    vec3 glow = vec3(1.4, 0.36, 0.05) * uInsideFire.w * exp(-length(away) / 90.0);
    float lit = uBeams > 0.0 ? beamAt(p, max(s.a, 0.02)) / max(s.a, 0.02) : 1.0;
    light += through * stop * (mix(vec3(0.34, 0.32, 0.30), vec3(0.62, 0.60, 0.57), s.b) * (uInsideSun * phase * lit + uInsideSky) * uLightExposure * (0.32 + 0.55 * bank) + glow);
    through *= 1.0 - stop;
    last = t1;
  }
  vec3 kept = max(through, vec3(0.40));
  return c * kept + light * (1.0 - kept) / max(1.0 - through, vec3(1.0e-4));
}
/** The sun: seen through all smoke that stands before it, as a small red disc when there is much. */
vec3 skyDisc(vec3 c, vec2 uv, float dist) {
  c = skyInside(c, uv, dist);
  if (dist < SKY || uSkyDisc.a <= 0.0) return c;
  float none;
  vec3 d = viewRay(uv, 1.0, none);
  d = normalize(vec3(d.xy, d.z * uVex));
  float disc = smoothstep(0.999978, 0.999988, dot(d, uSkySun)) * smoothstep(-0.002, 0.004, d.z);
  return mix(c, max(c, uSkyDisc.rgb), disc * uSkyDisc.a);
}
`;

export const SKY_BLOCKS: readonly string[] = [NOISE_READ, SMOKE_READ, BEAM_READ, SKY_READ, SKY_PIECE];
