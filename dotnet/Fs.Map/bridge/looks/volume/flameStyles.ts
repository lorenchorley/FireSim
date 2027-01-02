/**
 * The ways to draw a flame, one GLSL text each: G4 [flames with volume], H5 [real flames, light version], G3 [layered flames],
 * G2 [painted flames]. `flame()` in marchGlsl.ts has said from the simulation where there is fire, how high it may be, how far it
 * leans and since when it burns (Fire). A style only fills that room: it gets the same Fire, uses the same `topOf`, and returns how
 * much burning gas is at the place. It never draws above the height where the flames with volume end (1.5 x top).
 */
import type { LookId } from '../looks';

export type FlameStyle = Extract<LookId, 'g4' | 'h5' | 'g3' | 'g2'>;

/** What a style costs: its part of the steps of a level of detail, and the side of its picture as a part of that of G4. */
export const FLAME_WORK: Readonly<Record<FlameStyle, { readonly steps: number; readonly side: number }>> = {
  g4: { steps: 1, side: 1 },
  h5: { steps: 0.5, side: 0.75 },
  g3: { steps: 0.7, side: 0.9 },
  g2: { steps: 0.8, side: 0.9 },
};

/** The style that is chosen, or null: today's flames. */
export const flameStyleOf = (on: ReadonlySet<LookId>): FlameStyle | null => (Object.keys(FLAME_WORK) as FlameStyle[]).find((id) => on.has(id)) ?? null;

/** Before the style: what it gets, and the height rule that all share. */
export const FIRE = /* glsl */ `
/** One place in the fire: everything but "q" and "h" comes from the simulation. */
struct Fire {
  vec2 q;        // the foot of the flame that leans to this place
  float h;       // metres over the ground
  float tall;    // height of the flames here, as it is drawn
  float far;     // 0: drawn as high as simulated, towards 1: drawn higher, to be seen from far away
  float here;    // 0 outside the burning cells, 1 inside
  float edge;    // 0 at the edge of the burning cells, 1 inside
  float since;   // seconds since the fire came
  float high;    // how long the high flames of the front stand (s)
  float lead;    // 1 in the front, 0 behind it
  float crowns;  // H1
  float hot;     // 0 to 1, from the intensity
};
/** Towards a side of the fire that does not move now, tongues get lower and tear apart: no straight wall there. "broad" is a slow noise. */
float rimOf(Fire f, float broad) { return mix(smoothstep(0.05, 0.75, f.edge + 1.6 * (broad - 0.5)), 1.0, 0.8 * f.far); }
/** How high flames reach here: the simulated height in the front, low ones here and there behind it. */
float topOf(Fire f, float broad, float rim) {
  float spots = smoothstep(0.50, 0.62, broad);
  return f.tall * mix(0.30 * spots, 1.0 + f.crowns * clamp(1.6 * (broad - 0.55), -0.35, 0.25), f.lead) * mix(0.25, 1.0, rim);
}
/** The size of the tongues, as a power of 2. They grow with the flame, but slower than it: a very high flame has many of them. */
float tongues(Fire f) { return log2(4.6 * sqrt(f.tall)); }
/** One size of folds where possible, two only in the narrow band where the size changes: half the work of G4. */
vec2 foldsOnce(vec2 q, Fire f) {
  float k = tongues(f), k0 = floor(k), part = smoothstep(0.35, 0.65, k - k0), lift = f.h / f.tall;
  vec2 n = part < 1.0 ? folds(q, f.h, k0, lift) : vec2(0.0);
  return part > 0.0 ? mix(n, folds(q, f.h, k0 + 1.0, lift), part) : n;
}
`;

