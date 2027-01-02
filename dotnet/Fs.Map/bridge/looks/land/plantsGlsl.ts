/**
 * Shader text of the plants (G15): where a plant stands and what the simulated fire has done to it, then wood, leaves and bark that
 * are green, burning, brown or black. No pattern of dots: leaves go one after the other, at the edge of the fire that eats them.
 */
import { FOG, NOISE, TONEMAP } from '../../../../../src/render/glsl';
import { LEAF_TILES } from '../../../../../src/render/treeTextures';
import { ROOM_SHADER } from './plantPlan';
import { WIND_BEND, WIND_READ } from './plantWind';
import { SHEET_SIDE, SpeciesTile } from './species/leafSheet';

/** Width of the pictures that hold the plants. */
export const STORE_WIDTH = 256;

/** The far pictures of all species are drawn together: the number of the species times this is added to the number of the plant. */
export const SPECIES_STEP = 65536;
/** Pixels of one tile of the leaf sheet of the species, and of the whole sheet. */
export const LEAF_TILE = 256;
const SPECIES_SHEET_PX = LEAF_TILE * SHEET_SIDE;

/** How long things last at one plant (s of the simulation). Decoration; the start is the simulated arrival. */
export const TIMES = /* glsl */ `
const float CLIMB = 14.0;        // the fire goes up the bark
const float CROWN = 75.0;        // a crown burns out
const float GLOW = 420.0;        // the wood still glows here and there
`;

export const PLANT_READ = /* glsl */ `
uniform highp sampler2D uPlantPlace;   // east, north, ground, height
uniform highp sampler2D uPlantShape;   // width, two numbers of chance, kind
uniform highp sampler2D uPlantColour;  // colour of the leaves, bark class
uniform highp sampler2D uPlantFacts;   // cover, years since the last fire, slope east, slope north
uniform highp sampler2D uPlantFire;    // arrival, flame height, crown (1 green, 2 brown, 3 gone), height of dead leaves
ivec2 plantAt(float i) { int n = int(i + 0.5); return ivec2(n % ${STORE_WIDTH}, n / ${STORE_WIDTH}); }
`;

/** What the fire has done to a plant, from the four values of plantFire.ts. */
export const PLANT_STATE = /* glsl */ `
${TIMES}
struct Burn {
  float age;      // seconds since the fire came; negative before
  float crown;    // 1: the flames were as tall as the trees, the leaves burn away
  float charred;  // metres of the trunk that are black in the end
  float scorch;   // the leaves turn brown up to this part of the height
};
Burn burnOf(vec4 fire, float H, float low, float time) {
  Burn b;
  b.age = fire.x < 1.0e8 ? time - fire.x : -1.0e6;
  b.crown = step(2.5, fire.z);
  // The bark is black as high as the flames were.
  b.charred = b.crown > 0.5 ? H * 1.2 : clamp(fire.y, 0.6, H);
  // Brown to the top or nearly: more heat than needed reaches higher.
  b.scorch = fire.z > 1.5 ? clamp(0.62 + 0.5 * fire.w / H, 0.8, 1.3) : clamp(fire.w / H, 0.0, 0.75);
  if (low > 0.5) { b.crown = 1.0; b.charred = H * 1.2; }   // a shrub that the fire reaches burns whole, as today
  return b;
}
`;

const VIEW_UNIFORMS = /* glsl */ `
uniform float uVex;
uniform float uTime;
uniform float uClock;
uniform float uPxPerRad;
uniform float uNearFade;
uniform vec2 uTopFade;
uniform sampler2D uGlow;
uniform vec4 uGlowXf;
uniform float uHasFire;
uniform float uSway;
uniform vec2 uWindDir;
uniform vec3 uSwayAmp;
`;

