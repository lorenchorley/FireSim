/**
 * Light from the fire (G5) as shader text: how it is worked out for each place on the ground (once for a snapshot), and how the
 * ground and the trees use it. The light picture stands in for today's `uGlow`, with the same meaning of red: red squared times
 * `uGlowGain` is the light. Green, blue and alpha say where it comes from: east, north, up; shorter than 1 when it comes from many sides.
 */
import { TREE_FRAG, TREE_VERT } from '../../../../../src/render/treeShaders';
import { GROUND_READ } from '../fieldsGlsl';
import { VIEW_GLSL } from '../viewGlsl';
import { MOST_LAMPS } from './fireLamps';

export const LAMPS_FRAG = /* glsl */ `
${VIEW_GLSL}
${GROUND_READ}
uniform vec4 uLampA[${MOST_LAMPS}];   // one end of a piece of the front (m), flame height
uniform vec4 uLampB[${MOST_LAMPS}];   // the other end, area of flames per metre
uniform int uLampCount;
uniform vec4 uLightPlace;
uniform vec4 uMapSides;   // 1 where a side of the picture is the end of the map: west, south, east, north
in vec2 vUv;
out vec4 result;

/** 0 where the ground stands between the place and the lamp, 1 where the way is free. slack: metres of ground that do not count, because a
 * lamp is a straight piece for a front that bends, and can lie some metres inside the rock beside it. */
float flFree(vec3 from, vec3 to, float slack) {
  float dist = length(to.xy - from.xy), room = 1.0;
  if (dist < 25.0 + 2.0 * slack) return 1.0;
  for (int i = 1; i <= 9; i++) {
    float f = float(i) / 10.0;
    vec3 p = mix(from, to, f);
    room = min(room, (p.z + slack - groundAt(p.xy)) / (dist * min(f, 1.0 - f)));
  }
  return smoothstep(-0.05, 0.03, room);
}

void main() {
  vec2 p = uLightPlace.xy + vUv * uLightPlace.zw;
  vec3 eye = vec3(p, groundAt(p) + 4.0);
  float all = 0.0;
  vec3 way = vec3(0.0);
  for (int i = 0; i < ${MOST_LAMPS}; i++) {
    if (i >= uLampCount) break;
    vec4 A = uLampA[i], B = uLampB[i];
    vec3 a = A.xyz - eye, ab = B.xyz - A.xyz;
    float len = max(length(ab), 1.0);
    vec3 u = ab / len;
    // A straight line of light, added up exactly: t runs along it from the point that is nearest, h is the way to that point.
    float t0 = dot(a, u), t1 = t0 + len, soft = 0.35 * A.w;
    vec3 side = a - u * t0;
    float h2 = dot(side, side) + soft * soft + 9.0, h = sqrt(h2);
    float r0 = 1.0 / sqrt(t0 * t0 + h2), r1 = 1.0 / sqrt(t1 * t1 + h2);
    float light = B.w / h * (atan(t1 / h) - atan(t0 / h));
    if (light < 0.0005) continue;
    float seen = light < 0.004 ? 1.0 : flFree(eye, eye + side + u * clamp(0.0, t0 + 0.2 * len, t1 - 0.2 * len), min(3.0 + 0.12 * len, 25.0));
    all += light * seen;
    way += seen * B.w * (side / h2 * (t1 * r1 - t0 * r0) + u * (r0 - r1));
    // The lit smoke over the front gives a part of it back from above, also behind a ridge.
    all += light * 0.22;
    way.z += light * 0.14;
  }
  // The rim of the picture is dark where ground goes on beyond it, so that its edge is not seen; very near the flames the light stops growing.
  vec2 rim = min(vUv * uLightPlace.zw + 1.0e4 * uMapSides.xy, (1.0 - vUv) * uLightPlace.zw + 1.0e4 * uMapSides.zw);
  // An eye that is used to the dark sees weak light well: far from the flames the light is raised (decoration).
  float seenLight = 2.1 * pow(all, 0.85);
  // At most 1.2: with more, rock and ground beside a strong front are one flat yellow without a pattern.
  float kept = seenLight / pow(1.0 + pow(seenLight / 1.2, 3.0), 1.0 / 3.0) * smoothstep(0.0, 400.0, min(rim.x, rim.y));
  result = vec4(sqrt(kept), way / max(all, 1.0e-5));
}
`;

/** Goes from the light that is shown to the new one in about a second. The two may cover different places. */
export const LIGHT_MIX_FRAG = /* glsl */ `
precision highp float;
precision highp sampler2D;
uniform sampler2D uShown;
uniform sampler2D uNew;
uniform vec4 uShownPlace;
uniform vec4 uLightPlace;
uniform float uPart;
in vec2 vUv;
out vec4 result;
void main() {
  vec2 uv = (uLightPlace.xy + vUv * uLightPlace.zw - uShownPlace.xy) / uShownPlace.zw;
  vec4 old = any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0))) ? vec4(0.0) : textureLod(uShown, uv, 0.0);
  result = mix(old, textureLod(uNew, vUv, 0.0), uPart);
}
`;

