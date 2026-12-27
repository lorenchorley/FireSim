/**
 * Shader text for the plants of speciesModels.ts (GLSL ES 3.00): bark from its own pictures, leaves from their own sheet, soft light through
 * the leaves, a shadow map, and the states green, just burnt, brown and one year later. The page studies/plants uses it as it is; for the
 * look G15 the parts BARK and LEAF are the ones to take over.
 */
import { SHEET_SIDE, SpeciesTile } from './leafSheet';

export const PLANT_IN = /* glsl */ `
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aNor;
layout(location = 2) in vec2 aUv;
layout(location = 3) in vec4 aMat;       // part, light in the crown, order or thinness, clump
uniform vec3 uSize;                      // width, height, width of the plant (m)
uniform vec4 uPlace;                     // where its foot stands, turned by
vec3 turned(vec3 p) { float c = cos(uPlace.w), s = sin(uPlace.w); return vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z); }
vec3 placed() { return turned(aPos * uSize) + uPlace.xyz; }
`;

export const SPECIES_VERT = /* glsl */ `#version 300 es
precision highp float;
${PLANT_IN}
uniform mat4 uView;
uniform mat4 uSunView;
out vec3 vN; out vec2 vUv; out vec4 vMat; out vec3 vAt; out vec3 vShade; out vec2 vMore;
flat out float vTile;
void main() {
  vec3 w = placed();
  vN = turned(normalize(aNor / uSize));
  vUv = aUv;
  vMat = aMat;
  vAt = w;
  vShade = (uSunView * vec4(w, 1.0)).xyz * 0.5 + 0.5;
  vMore = vec2(aPos.y, fract(sin(aMat.w * 12.9898 + uPlace.x) * 43758.5453));
  vTile = floor(aUv.x * ${SHEET_SIDE}.0) + ${SHEET_SIDE}.0 * floor(aUv.y * ${SHEET_SIDE}.0);
  gl_Position = uView * vec4(w, 1.0);
}`;

/** Light of the day, the same for plants and ground. */
export const LIGHT = /* glsl */ `
uniform vec3 uEye, uSun, uSunCol, uSkyCol, uGroundCol;
uniform highp sampler2DShadow uShadow;
uniform float uShadowPx;
float sunlight(vec3 s, float bias) {
  if (s.x < 0.0 || s.y < 0.0 || s.x > 1.0 || s.y > 1.0) return 1.0;
  float sum = 0.0, d = uShadowPx;
  for (int k = 0; k < 5; k++) {
    vec2 o = k == 0 ? vec2(0.0) : vec2(k < 3 ? -1.0 : 1.0, (k & 1) == 0 ? -1.0 : 1.0) * 1.1;
    sum += texture(uShadow, vec3(s.xy + o * d, s.z - bias));
  }
  return sum * 0.2;
}
vec3 screen(vec3 c) {
  c = max(c * 1.08 - 0.002, 0.0);
  c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14);
  return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
}
`;