/** Whole plants that are left out: outside the picture, in front of the eye, or in the way of a map seen from above. They go one by one. */
const LEFT_OUT = /* glsl */ `
${WIND_READ}
${WIND_BEND}
float shown(vec3 base, float H, float W, vec3 toCam, float dist, float chance) {
  vec4 cv = viewMatrix * vec4(base + vec3(0.0, 0.5 * H, 0.0), 1.0);
  float depth = -cv.z, rad = float(${ROOM_SHADER[0]}) * max(H, W);
  if (depth < -rad || abs(cv.x) > depth / projectionMatrix[0][0] + rad * float(${ROOM_SHADER[1]}) || abs(cv.y) > depth / projectionMatrix[1][1] + rad * float(${ROOM_SHADER[1]})) return 0.0;
  float down = max(clamp(toCam.y / max(dist, 1e-3), -1.0, 1.0), viewMatrix[1][2]);
  float all = 1.0 - smoothstep(uTopFade.x, uTopFade.y, down);
  float nearR = uNearFade * clamp(H / 15.0, 0.2, 1.0);
#ifdef UNDERGROWTH
  nearR = min(nearR, 1.5);   // it is never in the way of the eye
#endif
  if (nearR > 0.0) all = min(all, smoothstep(0.45 * nearR, nearR, dist));
  return smoothstep(0.0, 0.12, all * 1.12 - chance);
}
/** With H18 the wind of the place of the plant; without it that of today: one wind for the whole map. */
vec3 leanOf(vec3 base, float h01, float H, vec2 chance, float sail) {
  if (uSway < 0.5) return vec3(0.0);
  if (uWindOn > 0.5) return windBend(vec2(base.x, -base.z), h01, H, chance, sail);
  float gust = uSwayAmp.y + uSwayAmp.z > 0.0 ? 0.65 + 0.35 * sin(uClock * 0.41 + base.x * 0.013 + base.z * 0.011) : 0.825;
  float swing = sin(uClock * (0.75 + 0.4 * chance.y) + chance.x * 40.0 + base.x * 0.02);
  vec2 d = uWindDir * (uSwayAmp.x * gust + uSwayAmp.y * swing * gust) * pow(clamp(h01, 0.0, 1.0), 1.7) * H;
  return vec3(d.x, 0.0, d.y);
}
`;

/** Regrowth after a fire of the years before, as today (data of the fuel map). */
const YEARS = /* glsl */ `
float yearsOf(float x) { return x > 0.998 ? 99.0 : x * 255.0 / 8.0; }
`;

