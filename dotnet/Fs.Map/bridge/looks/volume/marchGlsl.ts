/**
 * One walk along each ray, through flames (G4) and smoke (G9) together, so that each hides the other where it should.
 * Far from both the walk takes long steps: `uFree` says how many metres around a place hold no flame.
 */
import { DARKNESS } from './smokeField';
import { BEAM_READ, FLAME_READ, GROUND_READ, NOISE_READ, SMOKE_READ, SMOKE_THICK } from '../fieldsGlsl';
import { VIEW_GLSL } from '../viewGlsl';

const f = (n: number): string => n.toFixed(5);

/** Smoke of a cell of the air (100 m) stands closer together over the front, which is about a third as deep. */
const GATHERED = 3;
/** Steps for the smoke beyond the model (J5). */
const LONG_STEPS = 28;

/** What both walks read and share: the smoke in the whole picture (SMOKE_FRAG) and the flames with the smoke over the front (FLAME_FRAG). */
const SHARED = /* glsl */ `
${VIEW_GLSL}
${NOISE_READ}
${GROUND_READ}
${FLAME_READ}
${SMOKE_READ}
${BEAM_READ}
uniform float uFireRed;          // J3: the fire lights the smoke above it from below, at night
${SMOKE_THICK}
uniform bool uFlamesOn;
uniform bool uSmokeOn;
uniform float uCrowns;           // H1
uniform float uRanks;            // J1
uniform vec4 uAway;              // J5: the way the wind goes, how far the smoke is drawn on (m), margin at the sides of the model (m)
uniform vec3 uFarLow;
uniform vec3 uFarHigh;           // the box of the smoke with the part beyond the model
uniform bool uVeilOn;            // H4
uniform int uSteps;
uniform float uStride;           // longer steps where there are fewer of them, so that each level of detail reaches as far
uniform float uSmokeSteps;
uniform vec2 uFullSize;
uniform vec2 uLowSize;
uniform vec2 uThinSize;          // of the smoke picture

/** Light of hot soot: 0 is dull red (about 900 K), 1 is yellow white (about 1500 K). */
vec3 glow(float k) { return vec3(1.75, 0.80, 0.24) * pow(vec3(k), vec3(1.5, 2.7, 4.6)); }

/** Folds of the flame at one size (the noise repeats after 2^k metres), and the slow change that lets tongues rise and tear off. */
vec2 folds(vec2 q, float h, float k, float lift) {
  float size = exp2(k), up = uClock * 0.80 / sqrt(size);
  vec3 n = vec3(q.x * 0.94 + q.y * 0.34, q.y * 0.94 - q.x * 0.34, h * 0.38) / size - vec3(0.0, 0.0, up);
  vec4 broad = textureLod(uNoise, n * vec3(0.41, 0.41, 0.55) + vec3(0.0, 0.3, 0.0), 0.0);
  n.xy += (broad.ba - 0.5) * (0.10 + 0.22 * lift);
  return vec2(textureLod(uNoise, n, 0.0).r, broad.r);
}

/** How much burning gas is at p. "tall" is the flame height that is drawn here, "leap" the metres that hold nothing around p when there is none. */
float flame(vec3 p, float ground, float t, out float heat, out float tall, out float leap) {
  heat = 0.0;
  vec2 q = p.xy - lean * max(p.z - ground, 0.0) * 0.85;
  float h = p.z - groundAt(q);
  vec2 uv = (q - uFlamePlace.xy) / uFlamePlace.zw;
  vec4 a = textureLod(uFlameTime, uv, 0.0), b = textureLod(uFlameBody, uv, 0.0);
  b.w *= uCrowns;
  tall = max(max(b.x, 0.5), t * uLeastAngle * mix(0.3 + 0.7 * b.y, 0.25 + 0.75 * b.y * b.y, uRanks));
  // From far away a low flame is drawn higher than it is, else nobody sees it. So far its front is also one even band, without the
  // gaps between tongues, which are smaller than a pixel there: the same rule as today's flames (setView in fireLayer.ts). Gaps are
  // filled; nothing gets lower or weaker by it.
  float far = 1.0 - max(b.x, 0.5) / tall;
  float since = uTime - uFlameZero - a.x;
  float here = smoothstep(0.0, 0.22, a.w) * smoothstep(0.0, 20.0, since) * (1.0 - smoothstep(a.z * 0.55, a.z * 1.35, since));
  leap = 0.09 * tall;
  if (here <= 0.0 || h > 1.6 * tall || h < -3.0) {
    // The place below may hold no flame, or a low one, while high ones stand beside it: they say how far a leap may go.
    float near = max(textureLod(uNear, uv, 0.0).r, t * uLeastAngle);
    leap = max(min((h - 1.5 * near) * 0.6, 0.8 * uNearReach), clamp((h - 1.5 * tall) * 0.6, leap, max(0.09 * near, leap)));
    return 0.0;
  }
  h = max(h, 0.0);
  // The front: a high wall that stands as deep as it is tall, more or less. Behind it low flames, here and there.
  float high = clamp(max(a.y, mix(0.75 * mix(1.0, mix(0.35, 1.0, smoothstep(0.02, 0.25, b.z)), uRanks), 1.2, far) * tall / max(b.z, 0.003)), 1.0, a.z * 0.9);
  // In the crowns (b.w, H1): a deeper wall without gaps up to three quarters of its height, with uneven tips.
  high *= 1.0 + 0.6 * b.w;
  float lead = 1.0 - smoothstep(0.55, 1.35, since / high);
  // Tongues grow with the flame, but slower than it: a very high flame has many of them.
  float k = log2(4.6 * sqrt(tall)), k0 = floor(k), part = k - k0;
  vec2 n = mix(folds(q, h, k0, h / tall), folds(q, h, k0 + 1.0, h / tall), part);
  // Towards a side of the fire that does not move now, tongues get lower and tear apart: no straight wall there.
  float rim = mix(smoothstep(0.05, 0.75, a.w + 1.6 * (n.y - 0.5)), 1.0, 0.8 * far);
  float spots = smoothstep(0.50, 0.62, n.y);
  float top = tall * mix(0.30 * spots, 1.0 + b.w * clamp(1.6 * (n.y - 0.55), -0.35, 0.25), lead) * mix(0.25, 1.0, rim);
  leap = clamp((h - 1.5 * top) * 0.5, 0.05 * tall, 0.12 * tall);
  tall = max(top, 0.25 * tall);
  if (h > 1.5 * top) return 0.0;
  float u = h / max(top, 0.05);
  float fold = 1.0 - abs(2.0 * n.x - 1.0) * 3.2, torn = 2.2 * (0.5 - n.y);
  fold = mix(fold, max(fold, 0.6), 0.7 * far);
  float room = 1.0 - smoothstep(0.15, 1.15, u + torn - 0.8 * far * max(torn, 0.0)) * 1.7 - (1.0 - here) * 1.2 - (1.0 - rim) * 0.7 + b.w * lead * 0.5 * (1.0 - smoothstep(0.55, 0.95, u));
  float g = clamp(fold + room * 0.7 - 0.70 + 0.25 * lead * (1.0 - smoothstep(0.0, 0.3, u)), 0.0, 1.0);
  heat = clamp(0.36 + 0.66 * g + 0.30 * (1.0 - u) * (1.0 - u) - 0.16 * u, 0.0, 1.15) * (0.86 + 0.14 * b.y) * (0.84 + 0.16 * lead);
  return g;
}

/** Smoke at p: thickness 0 to about 1, sunlight that reaches it, warmth. The billows only take away from the simulated smoke. */
float smoke(vec3 p, float t, out vec4 s, out float above) {
  vec3 from = p;
  float left = 1.0;
  if (uAway.z > 0.0) {
    // Beyond the model (J5): the smoke that left it goes on with the wind and gets thinner.
    vec2 low = uSmokePlace.xy + uAway.w, high = uSmokePlace.xy + uSmokePlace.zw - uAway.w, wind = uAway.xy;
    vec2 back = vec2(abs(wind.x) > 0.05 ? (p.x - (wind.x > 0.0 ? high.x : low.x)) / wind.x : 0.0, abs(wind.y) > 0.05 ? (p.y - (wind.y > 0.0 ? high.y : low.y)) / wind.y : 0.0);
    float way = max(max(back.x, back.y), 0.0);
    from.xy -= wind * way;
    left = exp(-way / uAway.z);
  }
  s = smokeRead(from, above);
  float amount = smokeAmount(s) * left;
  if (amount < 0.002) return 0.0;
  float still = smokeLies(above);
  vec3 q = p - uDrift;
  float n = textureLod(uNoise, q / 1150.0, 0.0).g * 0.62 + textureLod(uNoise, (q - uDrift * 0.35).yzx / 290.0, 0.0).g * 0.38;
  float close = 1.0 - smoothstep(300.0, 1400.0, t);
  if (close > 0.0) n = mix(n, textureLod(uNoise, (q - uDrift * 0.8).zxy / 74.0, 0.0).g, 0.30 * close);
  // In still air smoke lies in flat sheets that hardly move, with an even upper side (H7, J7).
  if (still > 0.02) {
    vec2 slow = p.xy - uDrift.xy * 0.5;
    n = mix(n, textureLod(uNoise, vec3(slow / 1900.0, p.z / 520.0), 0.0).g * 0.6 + textureLod(uNoise, vec3(slow.yx / 610.0, p.z / 150.0 + uClock * 0.003), 0.0).g * 0.4, still);
  }
  // Beyond the model the steps are long: only large billows there, small ones would become grain.
  if (left < 1.0) n = mix(n, textureLod(uNoise, q / 3400.0, 0.0).g, smoothstep(0.0, 0.12, 1.0 - left));
  return smokeThick(amount, n, still);
}

/** Colour of the smoke itself: black, grey, white (H6). */
vec3 smokeBody(float tone) {
  return tone < 0.5 ? mix(vec3(0.085, 0.070, 0.060), vec3(0.52, 0.51, 0.50), tone * 2.0) : mix(vec3(0.52, 0.51, 0.50), vec3(0.97, 0.97, 0.95), tone * 2.0 - 1.0);
}

/**
 * Smoke that rolls over the front, close to the flames (H4). The air of the model knows it only as the mean of a cell of 100 m;
 * near the flames it is gathered into billows with gaps. Where the model has no smoke there is none.
 */
float frontSmoke(vec3 p, float up, float t, out vec4 s, out float fine) {
  float above;
  fine = 0.0;
  s = smokeRead(p, above);
  float amount = smokeAmount(s);
  if (amount < 0.01) return 0.0;
  // It stands on the fire: straight below, along the lean of the flames, there are high flames now or were a moment ago. It reaches
  // up to five times as high as they do and gets thinner on the way.
  vec2 foot = p.xy - lean * 0.85 * up * uTallest, uv = (foot - uFlamePlace.xy) / uFlamePlace.zw;
  vec4 a = textureLod(uFlameTime, uv, 0.0);
  float tall = textureLod(uFlameBody, uv, 0.0).x, since = uTime - uFlameZero - a.x, high = up * uTallest / max(tall, 1.0);
  float place = smoothstep(0.5, 2.5, tall) * smoothstep(-10.0, 10.0, since) * (1.0 - smoothstep(1.5, 5.0, since / max(a.y, 1.0)));
  place *= (1.0 - smoothstep(1.5, 5.0, high)) * (1.0 - smoothstep(1.0, 1.6, up)) * smoothstep(8.0, 45.0, t);
  if (amount * place < 0.01) return 0.0;
  float size = clamp(uTallest * 0.9, 9.0, 45.0);
  // Drawn out along the way that it rises, so that it hangs together from the flames up.
  vec3 q = vec3(foot - uDrift.xy * 0.15, (p.z - uClock * 5.0) * 0.55);
  float n = textureLod(uNoise, q / (size * 3.4), 0.0).g;
  fine = textureLod(uNoise, q.yzx / (size * 1.2) + 0.37, 0.0).g;
  // Thin smoke has soft gaps, thick smoke has edges.
  float thick = smoothstep(0.1, 1.0, amount);
  float body = smoothstep(mix(0.28, 0.42, thick), mix(0.90, 0.76, thick), n * 0.72 + fine * 0.28 + 0.12 * smoothstep(0.2, 1.0, high) - 0.20 * exp(-high * 5.0));
  return body * place * min(amount, 2.5) * ${f(GATHERED)};
}

vec3 smokeColour(vec3 p, vec3 rd, vec4 s, float d, float above, float t, float weight) {
  // Billows shade each other: a second look a little nearer to the sun, where this step counts and the sun gets there.
  vec4 s2; float a2;
  float toward = weight * s.a > 0.012 ? smoke(p + uToSun * 85.0, t + 1.0e4, s2, a2) : d;
  float shade = exp(-(d * 30.0 + toward * 95.0) * ${f(DARKNESS)});
  float mu = dot(rd, uToSun);
  float lit = beamAt(p, s.a);
  float phase = 0.62 + 0.85 * pow(max(mu, 0.0), 6.0) + 0.22 * max(-mu, 0.0);
  vec3 body = smokeBody(s.b);
  vec3 sun = dot(uSmokeRed, uSmokeRed) > 0.0 ? pow(vec3(max(lit, 0.004)), uSmokeRed) : vec3(lit);
  vec3 light = uSunLight * phase * sun * (shade + 0.14) + uSkyLight * (0.55 + 0.45 * s.a);
  vec3 c = body * light * uLightExposure / 1.45;
  if (uFlameHeat > 0.0) {
    float side = max(freeAround(p.xy), 0.0);
    c += vec3(1.5, 0.42, 0.07) * uFlameHeat * (0.10 + 0.90 * uNight) * exp(-side / 55.0 - max(above, 0.0) / 70.0);
    if (uFireRed > 0.0) c += vec3(1.1, 0.27, 0.035) * uFireRed * (0.35 + body) * (0.35 + 0.65 * shade) * exp(-side / 420.0 - max(above, 0.0) / 260.0);
  }
  return c;
}

/** The smoke over the front at p: what smokeRead gives, its thickness, its small billows. */
vec4 veilAt(vec3 p, float t, out vec2 kept) {
  vec4 s;
  float fine, d = frontSmoke(p, max(p.z - groundAt(p.xy), 0.0) / uTallest, t, s, fine);
  kept = vec2(d * ${f(DARKNESS)}, fine);
  return s;
}

/** The part of a ray inside the box of the smoke, and of the smoke that goes on beyond the model. */
void smokeSpan(vec3 ro, vec3 rd, vec3 low, vec3 high, out float from, out float to) {
  vec3 a = (low - ro) / rd, b = (high - ro) / rd, lo = min(a, b), hi = max(a, b);
  from = max(max(lo.x, lo.y), max(lo.z, 0.0));
  to = min(min(hi.x, hi.y), hi.z);
}
/** Eight distances along that part, closer together near the eye: there the smoke picture says how much smoke lies before them. */
const vec4 KNOTS_A = vec4(0.00552, 0.03125, 0.08612, 0.17678), KNOTS_B = vec4(0.30882, 0.48714, 0.71612, 1.0);
`;