const BARK = /* glsl */ `
vec3 barkOf(vec3 n, out vec3 bent, out float gloss) {
  float thin = vMat.z;
  float slow = texture(uBark, vec3(vUv * vec2(1.0, 0.5), uLayer.x)).a;
  float fine = texture(uBark, vec3(vUv, uLayer.x)).g;
  // The rough bark ends in long torn tongues, not in a ring.
  float torn = texture(uBark, vec3(vUv * vec2(2.0, 0.11), uLayer.x)).g;
  float edge = uRough.x + (slow - 0.5) * min(0.09, uRough.x * 0.6) + (torn - 0.5) * min(0.07, uRough.x * 0.6) + (fine - 0.5) * 0.025;
  float rough = (1.0 - smoothstep(edge - 0.012, edge + 0.012, vMore.x)) * step(thin + (slow - 0.5) * 0.12 * step(0.01, thin), uRough.y);
  vec4 t = texture(uBark, vec3(vUv, rough > 0.5 ? uLayer.x : uLayer.y));
  float high = t.g;
  // Rough bark is grey outside; its cracks show the inner colour.
  vec3 c = rough > 0.5 ? mix(uRoughA, uRoughB, t.r) * mix(0.22, 1.18, high) : mix(uSmoothA, uSmoothB, t.r) * mix(0.45, 1.06, high);
  c = mix(c, uMark, t.b * (rough > 0.5 ? uMarks.x : uMarks.y));
  // Thin wood is younger: smoother and warmer.
  c = mix(c, mix(uSmoothA, uRoughB, 0.35) * 0.8, smoothstep(0.7, 1.0, thin) * 0.7);
  float relief = (rough > 0.5 ? uRough.z : uRough.w) * (1.0 - 0.8 * smoothstep(0.2, 0.6, thin));
  vec3 px = dFdx(vAt), py = dFdy(vAt);
  vec3 r1 = cross(py, n), r2 = cross(n, px);
  // At the rim of a trunk the slope cannot be known: no relief there.
  relief *= smoothstep(0.12, 0.45, abs(dot(n, normalize(uEye - vAt))));
  // Far away one point of the picture holds several cracks: relief would only make a pattern of dots there.
  relief *= 1.0 - smoothstep(0.004, 0.016, max(fwidth(vUv.x), fwidth(vUv.y) * 2.0));
  float det = dot(px, r1);
  vec3 slope = sign(det) * (dFdx(high) * r1 + dFdy(high) * r2) * relief;
  bent = normalize(abs(det) * n - slope + n * 1e-9);
  gloss = rough > 0.5 ? 0.0 : 0.12;
  if (uState > 0.5 && uState < 3.5) {
    // Black from the foot, uneven, as high as this species is burnt; brown and dry above.
    float to = uBlack + (slow - 0.5) * 0.35 + (high - 0.5) * 0.06;
    float black = 1.0 - smoothstep(to - 0.05, to + 0.05, vMore.x);
    black = max(black, uBlack > 0.8 ? 0.93 : 0.0);
    vec3 soot = mix(vec3(0.007, 0.0065, 0.006), vec3(0.052, 0.049, 0.047), high * high * (0.35 + 0.65 * t.r));
    vec3 dry = uState > 2.5 ? c * 0.85 : mix(c, c * vec3(0.72, 0.52, 0.36), 0.75);
    c = mix(dry, soot, black);
    gloss *= 1.0 - black;
  }
  return c;
}
`;

const LEAF = /* glsl */ `
vec3 leafOf(vec4 t, float below) {
  bool flower = vTile > ${SpeciesTile.Candle}.0 - 0.5;
  float one = vMore.y, other = fract(vMat.z * 37.0 + one * 7.0);
  // The paler side is the one that looks to the ground.
  vec3 green = mix(uTop, uUnder, 0.6 * below);
  green *= 0.82 + 0.36 * other;
  green = mix(green, green * vec3(1.16, 1.02, 0.68), 0.4 * one * one);
  vec3 c = mix(green, flower ? uFlower : uNew, t.g);
  if (flower) c = mix(uFlowerB, uFlower, smoothstep(0.35, 0.8, t.r));
  if (uState > 2.5 && !flower) c = mix(mix(uNew, uTop, 0.35 * other), uYoung, t.g * 0.95);
  c = mix(c, vec3(0.16, 0.10, 0.06), t.b * 0.8);
  if (uState > 1.5 && uState < 2.5) {
    vec3 dead = mix(vec3(0.27, 0.125, 0.045), vec3(0.34, 0.21, 0.085), other);
    c = mix(dead, vec3(0.17, 0.115, 0.07), one * one) * (0.75 + 0.5 * other);
  }
  c *= 0.22 + 0.72 * t.r;
  // Leaves of these trees are dull: less colour than the plain number has.
  return flower ? c * 1.35 : mix(vec3(dot(c, vec3(0.3, 0.59, 0.11))), c, 0.8);
}
`;

