/**
 * The ways to draw smoke, one GLSL text each: G9 [smoke with volume], H10 [real smoke, light version], G8 [soft smoke column].
 * `smoke()` in marchGlsl.ts reads from the simulation where there is smoke, how much, how still its air is and its colour. A style
 * only gives the height of the billows there (`billows`, 0 to 1), which takes smoke away and never adds any (smokeThick), and how
 * much smoke shades the place from the side of the sun (`shadeFrom`).
 */
import type { LookId } from '../looks';

export type SmokeStyle = Extract<LookId, 'g9' | 'h10' | 'g8'>;

/** What a style costs: its part of the steps of a level of detail (never fewer than `least`), and the side of its picture as a part of that of G9. */
export const SMOKE_WORK: Readonly<Record<SmokeStyle, { readonly steps: number; readonly least: number; readonly side: number }>> = {
  g9: { steps: 1, least: 1, side: 1 },
  h10: { steps: 0.6, least: 14, side: 0.8 },
  g8: { steps: 0.7, least: 14, side: 0.9 },
};

export interface SmokeShape {
  /** float billows(vec3 p, vec3 q, float t, float still, float left): p the place, q the place moved with the drift of the billows. */
  readonly billows: string;
  /** float shadeFrom(vec3 p, float t, float d): after smoke(); d is the thickness at p itself. */
  readonly shadeFrom: string;
}

const LAID = /* glsl */ `textureLod(uNoise, vec3((p.xy - uDrift.xy * 0.5) / 1900.0, p.z / 520.0), 0.0).g`;

export const SMOKE_SHAPE: Readonly<Record<SmokeStyle, SmokeShape>> = {
  g9: {
    billows: /* glsl */ `
float billows(vec3 p, vec3 q, float t, float still, float left) {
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
  return n;
}
`,
    // Billows shade each other: a second look a little nearer to the sun.
    shadeFrom: /* glsl */ `
float shadeFrom(vec3 p, float t, float d) { vec4 s2; float a2; return smoke(p + uToSun * 85.0, t + 1.0e4, s2, a2); }
`,
  },
  // Two sizes of billows, and for the shade only the large ones are read again: the simulated smoke 85 m away is taken to be the same.
  h10: {
    billows: /* glsl */ `
vec4 billow;                     // of the last place: height of the billows, of the large ones, amount of smoke, how still
vec3 billowAt;
float billows(vec3 p, vec3 q, float t, float still, float left) {
  float large = textureLod(uNoise, q / 1150.0, 0.0).g, n = large * 0.62 + textureLod(uNoise, (q - uDrift * 0.35).yzx / 290.0, 0.0).g * 0.38;
  if (still > 0.02) n = mix(n, ${LAID}, still);
  billow = vec4(n, large, 0.0, still);
  billowAt = q;
  return n;
}
`,
    shadeFrom: /* glsl */ `
float shadeFrom(vec3 p, float t, float d) {
  float toSun = textureLod(uNoise, (billowAt + uToSun * 85.0) / 1150.0, 0.0).g;
  return smokeThick(billow.z, clamp(billow.x + 1.3 * (toSun - billow.y) * (1.0 - billow.w), 0.0, 1.0), billow.w);
}
`,
  },
  // Round puffs in two sizes, each with a lit and a dark side from its own roundness: no reading towards the sun.
  g8: {
    billows: /* glsl */ `
vec4 puff;                       // of the last place: the way out of the puff, and how deep inside it
vec3 puffDice(vec3 c) { c = fract(c * vec3(0.1031, 0.1030, 0.0973)); c += dot(c, c.yxz + 33.33); return fract((c.xxy + c.yxx) * c.zyx); }
void puffs(vec3 c, float part) {
  // Puffs in the corners and in the middle of each box: every place lies in one of them, or between two.
  for (int i = 0; i < 2; i++) {
    vec3 x = c + 0.5 * float(i), cell = floor(x), r = puffDice(cell + 31.0 * float(i)), off = x - cell - 0.5 - 0.16 * (r - 0.5);
    float size = 0.50 + 0.10 * r.x, deep = part * (1.0 - dot(off, off) / (size * size));
    if (deep > puff.w) puff = vec4(off / size, deep);
  }
}
float billows(vec3 p, vec3 q, float t, float still, float left) {
  // A slow bend, so that no row of puffs shows.
  vec3 bent = q + 90.0 * (textureLod(uNoise, q / 2300.0, 0.0).bar - 0.5);
  puff = vec4(0.0);
  puffs(bent / 260.0, 1.0);
  puffs(bent.yzx / 115.0, 0.62);
  puff.xyz = puff.w > 0.0 ? puff.xyz : vec3(0.0);
  // Not quite round: a puff of smoke has a rough edge.
  float n = clamp(pow(max(puff.w, 0.0), 0.75) + 0.55 * (textureLod(uNoise, (q - uDrift * 0.35).yzx / 290.0, 0.0).g - 0.5), 0.0, 1.0);
  return still > 0.02 ? mix(n, ${LAID}, still) : n;
}
`,
    shadeFrom: /* glsl */ `
float shadeFrom(vec3 p, float t, float d) { return d * clamp(1.1 - 2.4 * dot(puff.xyz, uToSun), 0.0, 3.2); }
`,
  },
};