/** G4, and H5 with fewer readings. */
const volume = (read: string): string => /* glsl */ `
float shape(Fire f, out float heat, inout float tall, out float leap) {
  heat = 0.0;
  vec2 n = ${read};
  float rim = rimOf(f, n.y), top = topOf(f, n.y, rim);
  leap = clamp((f.h - 1.5 * top) * 0.5, 0.05 * tall, 0.12 * tall);
  tall = max(top, 0.25 * tall);
  if (f.h > 1.5 * top) return 0.0;
  float u = f.h / max(top, 0.05);
  float fold = 1.0 - abs(2.0 * n.x - 1.0) * 3.2, torn = 2.2 * (0.5 - n.y);
  fold = mix(fold, max(fold, 0.6), 0.7 * f.far);
  float room = 1.0 - smoothstep(0.15, 1.15, u + torn - 0.8 * f.far * max(torn, 0.0)) * 1.7 - (1.0 - f.here) * 1.2 - (1.0 - rim) * 0.7 + f.crowns * f.lead * 0.5 * (1.0 - smoothstep(0.55, 0.95, u));
  float g = clamp(fold + room * 0.7 - 0.70 + 0.25 * f.lead * (1.0 - smoothstep(0.0, 0.3, u)), 0.0, 1.0);
  heat = clamp(0.36 + 0.66 * g + 0.30 * (1.0 - u) * (1.0 - u) - 0.16 * u, 0.0, 1.15) * (0.86 + 0.14 * f.hot) * (0.84 + 0.16 * f.lead);
  return g;
}
`;

/**
 * G3: thin sheets of flame that follow the line of the front, one behind the other. A sheet stands where the fire came at one moment,
 * so the sheets go on with the front. What a step sees of them is worked out from where the step begins and ends: no sheet is missed.
 */
const LAYERED = /* glsl */ `
const float SHEETS = 3.6;        // sheets in the depth of the front
float sheetWas = -1.0;           // place between the sheets at the step before
/** How many sheets lie before s, each with soft sides. */
float sheetsTo(float s) { return floor(s) + smoothstep(0.24, 0.76, fract(s)); }
float shape(Fire f, out float heat, inout float tall, out float leap) {
  heat = 0.0;
  // A slow bend: else the sheets show from above as even rings around the place where the fire began.
  float bend = textureLod(uNoise, vec3(f.q / (9.0 * exp2(floor(tongues(f)))), 0.3), 0.0).r - 0.5;
  float s = max(SHEETS * f.since / f.high + 2.2 * bend, 0.0), wide = sheetWas < 0.0 ? 0.3 : clamp(abs(s - sheetWas), 0.12, 2.0);
  sheetWas = s;
  float id = floor(s), own = fract(sin(id * 12.9898 + 4.1) * 43758.5453);
  // Each sheet has tongues of its own.
  vec2 n = foldsOnce(f.q + vec2(37.0, 61.0) * id, f);
  float rim = rimOf(f, n.y), top = topOf(f, n.y, rim);
  leap = clamp((f.h - 1.5 * top) * 0.5, 0.05 * tall, 0.12 * tall);
  tall = max(top, 0.25 * tall);
  // Tongues: their tips stand between a third of the height and all of it, and a little above.
  float tip = top * mix(0.34 + 1.35 * clamp(1.5 * n.x - 0.25, 0.0, 1.0) * mix(0.75, 1.0, own), 1.0, 0.6 * f.far);
  if (f.h > min(tip, 1.5 * top)) return 0.0;
  float u = f.h / max(tip, 0.05);
  float sheets = (sheetsTo(s + 0.5 * wide) - sheetsTo(s - 0.5 * wide)) / wide;
  // Some fire is left between two sheets; from far away they are one band.
  sheets = max(sheets, mix(0.22, 0.7, f.far));
  float body = (1.0 - smoothstep(0.55, 1.0, u)) * (0.55 + 0.45 * smoothstep(0.25, 0.7, n.x)) * f.here * mix(0.3, 1.0, rim);
  heat = clamp(1.02 - 0.62 * u + 0.5 * (n.x - 0.5), 0.15, 1.1) * (0.86 + 0.14 * f.hot) * (0.80 + 0.20 * f.lead);
  return 1.25 * body * sheets;
}
`;