export const SPECIES_FRAG = /* glsl */ `#version 300 es
precision highp float;
precision highp sampler2DArray;
${LIGHT}
uniform sampler2D uSheet;
uniform sampler2DArray uBark;
uniform vec2 uLayer;                      // pictures of the rough and of the smooth bark
uniform vec4 uRough;                      // rough up to this height, and on wood of at most this thinness; relief of rough and of smooth bark (m)
uniform vec2 uMarks;                      // how much of the marks on rough and on smooth bark
uniform vec3 uRoughA, uRoughB, uSmoothA, uSmoothB, uMark;
uniform vec3 uTop, uUnder, uNew, uYoung, uFlower, uFlowerB, uDead;
uniform float uState;                     // 0 green, 1 just burnt, 2 brown, 3 one year later
uniform float uGloss;                     // how much the leaves shine
uniform float uBlack;                     // black up to this part of the height
in vec3 vN; in vec2 vUv; in vec4 vMat; in vec3 vAt; in vec3 vShade; in vec2 vMore;
flat in float vTile;
out vec4 oCol;
${BARK}
${LEAF}
void main() {
  vec3 view = normalize(uEye - vAt), n = normalize(vN), albedo;
  float below = 0.0, wrap = 0.05, through = 0.0, gloss = 0.0, cover = 1.0, open = vMat.y;
  if (vMat.x < 0.5) {
    if (dot(n, view) < 0.0 && !gl_FrontFacing) n = -n;
    vec3 bent;
    albedo = barkOf(n, bent, gloss);
    n = bent;
    open = mix(open, 1.0, 0.25) * mix(0.55, 1.0, smoothstep(0.0, 0.5, vAt.y - 0.0));
  } else {
    vec4 t = texture(uSheet, vUv, -0.7);
    cover = clamp((t.a - 0.5) / max(fwidth(t.a) * 1.7, 0.02) + 0.5, 0.0, 1.0);
    if (cover < 0.06) discard;
    if (vMat.x > 1.5) {
      bool strip = abs(vTile - ${SpeciesTile.Strip}.0) < 0.5;
      albedo = (strip ? mix(uSmoothB, uRoughB, 0.5 * vMore.y + 0.2) : uDead) * (0.3 + 0.95 * t.r);
      if (uState > 1.5) albedo *= vec3(0.6, 0.5, 0.42);
      wrap = 0.35;
    } else {
      vec3 flat0 = normalize(cross(dFdx(vAt), dFdy(vAt)));
      below = smoothstep(0.1, 0.6, -flat0.y * sign(dot(flat0, view)));
      albedo = leafOf(t, below);
      bool flower = vTile > ${SpeciesTile.Candle}.0 - 0.5;
      wrap = 0.4;
      through = flower ? 0.1 : uState > 1.5 && uState < 2.5 ? 0.25 : 0.75;
      // Only the bright parts of single leaves shine: a whole spray that shines looks like pale leaves.
      gloss = flower ? 0.02 : uGloss * smoothstep(0.62, 0.92, t.r);
    }
  }
  float lit = sunlight(vShade, vMat.x < 0.5 ? 0.0016 : 0.0024);
  float ndl = dot(n, uSun);
  float day = clamp((ndl + wrap) / (1.0 + wrap), 0.0, 1.0);
  // A side that looks to the ground gets no sun on it, only what comes through.
  day *= 1.0 - 0.7 * below;
  float back = clamp((-ndl + 0.35) / 1.35, 0.0, 1.0) * through;
  float glare = pow(clamp(dot(-view, uSun), 0.0, 1.0), 5.0) * through;
  vec3 sky = mix(uGroundCol, uSkyCol, 0.5 + 0.5 * n.y);
  vec3 c = albedo * (uSunCol * lit * day * (0.45 + 0.55 * open) + sky * open * open);
  c += albedo * vec3(1.15, 1.25, 0.45) * uSunCol * lit * (0.3 * back + 0.6 * glare);
  vec3 h = normalize(view + uSun);
  c += uSunCol * lit * gloss * pow(clamp(dot(n, h), 0.0, 1.0), 22.0) * 0.55;
  oCol = vec4(screen(c), cover);
}`;

/** For the shadow map: only where a leaf is. */
export const SHADOW_VERT = /* glsl */ `#version 300 es
precision highp float;
${PLANT_IN}
uniform mat4 uSunView;
out vec2 vUv; out float vPart;
void main() { vUv = aUv; vPart = aMat.x; gl_Position = uSunView * vec4(placed(), 1.0); }`;
export const SHADOW_FRAG = /* glsl */ `#version 300 es
precision mediump float;
uniform sampler2D uSheet;
in vec2 vUv; in float vPart;
void main() { if (vPart > 0.5 && texture(uSheet, vUv).a < 0.45) discard; }`;
