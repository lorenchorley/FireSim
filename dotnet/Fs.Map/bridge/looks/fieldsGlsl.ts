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
uniform vec2 uLean;              // metres downwind per metre of height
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
uniform sampler2D uSmokeGround;
uniform vec4 uSmokePlace;        // west edge, south edge, width, height
uniform float uSmokeTop;
uniform float uSmokeMix;         // 0: the snapshot before, 1: this one
uniform vec3 uBoxLow;
uniform vec3 uBoxHigh;           // the box of the smoke; heights above sea level
uniform vec3 uDrift;             // the way that the billows have moved (m)
vec4 smokeRead(vec3 p, out float above) {
  vec2 uv = (p.xy - uSmokePlace.xy) / uSmokePlace.zw;
  above = p.z - textureLod(uSmokeGround, uv, 0.0).r;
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
/** "sun" is the simulated part of the sunlight that comes through the smoke to p: only where it is broken can there be gaps. */
float beamAt(vec3 p, float sun) {
  if (uBeams <= 0.0) return sun;
  float top = textureLod(uSunTop, (p.xy - uSunTopPlace.xy) / uSunTopPlace.zw, 0.0).r;
  float n = textureLod(uNoise, vec3(dot(p, uBeamEast) / 400.0, dot(p, uBeamUp) / 400.0, uClock * 0.0035), 0.0).g;
  float gaps = mix(1.0, 0.08 + 2.2 * smoothstep(0.42, 0.60, n), smoothstep(0.01, 0.12, sun) * (1.0 - smoothstep(0.75, 0.98, sun)));
  return min(sun * mix(1.0, smoothstep(-14.0, 14.0, p.z - top) * gaps, uBeams), 1.0);
}
`;