export const PLANT_VERT = /* glsl */ `
${PLANT_READ}
${PLANT_STATE}
${VIEW_UNIFORMS}
${LEFT_OUT}
${YEARS}
uniform vec3 uBarkCol[3];
uniform float uLow;              // 1: shrub or grass
attribute vec4 aMat;             // part, light, order or thinness, clump
attribute float aPlant;
varying vec3 vN;
varying vec2 vUv;
varying vec4 vMat;               // part, light, order, height in the plant 0 to 1
varying vec3 vTint;
varying vec3 vBark;
varying vec4 vBurn;              // age, crown fire, metres that get black, scorch
varying vec4 vMore;              // metres above the foot, distance, glow of the fire around, bark class
varying vec3 vPlace;             // metres in the plant, for the pattern of the bark
varying vec3 vView;
varying vec4 vYears;             // black of an old fire, shoots on it, height of the plant, chance

float chanceOf(float a, float b) { return fract(sin(a * 127.1 + b * 311.7) * 43758.5453); }

void main() {
  ivec2 id = plantAt(aPlant);
  vec4 place = texelFetch(uPlantPlace, id, 0), shape = texelFetch(uPlantShape, id, 0);
  float H = place.w, W = shape.x;
  vec2 chance = shape.yz;
  vec3 base = vec3(place.x, place.z * uVex, -place.y), toCam = cameraPosition - base;
  float dist = length(toCam);
  float all = shown(base, H, W, toCam, dist, chance.y);
#ifdef UNDERGROWTH
  // Small plants end one by one before the net of points that they stand on ends (undergrowth.ts). Fewer stand farther away: those are wider.
  all *= 1.0 - smoothstep(0.75, 1.0, dist / max(texelFetch(uPlantFacts, id, 0).z * 510.0 - 3.0, 1.0) + 0.25 * chance.y);
  W *= 1.0 + 2.0 * smoothstep(12.0, 75.0, dist);
#endif
  if (all <= 0.0) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  vec4 colour = texelFetch(uPlantColour, id, 0), facts = texelFetch(uPlantFacts, id, 0);
  Burn b = burnOf(texelFetch(uPlantFire, id, 0), H, uLow, uTime);
  float years = yearsOf(facts.y), part = aMat.x;
  bool leaves = part > 0.5;

  vec3 lp = position;
  float full = years > 9.0 ? 1.0 : mix(0.45, 1.0, smoothstep(0.3, 5.5, years));
#ifdef SPECIES
  // The leaves of a species hang on its twigs: none is moved, and only a young crown has fewer.
  if (leaves && part < 1.5 && chanceOf(aMat.w * 1.7, chance.y * 91.7) > full) lp = vec3(0.0, 0.5, 0.0);
#else
  if (leaves && part < 1.5) {
    // Each tree is a little different: its clumps are moved and some are left out.
    vec3 j = vec3(chanceOf(aMat.w, chance.y * 17.0), chanceOf(aMat.w + 3.0, chance.y * 29.0), chanceOf(aMat.w + 7.0, chance.x * 41.0)) - 0.5;
    lp += j * vec3(0.07, 0.03, 0.07) * (1.0 - uLow);
    if (aMat.w > 5.5 && chanceOf(aMat.w * 1.7, chance.y * 91.7) > full - 0.16) lp = vec3(0.0, 0.5, 0.0);
    if (uLow < 0.5 && chanceOf(aMat.z * 31.0, chance.y * 53.0) > 0.86) lp = vec3(0.0, 0.5, 0.0);   // gaps for the sky
  }
#endif
  // Twigs and leaves shrink away when they have burnt.
  if (part < 0.5 && aMat.z > 0.9 && b.crown > 0.5 && b.age > CROWN * (0.6 + chanceOf(floor(position.x * 40.0), floor(position.z * 40.0)))) lp = vec3(0.0, 0.5, 0.0);
  if (uLow > 0.5 && b.age > 0.0) lp.y *= mix(1.0, 0.62, smoothstep(10.0, 90.0, b.age));   // what is left of a shrub: short black sticks
  lp.x += (chance.y - 0.5) * 0.12 * lp.y * lp.y;
  lp.z += (chanceOf(chance.x, 5.0) - 0.5) * 0.09 * lp.y * lp.y;

  float a = chance.x * 6.2831853, cs = cos(a), sn = sin(a);
  vec3 sp = vec3(lp.x * W, lp.y * H, lp.z * W) * all, n = normal;
  sp = vec3(cs * sp.x - sn * sp.z, sp.y, sn * sp.x + cs * sp.z);
  n = normalize(vec3(n.x / W, n.y / H, n.z / W) * min(W, H));
  n = vec3(cs * n.x - sn * n.z, n.y, sn * n.x + cs * n.z);
  if (part < 0.5) sp.y -= 0.5 * (1.0 - smoothstep(0.0, 0.03, lp.y));                          // roots: no gap where the ground dips
  float sail = sailOf(b.age, b.crown, uLow, b.scorch);
  sp += leanOf(base, lp.y, H, chance, sail);
  if (leaves && uSway > 0.5) {
    float f = uSwayAmp.z * W * 0.8, clock = uClock;
    if (uWindOn > 0.5) { f = uWindMoves * 0.04 * windPull(1.6 * length(windAt(place.xy))) * (0.4 + gustAt(place.xy)) * W * sail; clock = uWindClock; }
    sp += vec3(sin(clock * 3.3 + position.x * 21.0 + chance.x * 9.0), 0.4 * sin(clock * 2.3 + position.y * 17.0), sin(clock * 2.9 + position.z * 19.0 + chance.y * 7.0)) * f;
  }
  vec3 world = base + sp;
  vN = n;
  vUv = uv;
  vMat = vec4(part, aMat.y, aMat.z, clamp(position.y, 0.0, 1.0));
  vec3 tint = pow(colour.rgb, vec3(2.2));
  float young = 1.0 - smoothstep(0.4, 5.0, years);
  vTint = mix(tint, uLow > 0.5 ? vec3(0.07, 0.17, 0.04) : vec3(0.11, 0.3, 0.05), (uLow > 0.5 ? 0.55 : 0.4) * young);
  vTint *= 0.8 + 0.4 * chanceOf(aMat.w, chance.x * 13.0);
  int bark = int(colour.a * 255.0 + 0.5);
#ifdef SPECIES
  // For a species its bark is in the uniforms: here the tile of the leaf sheet and a number of the clump.
  vBark = vec3(floor(uv.x * ${SHEET_SIDE}.0) + ${SHEET_SIDE}.0 * floor(uv.y * ${SHEET_SIDE}.0), chanceOf(aMat.w, chance.x * 5.0), 0.0);
#else
  vBark = uBarkCol[clamp(bark, 0, 2)];
#endif
  vBurn = vec4(b.age - 6.0 * chance.y, b.crown, b.charred, b.scorch);
  float glow = uHasFire > 0.5 ? texture2D(uGlow, (place.xy - uGlowXf.xy) / uGlowXf.zw).r : 0.0;
  vMore = vec4(max(sp.y, 0.0), dist, glow, float(bark));
  vPlace = sp + vec3(chance.x * 31.0, 0.0, chance.y * 17.0);
  vView = normalize(cameraPosition - world);
  vYears = vec4(uLow > 0.5 ? 0.0 : 1.05 * (1.0 - smoothstep(1.5, 8.0, years)), smoothstep(0.25, 1.0, years) * (1.0 - smoothstep(3.0, 6.5, years)), H, chance.x);
  gl_Position = projectionMatrix * viewMatrix * vec4(world, 1.0);
}
`;