/**
 * G2: brush strokes that rise. Each stroke is one long dab with one of a few warm colours, drawn out the way the flame rises, with the
 * marks of the bristles in it. A stroke is there as a whole or not at all, by the height of its middle: so the tips are strokes too.
 */
const PAINTED = /* glsl */ `
vec3 dice(vec3 c) { c = fract(c * vec3(0.1031, 0.1030, 0.0973)); c += dot(c, c.yxz + 33.33); return fract((c.xxy + c.yxx) * c.zyx); }
/** One set of strokes: how much paint, and its warmth. */
vec2 strokes(vec2 q, Fire f, float size, float turn, float top, float broad) {
  float rise = uClock * 1.9 * sqrt(size), along = 5.5 * size;
  vec3 c = vec3(mat2(cos(turn), sin(turn), -sin(turn), cos(turn)) * q / size + 7.0 * turn, (f.h - rise) / along + turn);
  // Neighbours do not begin at the same height.
  c.z += dot(floor(c.xy), vec2(0.37, 0.61));
  vec3 cell = floor(c), r = dice(cell), at = c - cell - 0.5 - 0.22 * (r - 0.5);
  float middle = (f.h - at.z * along) / max(top, 0.05);
  // Round across, with a blunt start and a thin end.
  float across = length(at.xy) / (0.47 - 0.20 * max(at.z, 0.0) * 2.0);
  float paint = (1.0 - smoothstep(0.72, 0.98, across)) * (1.0 - smoothstep(0.36, 0.48, abs(at.z)));
  paint *= 1.0 - smoothstep(0.80, 0.92, middle + 0.55 * (r.x - 0.5) + 1.3 * (0.5 - broad) * (1.0 - f.far));
  // Four warm colours: deep red, orange, warm yellow, pale yellow.
  float warm = clamp(1.05 - 0.85 * max(middle, 0.0) + 0.55 * (r.y - 0.5), 0.0, 0.999);
  float bristles = textureLod(uNoise, vec3(c.xy * 0.085 + r.xy, c.z * 0.02), 0.0).r - 0.5;
  return vec2(paint * (0.85 + 1.2 * bristles), 0.30 + 0.245 * floor(warm * 4.0) + 0.28 * bristles);
}
float shape(Fire f, out float heat, inout float tall, out float leap) {
  heat = 0.0;
  vec4 slow = textureLod(uNoise, vec3(f.q / (3.0 * exp2(floor(tongues(f)))), uClock * 0.05), 0.0);
  float rim = rimOf(f, slow.r), top = topOf(f, slow.r, rim);
  leap = clamp((f.h - 1.5 * top) * 0.5, 0.05 * tall, 0.12 * tall);
  // The size goes in steps of 2; the slow noise moves the place of a step, so that it makes no line in the picture.
  float size = exp2(floor(log2(0.16 * tall) + 0.5 + 0.9 * (slow.b - 0.5)));
  tall = max(top, 0.25 * tall);
  if (f.h > 1.45 * top) return 0.0;
  vec2 q = f.q + (slow.ba - 0.5) * 1.6 * size;
  vec2 a = strokes(q, f, size, 0.35, top, slow.r), b = strokes(q, f, size, 1.9, top, slow.r);
  float g = max(a.x, b.x);
  heat = clamp(a.x > b.x ? a.y : b.y, 0.0, 1.1) * (0.86 + 0.14 * f.hot) * (0.84 + 0.16 * f.lead);
  return 2.6 * mix(g, max(g, 0.5), 0.7 * f.far) * f.here * mix(0.3, 1.0, rim);
}
`;

export const FLAME_SHAPE: Readonly<Record<FlameStyle, string>> = {
  g4: volume('mix(folds(f.q, f.h, floor(tongues(f)), f.h / f.tall), folds(f.q, f.h, floor(tongues(f)) + 1.0, f.h / f.tall), fract(tongues(f)))'),
  h5: volume('foldsOnce(f.q, f)'),
  g3: LAYERED,
  g2: PAINTED,
};
