/**
 * Shader text for reading the values of the simulation (fields.ts). Each block declares its own uniforms: give the blocks that a
 * look uses as separate entries of its `glsl`, then a block that two looks use goes into the pass once.
 */
import { MOST } from './volume/smokeField';

/** Smoke is drawn at its full thickness from this many metres on; nearer the eye thinner, down to uSmokeNear (LOOKS.md). */
export const FULL_FROM = 700;

export const NOISE_READ = /* glsl */ `
uniform sampler3D uNoise;        // red folds, green billows, blue and alpha broad noise; repeats after 1
`;

export const GROUND_READ = /* glsl */ `
uniform sampler2D uGround;       // height of the drawn ground (m)
uniform vec4 uGroundPlace;
float groundAt(vec2 p) { return textureLod(uGround, (p - uGroundPlace.xy) / uGroundPlace.zw, 0.0).r; }
`;

export const FLAME_READ = /* glsl */ `
uniform sampler2D uFlameTime;    // arrival, how long the high flame stands, life, 0 at the edge of the burning cells to 1 inside
uniform sampler2D uFlameBody;    // height, heat, spread rate, in the crowns
uniform sampler2D uFree;         // metres without flames around a place; with uLeanOn also the lean of the flames there, east and north, and the longest near by
uniform sampler2D uNear;         // the highest flame within uNearReach metres
uniform float uNearReach;
uniform vec4 uFlamePlace;
uniform float uFlameZero;
uniform float uTallest;
uniform float uFlameHeat;
uniform float uLeastAngle;       // as today: a flame is never smaller on the screen than this
uniform vec2 uLean;              // metres downwind per metre of height, from the mean wind
uniform bool uLeanOn;            // each place has its own
uniform float uLeanMost;         // the longest of them
vec2 lean;                       // of the last freeAround
float leanNear;                  // and the longest lean of the flames that can reach that place
/** Metres to the nearest place that can hold a flame, seen from above; 0 or less: here. */
float freeAround(vec2 p) {
  vec2 half2 = uFlamePlace.zw * 0.5;
  vec2 away = max(abs(p - uFlamePlace.xy - half2) - half2, 0.0);
  vec4 here = textureLod(uFree, (p - uFlamePlace.xy) / uFlamePlace.zw, 0.0);
  float out2 = length(away), edge = here.r;
  lean = uLeanOn ? here.gb : uLean;
  leanNear = uLeanOn ? here.a : uLeanMost;
  // Outside the picture the nearest flame is at least as far as the picture, and as what its edge says less the way to it.
  return out2 > 0.0 ? max(out2 + 1.0, edge - out2) : edge;
}
`;

/** Reading the smoke picture: also used by the shade on the ground. */
export const SMOKE_READ = /* glsl */ `
uniform sampler3D uSmoke;        // smoke before, smoke now, colour (0 black, 0.5 grey, 1 white), sunlight
uniform sampler2D uSmokeGround;  // ground of the air model (m), how still the air is that carries the smoke
uniform vec4 uSmokePlace;        // west edge, south edge, width, height
uniform float uSmokeTop;
uniform float uSmokeMix;         // 0: the snapshot before, 1: this one
uniform vec3 uBoxLow;
uniform vec3 uBoxHigh;           // the box of the smoke; heights above sea level
uniform vec3 uDrift;             // the way that the billows have moved (m)
float smokeStill;                // of the last smokeRead: 0 moving air, 1 still
vec4 smokeRead(vec3 p, out float above) {
  vec2 uv = (p.xy - uSmokePlace.xy) / uSmokePlace.zw;
  vec2 column = textureLod(uSmokeGround, uv, 0.0).rg;
  above = p.z - column.r;
  smokeStill = column.g;
  return textureLod(uSmoke, vec3(uv, sqrt(max(above, 0.0) / uSmokeTop)), 0.0);
}
`;

/** H8: sunlight in the smoke, broken by the land (simulated) and by gaps in the smoke before the sun (decoration). Needs NOISE_READ. */
export const BEAM_READ = /* glsl */ `
uniform sampler2D uSunTop;       // height from which the sun is seen over the land
uniform vec4 uSunTopPlace;
uniform float uBeams;            // 0: no beams
uniform vec3 uBeamEast;          // the plane that the sun looks at
uniform vec3 uBeamUp;
/**
 * "sun" is the simulated part of the sunlight that comes through the smoke to p: only where it is broken can there be gaps.
 * The answer is never more than "sun": the smoke between two beams gets darker, the beams themselves not brighter. Brighter smoke
 * in front of the flames would hide them.
 */
float beamAt(vec3 p, float sun) {
  if (uBeams <= 0.0) return sun;
  float top = textureLod(uSunTop, (p.xy - uSunTopPlace.xy) / uSunTopPlace.zw, 0.0).r;
  float n = textureLod(uNoise, vec3(dot(p, uBeamEast) / 400.0, dot(p, uBeamUp) / 400.0, uClock * 0.0035), 0.0).g;
  float gaps = mix(1.0, mix(0.35, 1.0, smoothstep(0.38, 0.58, n)), smoothstep(0.01, 0.12, sun) * (1.0 - smoothstep(0.75, 0.98, sun)));
  return sun * mix(1.0, smoothstep(-14.0, 14.0, p.z - top) * gaps, uBeams);
}
`;

/** How thick the smoke of a place is drawn. After VIEW_GLSL and SMOKE_READ. Shared, so that what lies behind smoke is hidden as much as the smoke shows. */
export const SMOKE_THICK = /* glsl */ `
/** What smokeRead gave, between the two snapshots, in parts of the thick reference. */
float smokeAmount(vec4 s) { return mix(s.r * s.r, s.g * s.g, uSmokeMix) * ${MOST.toFixed(5)}; }
const float SMOKE_PLAIN = 0.535; // billows of this height take away the mean of what the noise takes away
uniform vec2 uStill;             // H7 near the ground, J7 higher up
/** How much the smoke of the last smokeRead lies in flat sheets: 0 not, 1 fully. */
float smokeLies(float above) { return smokeStill * mix(uStill.x, uStill.y, smoothstep(120.0, 320.0, above)); }
/** Thickness, 0 to about 1 and more: n is the height of the billows here (0 to 1). They only take away from the simulated smoke. */
float smokeThick(float amount, float n, float still) {
  float shape = 1.0 - exp(-1.7 * amount);
  // Thin smoke is a veil: billows cut out of it would hang in the sky one by one.
  float body = smoothstep(0.0, mix(0.42, 0.26, still), shape * 1.08 - (1.0 - n) * mix(0.86, 0.60, still) * smoothstep(0.05, 0.60, shape));
  return body * (0.35 + 0.65 * shape) * max(1.0, amount) + 0.05 * amount;
}
/** Part of the smoke that is drawn at this distance from the eye. */
float smokeNearEye(float t) { return mix(uSmokeNear, 1.0, smoothstep(80.0, ${FULL_FROM.toFixed(5)}, t)); }
/** Dark smoke holds back blue and green more than red: a fire behind it is deep red (H4). Pale smoke does so much less. */
vec3 holdsBack(float tone) { return mix(vec3(0.72, 1.0, 1.45), vec3(0.95, 1.0, 1.06), smoothstep(0.1, 0.7, tone)); }
`;