/** Light on a plant and the way to the screen: as src/render/treeShaders.ts, so that the plants fit today's ground. The light of the fire has an upper limit: at night whole forests would shine like flames. */
const LIT = /* glsl */ `
uniform vec3 uSunDir; uniform vec3 uSunColour; uniform float uSunI;
uniform vec3 uSkyAmb; uniform vec3 uGroundAmb; uniform float uAmbI; uniform float uGlowGain;
uniform float uMapNight;
vec3 lit(vec3 albedo, vec3 n, vec3 view, float open, float wrap, float through, float glow) {
  float ndl = clamp((dot(n, uSunDir) + wrap) / (1.0 + wrap), 0.0, 1.0);
  vec3 sun = uSunColour * uSunI;
  vec3 below = uGroundAmb + (through > 0.0 ? 0.5 : 0.0) * uSkyAmb;
  vec3 sky = mix(below, uSkyAmb, 0.5 + 0.5 * n.y) * uAmbI;
  float back = pow(clamp(dot(-view, uSunDir), 0.0, 1.0), 4.0) * through;
  vec3 c = albedo * (sun * ndl * 0.85 * (0.35 + 0.65 * open) + sky * 0.85 * open + vec3(1.0, 0.36, 0.09) * min(glow * glow * uGlowGain * 1.3, 1.8) * (0.4 + 0.6 * open) + sun * back * vec3(0.5, 0.75, 0.2) * 0.35) / LIGHT_REF;
  return c + albedo * uMapNight * 0.05 * vec3(0.32, 0.45, 0.75) * (0.5 + 0.5 * open);
}
`;

/** Leaves on fire: 0 still there, 1 gone, with a glowing edge between. "order" says when a leaf goes. */
const EATEN = /* glsl */ `
float eaten(vec4 burn, float order) { return burn.x <= 0.0 ? -1.0 : (burn.x - CLIMB * 0.6 - order * CROWN * 0.62) / (CROWN * 0.30); }
// Dead leaves are not all alike: red brown, straw, grey brown; some trees have lost a part of them. "tree" is a number of the tree.
vec3 brownOf(vec3 green, float tree) {
  float a = fract(tree * 17.3), b = fract(tree * 41.7);
  vec3 c = mix(mix(vec3(0.150, 0.066, 0.026), vec3(0.185, 0.118, 0.050), smoothstep(0.35, 0.8, a)), vec3(0.092, 0.068, 0.046), smoothstep(0.7, 1.0, b));
  return c * (0.50 + 0.95 * fract(tree * 7.9)) * (0.5 + 3.2 * dot(green, vec3(0.3, 0.59, 0.11)));
}
float lostOf(vec4 burn, float tree) { return burn.x > 0.0 && burn.y < 0.5 && burn.w > 0.76 ? 0.45 * fract(tree * 5.3) * smoothstep(60.0, 400.0, burn.x) : 0.0; }
vec3 leafColour(vec3 green, vec4 burn, float order, float up01, float grain, float tree, out float fire) {
  fire = 0.0;
  if (burn.x <= 0.0) return green;
  vec3 brown = brownOf(green, tree);
  if (burn.y > 0.5) {
    // It dries, burns and falls: the fire goes through the crown.
    float e = eaten(burn, order);
    fire = smoothstep(-0.35, 0.25, e + 0.4 * (grain - 0.5));
    return mix(green, brown * 0.7, smoothstep(-1.1, -0.2, e)) * (1.0 - 0.75 * fire);
  }
  // Heat without flames in the crown: brown from below.
  float heat = smoothstep(8.0, 60.0, burn.x);
  return mix(green, brown, heat * (1.0 - smoothstep(burn.w - 0.12, burn.w + 0.10, up01 + 0.16 * (grain - 0.5))));
}
`;

/**
 * Bark and leaves of a species, from species/speciesGlsl.ts with the light and the fire of this look. Three readings for the bark, all
 * outside loops. Colours are linear.
 */
