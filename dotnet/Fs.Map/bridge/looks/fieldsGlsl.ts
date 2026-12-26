/**
 * Shader text for reading the values of the simulation (fields.ts). Each block declares its own uniforms: give the blocks that a
 * look uses as separate entries of its `glsl`, then a block that two looks use goes into the pass once.
 */
export const NOISE_READ = /* glsl */ `
uniform sampler3D uNoise;        // red folds, green billows, blue and alpha broad noise; repeats after 1
`;

export const GROUND_READ = /* glsl */ `
uniform sampler2D uGround;       // height of the drawn ground (m)
uniform vec4 uGroundPlace;
float groundAt(vec2 p) { return textureLod(uGround, (p - uGroundPlace.xy) / uGroundPlace.zw, 0.0).r; }
`;

export const FLAME_READ = /* glsl */ `
uniform sampler2D uFlameTime;    // arrival, how long the high flame stands, life, burning
uniform sampler2D uFlameBody;    // height, heat, spread rate, in the crowns
uniform sampler2D uFree;
uniform vec4 uFlamePlace;
uniform float uFlameZero;
uniform float uTallest;
uniform float uFlameHeat;
uniform float uLeastAngle;       // as today: a flame is never smaller on the screen than this
uniform vec2 uLean;              // metres downwind per metre of height, from the mean wind
uniform bool uLeanOn;            // each place has its own: uLeanMap, the same place as the flame pictures
uniform sampler2D uLeanMap;
uniform float uLeanMost;         // the longest of them
/** Metres to the nearest place that can hold a flame, seen from above; 0 or less: here. */
float freeAround(vec2 p) {
  vec2 half2 = uFlamePlace.zw * 0.5;
  vec2 away = max(abs(p - uFlamePlace.xy - half2) - half2, 0.0);
  float out2 = length(away), edge = textureLod(uFree, (p - uFlamePlace.xy) / uFlamePlace.zw, 0.0).r;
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