const LIGHT_COLOUR = 'vec3(1.0, 0.40, 0.115)';

/** For the ground: functions, and the place in today's text where its light from the fire is known. */
export const GROUND_LIGHT = /* glsl */ `
uniform float uFireLit;    // G5
/** light: today's reading of the picture, squared, with its gain. n: the normal as it is drawn (east, up, south). */
vec3 flGround(vec3 today, vec3 n, vec4 t, vec2 p, float clock) {
  float strong = dot(today, vec3(1.0, 0.0, 0.0)), many = 1.0 - min(length(t.gba), 1.0);
  // Rough ground, with grass and stones on it, takes some light that only grazes the slope.
  float face = max(dot(n, vec3(t.g, t.a, -t.b)) + 0.28 + 0.45 * many, 0.0) / 1.28;
  // Slow and weak: less than one change in a second.
  float alive = 1.0 + 0.28 * (gbNoise(p / 85.0 + vec2(clock * 0.55, -clock * 0.35)) - 0.5);
  return ${LIGHT_COLOUR} * strong * face * 2.1 * alive;
}
`;
export const GROUND_LIT = 'vec3 col = base * (light + glowLight);';
export const GROUND_LIT_NEW = `if (uFireLit > 0.5 && uHasFire > 0.5) glowLight = flGround(glowLight, n, textureLod(uGlow, fsGridUv(p, uGlowXf), 0.0), p, uMove);\n  ${GROUND_LIT}`;

const VERT_HEAD = 'attribute vec3 aMat;';
const VERT_GLOW = 'if (uHasFire > 0.5) glow = texture(uGlow, (aInst.xy - uGlowXf.xy) / uGlowXf.zw).r;';
/** Today's picture also says how near the flames are: crowns thin out there, so that the fire shows through. Light that reaches far must not do this. */
const VERT_THIN = 'float flameNear = max(burning, smoothstep(0.03, 0.2, glow));';
const FRAG_HEAD = 'varying vec3 vN;';
const FRAG_GLOW = 'vec3 glow = vec3(1.0, 0.36, 0.09) * glowL * glowL * uGlowGain * 1.3;';

/** `add` put into `text` before or after `place`, which must be there exactly once. */
export function putBeside(text: string, place: string, add: (place: string) => string): string {
  if (text.split(place).length !== 2) throw new Error(`A shader of today has changed: "${place}" is not there once.`);
  return text.replace(place, () => add(place));
}

/** Today's trees with light that comes from one side: trunks and crowns are bright towards the fire and dark behind. */
export function litTreeText(): { vert: string; frag: string } {
  const head = putBeside(TREE_VERT, VERT_HEAD, (s) => `varying vec4 vFl;\nuniform float uMove;\nuniform sampler2D uFlNear;\nuniform vec4 uFlNearXf;\n${s}`);
  const vert = putBeside(
    putBeside(head, VERT_THIN, () => VERT_THIN.replace('glow)', 'uHasFire > 0.5 ? texture(uFlNear, (aInst.xy - uFlNearXf.xy) / uFlNearXf.zw).r : 0.0)')),
    VERT_GLOW,
    (s) => `${s}
  vFl = vec4(0.0, 0.0, 0.0, 1.0);
  if (uHasFire > 0.5) {
    vec4 flT = textureLod(uGlow, (aInst.xy - uGlowXf.xy) / uGlowXf.zw, 0.0);
    vFl = vec4(flT.g, flT.a, -flT.b, 1.0 + 0.28 * (fsNoise(aInst.xy / 85.0 + vec2(uMove * 0.55, -uMove * 0.35)) - 0.5));
  }`,
  );
  const frag = putBeside(
    putBeside(TREE_FRAG, FRAG_HEAD, (s) => `varying vec4 vFl;\nuniform float uFireLit;\n${s}`),
    FRAG_GLOW,
    (s) => `${s}
  if (uFireLit > 0.5) {
    float flMany = 1.0 - min(length(vFl.xyz), 1.0), flTo = dot(n, vFl.xyz), flSoft = foliage ? 0.30 : 0.08;
    // Leaves let some light through from behind.
    float flFace = max((flTo + flSoft) / (1.0 + flSoft), 0.0) + 0.35 * flMany + trans * 0.45 * max(-flTo, 0.0);
    glow = ${LIGHT_COLOUR} * glowL * glowL * uGlowGain * 2.1 * flFace * vFl.w;
  }`,
  );
  return { vert, frag };
}