const SPECIES_PARTS = /* glsl */ `
#ifdef SPECIES
uniform highp sampler2DArray uBark;
uniform vec2 uLayer;             // pictures of the rough and of the smooth bark
uniform vec4 uRough;             // rough up to this height, and on wood of at most this thinness; relief of rough and of smooth bark (m)
uniform vec2 uMarks;
uniform vec3 uRoughA, uRoughB, uSmoothA, uSmoothB, uMark, uTop, uUnder, uNew, uFlower, uFlowerB, uDead;
vec3 speciesBark(inout vec3 n, vec3 view, float high01, float thin, float dist) {
  float slow = texture(uBark, vec3(vUv * vec2(1.0, 0.5), uLayer.x)).a;
  // The rough bark ends in long torn tongues, not in a ring.
  float torn = texture(uBark, vec3(vUv * vec2(2.0, 0.11), uLayer.x)).g;
  float edge = uRough.x + ((slow - 0.5) * min(0.09, uRough.x * 0.6) + (torn - 0.5) * min(0.07, uRough.x * 0.6));
  float rough = (1.0 - smoothstep(edge - 0.012, edge + 0.012, high01)) * step(thin + (slow - 0.5) * 0.12 * step(0.01, thin), uRough.y);
  vec4 t = texture(uBark, vec3(vUv, rough > 0.5 ? uLayer.x : uLayer.y));
  vec3 c = rough > 0.5 ? mix(uRoughA, uRoughB, t.r) * mix(0.22, 1.18, t.g) : mix(uSmoothA, uSmoothB, t.r) * mix(0.45, 1.06, t.g);
  c = mix(c, uMark, t.b * (rough > 0.5 ? uMarks.x : uMarks.y));
  c = mix(c, mix(uSmoothA, uRoughB, 0.35) * 0.8, smoothstep(0.7, 1.0, thin) * 0.7);
  // Cracks take light from their side, near the eye only: farther away they would be a pattern of points.
  float relief = (rough > 0.5 ? uRough.z : uRough.w) * (1.0 - 0.8 * smoothstep(0.2, 0.6, thin)) * (1.0 - smoothstep(18.0, 40.0, dist)) * smoothstep(0.12, 0.45, abs(dot(n, view)));
  vec3 px = dFdx(vPlace), py = dFdy(vPlace), r1 = cross(py, n), r2 = cross(n, px);
  float det = dot(px, r1);
  n = normalize(abs(det) * n - sign(det) * (dFdx(t.g) * r1 + dFdy(t.g) * r2) * relief + n * 1e-9);
  return c;
}
/** t: the sheet (light, second colour, twig, cover). below: 1 where the side that looks to the ground is seen. */
vec3 speciesLeaf(vec4 t, float below) {
  bool flower = vBark.x > ${SpeciesTile.Candle}.0 - 0.5;
  float one = vBark.y, other = fract(vMat.z * 37.0 + one * 7.0);
  if (flower) return mix(uFlowerB, uFlower, smoothstep(0.35, 0.8, t.r)) * (0.3 + 0.97 * t.r);
  vec3 green = mix(uTop, uUnder, 0.6 * below) * (0.82 + 0.36 * other);
  green = mix(green, green * vec3(1.16, 1.02, 0.68), 0.4 * one * one);
  // A quarter of the colour is that of today's placement: dry and damp places differ (J15).
  green = mix(green, vTint, 0.25);
  vec3 c = mix(mix(green, uNew, t.g), vec3(0.16, 0.10, 0.06), t.b * 0.8) * (0.22 + 0.72 * t.r);
  return mix(vec3(dot(c, vec3(0.3, 0.59, 0.11))), c, 0.8);
}
#endif
`;