/**
 * The smoke, in a picture of its own with a quarter of the rays. It gives its light, its mean colour, and how much smoke lies before each
 * of eight distances (as optical depth), so that flames, trees and rock can stand inside the smoke.
 */
export const SMOKE_FRAG = /* glsl */ `
${SHARED}
layout(location = 0) out vec4 smokeLight;
layout(location = 1) out vec4 smokeA;
layout(location = 2) out vec4 smokeB;

void main() {
  vec2 full = (floor(gl_FragCoord.xy) + 0.5) / uThinSize;
  float dist, s0, s1, i0, i1;
  vec3 rd = viewRay(full, texelFetch(uDepth, ivec2(full * uFullSize), 0).r, dist), ro = uCameraPlace;
  smokeLight = smokeA = smokeB = vec4(0.0);
  smokeSpan(ro, rd, uFarLow, uFarHigh, s0, s1);
  if (min(s1, dist) <= s0) return;
  vec4 knotsA = s0 + (s1 - s0) * KNOTS_A, knotsB = s0 + (s1 - s0) * KNOTS_B;
  float end = min(s1, dist);
  smokeSpan(ro, rd, uBoxLow, uBoxHigh, i0, i1);
  i1 = max(min(i1, end), i0);
  // The part beyond the model gets fewer and longer steps.
  float inner = max((i1 - i0) / uSmokeSteps, 4.0), outer = max((end - s0 - (i1 - i0)) / ${LONG_STEPS}.0, 4.0);
  // Four rays side by side start at four parts of a step. readSmoke takes the mean of just these four: more steps, and no grain.
  ivec2 four = ivec2(gl_FragCoord.xy) & 1;
  float jitter = (four.x == 0 ? (four.y == 0 ? 0.5 : 3.5) : (four.y == 0 ? 2.5 : 1.5)) / 4.0;
  vec3 light = vec3(0.0), through = vec3(1.0);
  float tone = 0.0, weight = 0.0, t = s0;
  for (int i = 0; i < int(uSmokeSteps) + ${LONG_STEPS} + 2; i++) {
    if (t >= end) break;
    float slab = t >= i0 && t < i1 ? inner : t < i0 && i1 > i0 ? min(outer, max(i0 - t, 1.0)) : outer;
    slab = min(slab, max(end - t, 1.0));
    vec4 s; float above;
    vec3 q = ro + rd * (t + slab * jitter);
    float d = smoke(q, t, s, above) * smokeNearEye(t);
    if (d > 0.002) {
      float tau = d * slab * ${f(DARKNESS)};
      vec3 stop = 1.0 - exp(-tau * holdsBack(s.b));
      vec3 c = smokeColour(q, rd, s, d, above, t, through.g * stop.g);
      light += through * stop * mix(c, uFogColour * uLightExposure, fogPart(t));
      tone += through.g * stop.g * s.b;
      weight += through.g * stop.g;
      through *= 1.0 - stop;
      bool thick = through.r < 0.04;
      if (thick) tau += 3.0;
      smokeA += tau * clamp((knotsA - t) / slab, 0.0, 1.0);
      smokeB += tau * clamp((knotsB - t) / slab, 0.0, 1.0);
      if (thick) break;
    }
    t += slab;
  }
  smokeLight = vec4(light, weight > 0.0 ? tone / weight : 0.5);
}
`;