export const PLANT_FRAG = /* glsl */ `
${NOISE}
${TONEMAP}
${FOG}
${TIMES}
${LIT}
${EATEN}
uniform sampler2D uLeaf;
uniform float uClock;
const float SHEET_PX = ${SPECIES_SHEET_PX}.0;   // pixels of the leaf sheet of the species, side by side
const float LEAVES = ${LEAF_TILES}.0;   // pictures side by side on the sheet
varying vec3 vN; varying vec2 vUv; varying vec4 vMat; varying vec3 vTint; varying vec3 vBark; varying vec4 vBurn; varying vec4 vMore; varying vec3 vPlace; varying vec3 vView; varying vec4 vYears;
float sharp(float a) { return clamp((a - 0.5) / max(fwidth(a), 0.0001) + 0.5, 0.0, 1.0); }
${SPECIES_PARTS}
void main() {
  float part = vMat.x, cover = 1.0, open = vMat.y;
  vec3 n = normalize(vN), albedo, light = vec3(0.0);
  float wrap = 0.1, through = 0.0;
  if (part < 0.5) {
    if (!gl_FrontFacing) n = -n;
    vec2 bp = vec2((vPlace.x + vPlace.z * 0.7) * 3.0, vPlace.y * 0.55);
    float f1 = fsNoise(vec2(bp.x * 6.0, bp.y)), f2 = fsNoise(vec2(bp.x * 17.0, bp.y * 2.6));
#ifdef SPECIES
    albedo = speciesBark(n, vView, vMat.w, vMat.z, vMore.y);
#else
    if (vMore.w > 1.5) albedo = vBark * (0.45 + 1.15 * (f1 * 0.55 + f2 * 0.45)) * (0.7 + 0.3 * step(0.32, f1));
    else if (vMore.w > 0.5) albedo = vBark * (0.72 + 0.5 * f1) * (0.88 + 0.2 * f2);
    else albedo = vBark * (0.86 + 0.26 * fsNoise(vec2(bp.x * 2.5, bp.y * 0.35)));
#endif
    // Black goes up the trunk with the fire. The edge is ragged, higher on one side.
    float edge = vMore.x + 1.6 * (f1 - 0.5) * min(1.0, vYears.z / 12.0);
    float black = vBurn.x > 0.0 ? 1.0 - smoothstep(-0.25, 0.25, edge - vBurn.z * min(1.0, vBurn.x / (CLIMB * 2.0))) : 0.0;
    if (vBurn.y > 0.5) black = max(black, step(0.1, vMat.z) * smoothstep(0.0, 1.0, vBurn.x / CROWN - 0.3));
    float old = step(vMat.w, vYears.x) * (1.0 - black);
    vec3 soot = mix(vec3(0.014, 0.0125, 0.0115), vec3(0.055, 0.050, 0.047), f2 * f1 * 1.6);
    albedo = mix(albedo, soot, max(black * 0.97, old * 0.9));
    if (vYears.y * old > 0.0) albedo = mix(albedo, vec3(0.16, 0.34, 0.06), smoothstep(0.66, 0.8, fsNoise(vec2(bp.x * 9.0 + 3.0, bp.y * 2.3))) * vYears.y * old);
    // Wood that glows in its cracks and goes out.
    float hot = black * exp(-max(vBurn.x, 0.0) / (GLOW * 0.22)) * (vBurn.x > 0.0 ? 1.0 : 0.0);
    if (hot > 0.004) {
    // Only here and there: a few spots, almost none on thin wood.
    float spot = smoothstep(0.60, 0.78, fsNoise(vPlace.xz * 1.7 + vPlace.y * 1.1)) * (1.0 - 0.85 * smoothstep(0.1, 0.5, vMat.z)) * smoothstep(3.0, 7.0, vYears.z);
    float crack = spot * smoothstep(0.55, 0.85, f1 * 0.6 + f2 * 0.5 + 0.06 * sin(uClock * 1.3 + vPlace.y * 2.0 + vYears.w * 30.0));
    // From afar an even dull red: single bright cracks would be a pattern of points.
    light = vec3(1.0, 0.22, 0.03) * hot * mix(crack * 1.3, 0.10, smoothstep(40.0, 160.0, vMore.y));
    }
  } else {
#ifdef SPECIES
    vec4 tx = texture2D(uLeaf, vUv, -0.7);
#else
    vec4 tx = texture2D(uLeaf, vUv);
#endif
#ifdef SPECIES
    // Fine leaves lose more than they should when the sheet is read small: the crown would be bare here and full again in the far picture.
    cover = sharp(tx.a + 0.24 * clamp(log2(max(max(fwidth(vUv.x), fwidth(vUv.y)) * SHEET_PX, 1.0)) / 2.5, 0.0, 1.0));
#else
    cover = sharp(tx.a);
#endif
    if (part > 1.5) {
#ifdef SPECIES
      albedo = (abs(vBark.x - ${SpeciesTile.Strip}.0) < 0.5 ? mix(uSmoothB, uRoughB, 0.5 * vBark.y + 0.2) : uDead) * (0.3 + 0.95 * tx.r);
#else
      albedo = vBark * 1.2 * tx.rgb;
#endif
      if (vBurn.x > 0.0) cover *= 1.0 - smoothstep(0.0, 12.0, vBurn.x - vMat.z * 20.0);
      wrap = 0.3;
    } else {
      float fire;
      float order = vMat.z * 0.8 + tx.r * 0.2, grain = vBurn.x > 0.0 ? fsNoise(vPlace.xz * 1.9 + vPlace.y * 2.3) : 0.5;
#ifdef SPECIES
      vec3 flat0 = normalize(cross(dFdx(vPlace), dFdy(vPlace)));
      vec3 green = speciesLeaf(tx, smoothstep(0.1, 0.6, -flat0.y * sign(dot(flat0, vView))));
#else
      vec3 green = vTint * tx.rgb * 1.95;
#endif
      albedo = leafColour(green, vBurn, order, vMat.w, grain, vYears.w, fire);
      cover *= step(lostOf(vBurn, vYears.w), order);
      if (vBurn.y > 0.5 && vBurn.x > 0.0) {
        // Holes with a glowing edge grow until the leaf has gone.
        float hole = 0.65 * fsNoise(vec2(vUv.x * LEAVES * 7.0, vUv.y * 6.0) + vMat.z * 40.0) + 0.35 * fsNoise(vec2(vUv.x * LEAVES * 19.0, vUv.y * 17.0));
        float k = eaten(vBurn, order) * 1.05 + 0.3 * (grain - 0.5) - hole;
        cover *= 1.0 - smoothstep(-fwidth(k), fwidth(k), k);
        light = vec3(1.0, 0.30, 0.045) * (smoothstep(-0.12, 0.0, k) * smoothstep(0.35, 0.65, grain) * 1.2 + 0.10 * fire);
      }
      wrap = 0.5; through = 0.5 * (1.0 - fire);
    }
    if (cover < 0.25) discard;
  }
  vec3 c = lit(albedo, n, vView, open, wrap, through, vMore.z);
  vec3 ldr = fsDisplay(c);
  if (light.r > 0.0) ldr += fsTonemap(light * 1.9);
  gl_FragColor = vec4(fsFog(ldr, vMore.y), cover);
  #include <colorspace_fragment>
}
`;

/** From far away: a picture of the close mesh, from one of four sides and three heights (plantPictures.ts). */
export const FAR_VERT = /* glsl */ `
${PLANT_READ}
${PLANT_STATE}
${VIEW_UNIFORMS}
${LEFT_OUT}
${YEARS}
uniform vec3 uBarkCol[3];
uniform float uLow;
uniform float uThinStart;
uniform vec4 uTile[3];           // for each height of the eye: half width, half height of the picture in heights of the plant; row; its angle
uniform vec2 uTiles;             // pictures in a row, rows
uniform float uAspect;           // width by height of the plant that was pictured
#ifdef SPECIES
uniform vec4 uKind[SPECIES];     // width by height, row, 1 for a shrub
uniform vec3 uKindLeaf[SPECIES];
uniform vec3 uKindWood[SPECIES];
#endif
attribute float aPlant;
varying vec2 vUv; varying vec2 vCard; varying vec3 vTint; varying vec3 vBark; varying vec4 vBurn; varying vec4 vMore; varying vec3 vView; varying vec3 vRight; varying vec3 vUp; varying vec4 vYears;
void main() {
#ifdef SPECIES
  float number = mod(aPlant, ${SPECIES_STEP}.0);
  int kind = int((aPlant - number) / ${SPECIES_STEP}.0 + 0.5);
  float low = uKind[kind].z, aspect = uKind[kind].x;
  ivec2 id = plantAt(number);
#else
  float low = uLow, aspect = uAspect;
  ivec2 id = plantAt(aPlant);
#endif
  vec4 place = texelFetch(uPlantPlace, id, 0), shape = texelFetch(uPlantShape, id, 0);
  float H = place.w, W = shape.x;
  vec2 chance = shape.yz;
  vec3 base = vec3(place.x, place.z * uVex, -place.y), toCam = cameraPosition - base;
  float dist = length(toCam), all = shown(base, H, W, toCam, dist, chance.y);
  // As today: far away fewer and fewer trees stand for the forest.
  if (fract(chance.x * 97.13 + chance.y * 13.71) > clamp(uThinStart / max(dist, 1.0), 0.25, 1.0)) all = 0.0;
  if (all <= 0.0) { gl_Position = vec4(0.0, 0.0, -2.0, 1.0); return; }
  vec4 colour = texelFetch(uPlantColour, id, 0), facts = texelFetch(uPlantFacts, id, 0);
  Burn b = burnOf(texelFetch(uPlantFire, id, 0), H, low, uTime);
  float years = yearsOf(facts.y), el = asin(clamp(toCam.y / dist, -1.0, 1.0));
  int row = el < 0.5 * (uTile[0].w + uTile[1].w) ? 0 : el < 0.5 * (uTile[1].w + uTile[2].w) ? 1 : 2;
  vec4 tile = uTile[row];
#ifdef SPECIES
  tile = vec4(aspect * 0.62, 0.53 * cos(tile.w) + 0.6 * aspect * sin(tile.w), uKind[kind].y, tile.w);   // tilesOf() in plantPictures.ts
#endif
  float side = floor(mod(atan(toCam.x, toCam.z) / 1.5707963 + chance.x * 4.0, 4.0));
  vec3 view = toCam / dist, right = normalize(vec3(view.z, 0.0, -view.x) + vec3(1e-5, 0.0, 0.0)), up = cross(view, right);
  vec2 c = position.xy * 2.0;
  float wide = W / (H * aspect);
  vec3 sp = right * (c.x * tile.x * H * wide) + up * (c.y * tile.y * H) + vec3(0.0, 0.5 * H, 0.0);
  sp *= all;
  if (low > 0.5 && b.age > 0.0) sp.y *= mix(1.0, 0.62, smoothstep(10.0, 90.0, b.age));
  vec3 lean = leanOf(base, clamp(sp.y / H, 0.0, 1.0), H, chance, sailOf(b.age, b.crown, low, b.scorch)), world = base + sp + lean;
  vCard = c;
  vUv = (vec2(side + float(row) * 4.0, tile.z) + 0.5 + 0.5 * c * vec2(chance.y > 0.5 ? 1.0 : -1.0, 1.0)) / uTiles;
  vec3 tint = pow(colour.rgb, vec3(2.2));
  float young = 1.0 - smoothstep(0.4, 5.0, years);
#ifdef SPECIES
  tint = mix(uKindLeaf[kind], tint * 0.65, 0.25) * (0.86 + 0.28 * chance.y);
  vBark = uKindWood[kind];
#else
  vBark = uBarkCol[clamp(int(colour.a * 255.0 + 0.5), 0, 2)];
#endif
  vTint = mix(tint, low > 0.5 ? vec3(0.07, 0.17, 0.04) : vec3(0.11, 0.3, 0.05), (low > 0.5 ? 0.55 : 0.4) * young);
  vBurn = vec4(b.age - 6.0 * chance.y, b.crown, b.charred, b.scorch);
  float glow = uHasFire > 0.5 ? texture2D(uGlow, (place.xy - uGlowXf.xy) / uGlowXf.zw).r : 0.0;
  vMore = vec4(sp.y, dist, glow, chance.x);
  vView = normalize(cameraPosition - world);
  vRight = right; vUp = up;
  vYears = vec4(low > 0.5 ? 0.0 : 1.05 * (1.0 - smoothstep(1.5, 8.0, years)), 0.0, H, 0.0);
  gl_Position = projectionMatrix * viewMatrix * vec4(world, 1.0);
}
`;