/** The flames and the smoke over the front, joined with the smoke picture. */
export const FLAME_FRAG = /* glsl */ `
${SHARED}
uniform sampler2D uThinLight;
uniform sampler2D uThinA;
uniform sampler2D uThinB;
out vec4 result;                 // light, and how much of the picture behind stays visible

vec4 knotsA, knotsB, startsA, startsB, moreA, moreB;
/** How much smoke lies before the distance t (optical depth). */
float tauAt(float t) { return dot(clamp((t - startsA) / (knotsA - startsA), 0.0, 1.0), moreA) + dot(clamp((t - startsB) / (knotsB - startsB), 0.0, 1.0), moreB); }
void setKnots(vec4 a, vec4 b) {
  moreA = a - vec4(0.0, a.xyz);
  moreB = b - vec4(a.w, b.xyz);
}

/**
 * The smoke picture at this ray, up to the distance of what stands there. A neighbour that sees farther is right too: its eight distances
 * say what lies before this one. A neighbour whose ray ends nearer (a tree, a rock) knows less and hardly counts.
 * Nine neighbours, weighted so that even and odd columns and rows count the same: this takes the four starts of SMOKE_FRAG out again.
 */
vec4 readSmoke(vec2 uv, float dist) {
  vec2 at = uv * uThinSize - 1.0, base = floor(at), part = at - base;
  vec4 sum = vec4(0.0), a = vec4(0.0), b = vec4(0.0);
  float all = 0.0;
  for (int i = 0; i < 9; i++) {
    vec2 o = vec2(float(i % 3), float(i / 3)), w2 = 0.5 * mix(mix(1.0 - part, vec2(1.0), step(0.5, o)), part, step(1.5, o));
    ivec2 texel = ivec2(clamp(base + o, vec2(0.0), uThinSize - 1.0));
    float d;
    viewRay((vec2(texel) + 0.5) / uThinSize, texelFetch(uDepth, ivec2((vec2(texel) + 0.5) / uThinSize * uFullSize), 0).r, d);
    float near = max(dist - d, 0.0) / (0.1 * d), w = (w2.x * w2.y + 1.0e-4) / (1.0 + near * near);
    vec4 l = texelFetch(uThinLight, texel, 0), a1 = texelFetch(uThinA, texel, 0), b1 = texelFetch(uThinB, texel, 0);
    setKnots(a1, b1);
    // Only the light of the smoke before this distance.
    l.rgb *= (1.0 - exp(-tauAt(dist))) / max(1.0 - exp(-b1.w), 1.0e-4);
    sum += w * l;
    a += w * a1;
    b += w * b1;
    all += w;
  }
  setKnots(a / all, b / all);
  return sum / all;
}

void main() {
  vec2 full = (floor(gl_FragCoord.xy) + 0.5) / uLowSize;
  float dist;
  vec3 rd = viewRay(full, texelFetch(uDepth, ivec2(full * uFullSize), 0).r, dist), ro = uCameraPlace;
  float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
  vec3 light = vec3(0.0), through = vec3(1.0), hold = vec3(1.0);

  // The smoke of the ray, from its own picture.
  vec4 smoked = vec4(0.0);
  float hidden = 0.0, tauEnd = 0.0, most = 1.0;
  knotsA = knotsB = vec4(1.0);
  startsA = startsB = moreA = moreB = vec4(0.0);
  if (uSmokeOn) {
    float s0, s1;
    smokeSpan(ro, rd, uFarLow, uFarHigh, s0, s1);
    if (min(s1, dist) > s0) {
      knotsA = s0 + (s1 - s0) * KNOTS_A;
      knotsB = s0 + (s1 - s0) * KNOTS_B;
      startsA = vec4(s0, knotsA.xyz);
      startsB = vec4(knotsA.w, knotsB.xyz);
      smoked = readSmoke(full, dist);
      tauEnd = tauAt(dist);
      most = max(1.0 - exp(-tauEnd), 1.0e-4);
      hold = holdsBack(smoked.a);
    }
  }

  // The part where flames can be: under the highest flame over the highest ground is not known here, so the walk itself finds it.
  bool veils = uSmokeOn && uVeilOn;
  // The smoke over the front has large billows: one reading serves for several steps of the flames.
  vec4 veil = vec4(0.0), veilA = vec4(0.0), veilB = vec4(0.0);
  vec2 keptA = vec2(0.0), keptB = vec2(0.0);
  float veilThick = 0.0, veilFine = 0.0, veilFrom = 0.0, veilNext = 0.0, veilStep = max(0.22 * uTallest, 1.5) * uStride;
  // Round the eye a few metres stay clear: a person in the flames sees their folds and gaps, not one even surface.
  float clearing = clamp(0.8 * uTallest, 3.0, 16.0);
  float t = 0.0, end = uFlamesOn ? min(dist, 3.0e4) : -1.0;
  for (int i = 0; i < uSteps; i++) {
    if (t >= end) break;
    vec3 p = ro + rd * t;
    float jump;
    float highest = max(uTallest, t * uLeastAngle) * 1.6;
    float side = freeAround(p.xy), more = veils ? 0.2 * uTallest : 0.0, gap = side - (t * uLeastAngle > uTallest ? uLeanMost : leanNear) * 0.85 * highest - more;
    float ground = 0.0;
    if (gap <= 0.0) {
      ground = groundAt(p.xy);
      gap = (p.z - ground - highest) * 0.6;
    }
    if (gap > 0.0) jump = max(gap, 0.5) * (0.85 + 0.15 * jitter);
    else {
      float heat, tall, leap;
      float g = flame(p, ground, t, heat, tall, leap) * smoothstep(0.15, 1.0, t / clearing);
      if (veils && t >= veilNext) {
        // Readings at the same distances for all rays, and an even change between them: else they show as round shells.
        float at = floor(log(1.0 + 0.004 * t / veilStep) / 0.004 + 0.001), last = veilNext;
        float t0 = (exp(0.004 * at) - 1.0) * veilStep / 0.004, t1 = (exp(0.004 * (at + 1.0)) - 1.0) * veilStep / 0.004;
        if (abs(t0 - last) < 0.05 * veilStep && last > 0.0) {
          veilA = veilB;
          keptA = keptB;
        } else veilA = veilAt(ro + rd * t0, t0, keptA);
        veilB = veilAt(ro + rd * t1, t1, keptB);
        veilFrom = t0;
        veilNext = t1;
      }
      if (veils) {
        float part = clamp((t - veilFrom) / (veilNext - veilFrom), 0.0, 1.0);
        veil = mix(veilA, veilB, part);
        vec2 kept = mix(keptA, keptB, part);
        veilThick = kept.x;
        veilFine = kept.y;
      }
      float d = veilThick;
      // Behind thick flame less is seen: longer steps.
      float dt = (g > 0.0 ? 0.055 * tall * (1.0 + 1.2 * (1.0 - through.r)) : leap) * uStride * (i == 0 ? jitter : 1.0) + 0.0011 * t + 0.02;
      if (d > 0.0) dt = min(dt, max(veilNext - t, 0.02));
      // Shorter steps just before the ground: low flames are thin there.
      dt = min(dt, max((end - t) * 0.6, 0.03 * tall * uStride));
      if (g > 0.0 || d > 0.0) {
        float gas = g * 5.5 / tall;
        vec3 stop = 1.0 - exp(-(gas + d * holdsBack(veil.b)) * dt), c = glow(heat) * 1.25;
        if (d > 0.0) {
          float up = max(p.z - ground, 0.0) / uTallest;
          vec3 dark = smokeBody(veil.b) * (uSunLight * veil.a * clamp(1.5 * veilFine - 0.35, 0.05, 1.0) + uSkyLight * (0.45 + 0.35 * min(up, 1.0))) * uLightExposure / 1.45;
          dark += vec3(1.25, 0.15, 0.012) * uFlameHeat * exp(-max(side, 0.0) / 25.0 - 1.6 * up) * (0.12 + 1.5 * veilFine * veilFine) * (0.55 + 0.45 * uNight);
          c = mix(dark, c, gas / (gas + d));
        }
        float tau = tauAt(t);
        vec3 seen = exp(-tau * hold);
        light += through * seen * stop * c;
        hidden += through.g * stop.g * (1.0 - (1.0 - seen.g) / most);
        through *= 1.0 - stop;
        if (through.r * seen.r < 0.04) {
          through = vec3(0.0);
          break;
        }
      }
      jump = dt;
    }
    t += jump;
  }
  // Smoke behind flames shows only as far as the flames let it through.
  result = vec4(light + smoked.rgb * (1.0 - hidden), through.g * exp(-tauEnd));
}
`;

/** Puts the reduced picture over the full one: of the nearest pixels those at the same distance count, so that edges stay sharp. */
export const OVER_GLSL = /* glsl */ `
uniform sampler2D uVolume;
uniform vec2 uVolumeSize;
uniform vec2 uVolumeFull;
uniform bool uShadeOn;
uniform float uShadeSun;         // part of the daylight that comes straight from the sun
float volumeDist(vec2 uv) { float d; viewRay(uv, texelFetch(uDepth, ivec2(uv * uVolumeFull), 0).r, d); return d; }
vec3 volumeOver(vec3 c, vec2 uv, float dist) {
  vec2 at = uv * uVolumeSize - 0.5, base = floor(at), part = at - base;
  vec4 w, sum = vec4(0.0);
  float apart = 0.0;
  for (int i = 0; i < 4; i++) {
    vec2 o = vec2(float(i & 1), float(i >> 1)), w2 = mix(1.0 - part, part, o);
    float d = volumeDist((clamp(base + o, vec2(0.0), uVolumeSize - 1.0) + 0.5) / uVolumeSize), off = abs(d - dist) / min(d, dist);
    w[i] = (w2.x * w2.y + 0.001) / (0.02 + off);
    apart = max(apart, off);
  }
  if (apart < 0.15) {
    // One distance all around. In flames the walk starts at another place in each pixel: four soft looks 0.75 pixels away cancel that
    // pattern. Smoke has none, and there these looks would bring a pale line along a ridge.
    sum = textureLod(uVolume, uv, 0.0);
    float lit = smoothstep(0.03, 0.12, sum.r - sum.b);
    if (lit > 0.0) {
      vec2 px = 0.75 / uVolumeSize, py = vec2(px.x, -px.y);
      vec4 wide = 0.25 * (textureLod(uVolume, uv - px, 0.0) + textureLod(uVolume, uv + px, 0.0) + textureLod(uVolume, uv - py, 0.0) + textureLod(uVolume, uv + py, 0.0));
      // Where the two differ much there is a flame or an edge, not the pattern: that stays sharp.
      sum = mix(sum, wide, lit * (1.0 - smoothstep(0.08, 0.24, abs(wide.g - sum.g) + abs(wide.a - sum.a))));
    }
  } else {
    for (int i = 0; i < 4; i++) sum += w[i] * texelFetch(uVolume, ivec2(clamp(base + vec2(float(i & 1), float(i >> 1)), vec2(0.0), uVolumeSize - 1.0)), 0);
    sum /= w.x + w.y + w.z + w.w;
  }
  // One number says how much is held back; the picture behind gets the mean colour of smoke for it.
  vec3 x = c * pow(vec3(sum.a), vec3(0.88, 1.0, 1.18)) + sum.rgb;
#ifdef DEVELOPED
  return x;
#else
  vec3 soft = min(x, vec3(0.8)) + 0.2 * (1.0 - exp(-max(x - 0.8, 0.0) / 0.35));
  return mix(x, soft, clamp((1.0 - sum.a) * 8.0, 0.0, 1.0));
#endif
}
vec3 volumeShade(vec3 c, vec3 place, float dist) {
  if (!uShadeOn || uSmokeShade < 0.5) return c;
  vec2 uv = (place.xy - uSmokePlace.xy) / uSmokePlace.zw;
  if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) return c;
  float above;
  float sun = smokeRead(place + vec3(0.0, 0.0, 2.0), above).a;
  vec2 rim = min(uv, 1.0 - uv) * 12.0;
  sun = mix(1.0, sun, clamp(min(rim.x, rim.y), 0.0, 1.0));
  return c * mix(vec3(1.0), mix(vec3(0.62, 0.70, 0.86), vec3(1.0), sun) * mix(1.0 - uShadeSun, 1.0, sun), step(0.001, uShadeSun));
}
`;