export const FAR_FRAG = /* glsl */ `
${NOISE}
${TONEMAP}
${FOG}
${TIMES}
${LIT}
${EATEN}
#ifdef SPECIES
#define SOLID 0.46   // the airy crowns of the local species stay airy
#else
#define SOLID 0.34
#endif
uniform sampler2D uPictures;     // light on the leaves, bare wood, when the leaves burn, leaves and wood together
varying vec2 vUv; varying vec2 vCard; varying vec3 vTint; varying vec3 vBark; varying vec4 vBurn; varying vec4 vMore; varying vec3 vView; varying vec3 vRight; varying vec3 vUp; varying vec4 vYears;
void main() {
  vec4 t = texture2D(uPictures, vUv);
  float up01 = clamp(vMore.x / vYears.z, 0.0, 1.0), fire = 0.0, cover = t.a;
  vec3 n = normalize(vRight * vCard.x * 0.75 + vUp * (0.15 + 0.6 * vCard.y) + vView * 0.65 + vec3(0.0, 0.25, 0.0));
  vec3 wood = vBark * 0.85;
  float black = vBurn.x > 0.0 ? 1.0 - smoothstep(-0.4, 0.4, vMore.x - vBurn.z * min(1.0, vBurn.x / (CLIMB * 2.0))) : 0.0;
  black = max(black, step(up01, vYears.x) * 0.9);
  wood = mix(wood, vec3(0.022, 0.020, 0.018), black);
  vec3 leaves = leafColour(vTint * (0.34 + 1.45 * t.r), vBurn, t.b, up01, t.r, vMore.w, fire);
  float gone = 0.0;
  if (vBurn.y > 0.5 && vBurn.x > 0.0) gone = smoothstep(0.3, 1.0, eaten(vBurn, t.b));
  gone = max(gone, 1.0 - smoothstep(-0.12, 0.02, t.b - lostOf(vBurn, vMore.w)));
  // The wood shows where no leaf is in front of it, and all of it when the leaves have gone.
  float bare = clamp(t.g * 1.6, 0.0, 1.0), leafy = clamp((t.a - t.g * 0.9) * 2.0, 0.0, 1.0) * (1.0 - gone);
  cover = mix(max(t.a, 0.0), bare, gone);
  vec3 albedo = mix(wood, leaves, clamp(max(leafy, (1.0 - gone) * step(0.02, t.r) * (1.0 - t.g)), 0.0, 1.0));
  float a = mix(clamp((cover - SOLID) / max(fwidth(cover), 0.12) + 0.5, 0.0, 1.0), smoothstep(0.08, 0.95, t.g), gone);
  if (a < 0.15) discard;
  vec3 c = lit(albedo, n, vView, 0.55 + 0.45 * t.r, 0.5, 0.4 * (1.0 - fire), vMore.z);
  vec3 ldr = fsDisplay(c);
  if (fire > 0.0) ldr += fsTonemap(vec3(1.0, 0.33, 0.05) * fire * (1.0 - gone) * (0.7 + 0.8 * t.r) * 1.7);
  gl_FragColor = vec4(fsFog(ldr, vMore.y), a);
  #include <colorspace_fragment>
}
`;

/** Makes the pictures for far away. Leaves: light, 0, order, 1. Wood: added to green where it is seen without the leaves. */
export const PICTURE_VERT = /* glsl */ `
attribute vec4 aMat;
uniform vec2 uSize;              // width and height of the plant
varying vec2 vUv; varying vec4 vMat; varying vec3 vN;
void main() {
  vUv = uv; vMat = aMat; vN = normal;
  gl_Position = projectionMatrix * modelViewMatrix * vec4(position * vec3(uSize.x, uSize.y, uSize.x), 1.0);
}
`;
export const PICTURE_FRAG = /* glsl */ `
uniform sampler2D uLeaf; uniform bool uWood;
varying vec2 vUv; varying vec4 vMat; varying vec3 vN;
void main() {
  if (uWood) { if (vMat.x > 0.5) discard; gl_FragColor = vec4(0.0, 1.0, 0.0, 0.0); return; }
  if (vMat.x < 0.5) { gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0); return; }
  vec4 t = texture2D(uLeaf, vUv);
  if (t.a < 0.5) discard;
  gl_FragColor = vec4(clamp(vMat.y * t.r * (0.72 + 0.45 * normalize(vN).y) * 1.25, 0.03, 1.0), 0.0, vMat.z * 0.8 + t.r * 0.2, 1.0);
}
`;
