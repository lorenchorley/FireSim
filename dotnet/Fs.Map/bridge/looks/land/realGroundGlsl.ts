/**
 * G17 [real ground and rock], H16 [fire at the cliff] and the damp ground of J15 [green creeks], put into the text of the ground shader after the burnt ground of
 * ground/groundGlsl.ts: the mesh can have one material only. The photo keeps the colours of the land from afar; close by the forest
 * floor, grass, soil and layered sandstone come in. With a coloured layer or the plain ground on, today's ground stays (rule 3).
 * Uses gbHash, gbNoise and gbCells of groundGlsl.ts. Lengths in metres. No automatic level, no derivative.
 */
const PARTS = /* glsl */ `
uniform sampler2D uLand;          // forest floor, grass, how dry the grass is, damp (realGround.ts)
uniform highp sampler2D uCliff;   // height of the fire's foot, height that soot reaches, arrival, flame height
uniform float uRealOn;            // G17
uniform float uCliffOn;           // H16
uniform float uGreenOn;           // J15

/** Noise on a wall: along it and up. The two directions of the map are mixed on walls that run between them, so nothing is stretched. */
float rgWall(vec2 p, vec2 way, float size, float off, float b) {
  return (way.x > 0.0 ? way.x * gbNoise(vec2(p.x / size + off, b)) : 0.0) + (way.y > 0.0 ? way.y * gbNoise(vec2(p.y / size + off + 13.7, b)) : 0.0);
}

/** Sandstone: beds of different thickness and hardness, cracks that end at a bed, stains that run down, lichen. */
vec3 rgRock(vec2 p, float z, vec2 way, float pxm, vec3 photo, inout vec3 n, inout float ao) {
  float close = 1.0 - smoothstep(0.10, 0.6, pxm), mid = 1.0 - smoothstep(0.5, 2.6, pxm);
  float zb = z + 3.0 * gbNoise(p / 47.0) + 0.7 * gbNoise(p / 11.0);
  float k = floor(zb / 5.3), f = fract(zb / 5.3), parts = 1.0 + floor(4.0 * gbHash(vec2(k, 3.0)));
  float bed = k * 7.0 + floor(f * parts), g = fract(f * parts), thick = 5.3 / parts;
  float hard = gbHash(vec2(bed, 9.0)), tone = gbHash(vec2(bed, 23.0));
  vec3 c = mix(vec3(0.40, 0.275, 0.165), vec3(0.30, 0.255, 0.205), smoothstep(0.35, 0.7, gbNoise(p / 23.0 + 4.0)));
  c = mix(c, tone < 0.33 ? vec3(0.47, 0.37, 0.24) : tone < 0.7 ? vec3(0.41, 0.235, 0.12) : vec3(0.27, 0.155, 0.095), 0.42 * mix(0.35, 1.0, mid));
  // Soft beds lie back under the hard one above: dark below its edge, light on its top.
  float under = smoothstep(1.0 - min(0.8, 0.9 / thick), 1.0, g) * (0.35 + 0.65 * hard) * mid;
  float top = (1.0 - smoothstep(0.0, min(0.6, 0.35 / thick), g)) * mid;
  float broken = smoothstep(0.25, 0.5, rgWall(p, way, 9.0, bed * 3.7, bed * 1.3));
  under *= broken; top *= broken;
  c *= (1.0 - 0.55 * under) * (1.0 + 0.22 * top);
  ao *= 1.0 - 0.45 * under;
  n = normalize(n + vec3(0.0, 0.8 * top - 0.45 * under, 0.0));
  if (mid > 0.0) {
    float line = 0.0;
    if (way.x > 0.0) line += way.x * (1.0 - smoothstep(0.012, 0.05, abs(gbNoise(vec2(p.x / 2.9 + bed * 1.9, 3.7)) - 0.5)));
    if (way.y > 0.0) line += way.y * (1.0 - smoothstep(0.012, 0.05, abs(gbNoise(vec2(p.y / 2.9 + bed * 2.3, 7.1)) - 0.5)));
    c *= 1.0 - 0.6 * line * mid * smoothstep(0.1, 0.5, hard);
    float grain = rgWall(p, way, 0.8, 0.0, z / 0.45);
    c *= 0.72 + 0.56 * mix(0.5, grain, mid);
    n = normalize(n + vec3(way.y, 0.0, way.x) * (grain - 0.5) * 0.8 * mid);
  }
  if (close > 0.0) {
    float fine = rgWall(p, way, 0.14, 5.0, z / 0.11);
    c *= 1.0 + 0.45 * (fine - 0.5) * close;
    c = mix(c, vec3(0.36, 0.37, 0.27), 0.6 * close * smoothstep(0.66, 0.78, rgWall(p, way, 0.55, 17.0, z / 0.5)) * smoothstep(0.4, 0.6, fine));
  }
  float stain = 0.65 * rgWall(p, way, 5.0, 0.0, z / 55.0) + 0.35 * rgWall(p, way, 1.7, 7.7, z / 22.0);
  c *= mix(vec3(1.0), vec3(0.42, 0.40, 0.39), 0.8 * smoothstep(0.52, 0.72, stain));
  // The photo says where a wall is pale or dark, not its colour: it sees a steep wall in a few stretched points.
  return c * mix(1.0, clamp(dot(photo, vec3(0.3, 0.59, 0.11)) / 0.13, 0.6, 1.6), 0.35);
}

/** What lies on flat ground: leaves and twigs under trees, tufts of grass, sand between them, moss where it is damp. */
vec3 rgFloor(vec2 p, vec4 land, float pxm, float steep, vec3 photo, inout vec3 n) {
  float close = 1.0 - smoothstep(0.02, 0.12, pxm), mid = 1.0 - smoothstep(0.12, 0.8, pxm);
  float n0 = gbNoise(p / 7.0 + 3.0), n1 = gbNoise(p * 0.9), n2 = 0.5, n3 = 0.5;
  if (mid > 0.0) n2 = mix(0.5, gbNoise(p * 3.7 + 5.0), mid);
  if (close > 0.0) n3 = mix(0.5, gbNoise(p * 13.0), close);
  vec3 sand = mix(vec3(0.21, 0.15, 0.092), vec3(0.36, 0.275, 0.175), 0.5 * n1 + 0.5 * n3);
  vec3 litter = mix(vec3(0.070, 0.045, 0.026), vec3(0.205, 0.130, 0.068), clamp(0.2 + 0.5 * n2 + 0.5 * n3 - 0.15 * n1, 0.0, 1.0));
  if (close > 0.0) {
    // Single leaves, each with its own colour, and dark gaps between them.
    vec3 leaf = gbCells(vec2(p.x * 9.0 + p.y * 3.0, p.y * 17.0 - p.x * 5.0));
    vec3 one = mix(vec3(0.115, 0.062, 0.030), vec3(0.33, 0.235, 0.135), leaf.z * leaf.z) * (0.35 + 0.65 * smoothstep(0.0, 0.22, leaf.y));
    litter = mix(litter, one, 0.75 * close);
  }
  vec3 straw = mix(vec3(0.095, 0.120, 0.034), vec3(0.37, 0.285, 0.135), land.b);
  vec3 grass = straw * (0.42 + 0.55 * n2 + 0.45 * n3);
  float tuft = smoothstep(0.62 - 0.55 * land.g, 0.80 - 0.45 * land.g, 0.55 * n1 + 0.30 * n2 + 0.15 * n0);
  float leaves = smoothstep(0.75 - 0.75 * land.r, 0.95 - 0.60 * land.r, 0.5 * n0 + 0.3 * n1 + 0.2 * n2);
  vec3 c = mix(mix(sand, litter, leaves), grass, tuft * step(0.02, land.g));
  c = mix(c, mix(c * 0.5, vec3(0.045, 0.070, 0.022) * (0.6 + 0.8 * n2), 0.6 * smoothstep(0.45, 0.7, n1)), land.a);
  // Toward a rock face stones and dark sand take the place of grass: the ground goes over into the rock without an edge.
  c = mix(c, mix(vec3(0.115, 0.088, 0.062), vec3(0.24, 0.185, 0.13), smoothstep(0.35, 0.7, 0.5 * n1 + 0.5 * n2)), 0.85 * smoothstep(0.30, 0.85, steep + 0.4 * (n1 - 0.5)));
  // Small lumps for the light.
  if (mid > 0.0) {
    float e = 0.09;
    vec2 g = vec2(gbNoise((p + vec2(e, 0.0)) * 3.7 + 5.0), gbNoise((p + vec2(0.0, e)) * 3.7 + 5.0)) - n2;
    n = normalize(n + vec3(-g.x, 0.0, g.y) * 1.6 * mid);
  }
  // The photo gives the tone and a part of the colour: this ground then fits what the photo shows around it and farther away.
  c = mix(c, photo * clamp(dot(c, vec3(0.3, 0.59, 0.11)) / 0.12, 0.35, 1.7), 0.45);
  return c * mix(1.0, clamp(dot(photo, vec3(0.3, 0.59, 0.11)) / 0.12, 0.45, 1.35), 0.55);
}

/** Soot (x) and light of the flames (y) on rock above a fire. Each cell is judged alone, then the sixteen around are mixed, softly, because beside each other they can belong to different fires: heights must not be mixed with "no fire". */
vec2 rgCliffFire(vec2 uv, vec2 p, float z, vec2 way) {
  ivec2 size = textureSize(uCliff, 0);
  vec2 q = uv * vec2(size) - 0.5, f = fract(q);
  ivec2 i0 = ivec2(floor(q));
  // Most of the rock has no fire within reach of these sixteen cells: one read says so.
  vec4 here = texelFetch(uCliff, clamp(ivec2(floor(uv * vec2(size))), ivec2(0), size - 1), 0);
  if (here.w <= 0.0 && here.z < 0.5) return vec2(0.0);
  float streak = 0.6 * rgWall(p, way, 3.1, 2.0, z / 34.0) + 0.4 * rgWall(p, way, 1.1, 9.0, z / 11.0);
  float tongue = 0.8 + 0.4 * gbNoise(vec2(p.x + p.y, z) / 9.0 + vec2(0.0, -0.35 * uMove));
  vec2 sum = vec2(0.0);
  for (int j = -1; j < 3; j++) for (int i = -1; i < 3; i++) {
    vec4 c = texelFetch(uCliff, clamp(i0 + ivec2(i, j), ivec2(0), size - 1), 0);
    float age = uTime - c.z, w = 0.25 * max(0.0, 1.0 - 0.5 * abs(float(i) - f.x)) * max(0.0, 1.0 - 0.5 * abs(float(j) - f.y));
    if (c.w <= 0.0 || age < 0.0 || z < c.x - 3.0) continue;
    float up = (z - c.x) / max(c.y - c.x, 1.0);
    float soot = (1.0 - smoothstep(0.35, 1.0, up + 0.9 * (streak - 0.5))) * smoothstep(0.0, 1.5, z - c.x + 2.0) * smoothstep(5.0, 90.0, age);
    float light = exp(-max(z - c.x - 0.3 * c.w, 0.0) / (0.5 * c.w + 2.0)) * smoothstep(0.0, 10.0, age) * (1.0 - smoothstep(40.0, 160.0, age)) * min(c.w / 6.0, 1.6);
    sum += w * vec2(soot, light * tongue);
  }
  return sum;
}

/** Sparks that rise along the wall, seen against it: one in every sixth field of 1.1 x 3 m, slower and redder as they climb. */
float rgSparks(vec2 p, float z, vec2 way, float pxm) {
  float a = (way.x > 0.5 ? p.x : p.y) + 0.35 * sin(z * 0.6 + 0.5 * uMove);
  float col = floor(a / 1.1), own = gbHash(vec2(col, 77.0));
  vec2 q = vec2(a / 1.1, (z - (1.8 + 1.8 * own) * uMove) / 3.0 + 9.0 * own), i = floor(q), f = q - i;
  float h = gbHash(i + 41.0), size = max(0.045, 0.8 * pxm);
  vec2 d = (f - vec2(0.2 + 0.6 * gbHash(i + 7.0), 0.2 + 0.6 * fract(h * 31.0))) * vec2(1.1, 3.0) * vec2(1.0, 0.45);
  return step(0.84, h) * exp(-dot(d, d) / (size * size)) * min(1.0, 0.06 / size) * (1.0 - smoothstep(0.2, 0.7, pxm));
}
`;

/** Before any colour is worked out: where rock is, where the fire has passed, and what of today's ground nobody will see. */
const EARLY = /* glsl */ `
  bool rgOn = uOverlayScale.z < 0.5 && uPlainBase < 0.5, rgSkip = false, rgBurnt = false;
  float rgTa = 1e30, rgSteep = 0.0;
  if (uHasFire > 0.5) {
    vec2 q = fsGridUv(p, uFireXf);
    if (q.x >= 0.0 && q.y >= 0.0 && q.x <= 1.0 && q.y <= 1.0) rgTa = arrivalAt(q);
  }
  if (rgOn) {
    rgBurnt = uBurntOn > 0.5 && rgTa < uTime - 45.0;   // from here on only the burnt ground shows (G16)
    if (uRealOn + uCliffOn + uGreenOn > 0.5) {
      // The slope of the mesh has the edges of its triangles, that of the map does not: both, and a ragged edge.
      float s = 0.5 * (slope + length(grad));
      if (s > 0.5) s += 0.55 * (gbNoise(p / 5.3) - 0.5) + 0.25 * (gbNoise(p / 1.1) - 0.5);
      rgSteep = max(smoothstep(0.85, 1.35, s), smoothstep(0.4, 0.8, rock) * smoothstep(0.5, 0.9, s));
    }
    rgSkip = rgBurnt || (uRealOn > 0.5 && rgSteep > 0.995);
  }
`;

const CALL = /* glsl */ `
  vec3 rgFire = vec3(0.0), rgSpark = vec3(0.0);
  if (rgOn && uRealOn + uCliffOn + uGreenOn > 0.5) {
    float rgPxm = uPixelMetres * vDist;
    vec2 rgTg = vec2(grad.y, -grad.x), rgWay = vec2(1.0, 0.0);
    if (dot(rgTg, rgTg) > 1e-6) { rgTg = normalize(rgTg); rgWay.x = clamp((rgTg.x * rgTg.x - 0.3) / 0.4, 0.0, 1.0); rgWay.y = 1.0 - rgWay.x; }
    vec3 rgPhoto = uUseImagery > 0.5 ? img : alb.rgb;
    if (uRealOn > 0.5) {
      float rgNear = 1.0 - smoothstep(0.25, 2.2, rgPxm);
      if (rgNear > 0.0 && rgSteep < 0.995 && !rgBurnt) {
        vec4 rgL = textureLod(uLand, fsGridUv(p, uFireXf), 0.0);
        float rgW = rgNear * clamp(1.4 * (rgL.r + rgL.g + rgL.a), 0.0, 0.88);
        if (rgW > 0.0) {
          vec3 rgN = n;
          vec3 rgC = rgFloor(p, rgL, rgPxm, 0.5 * (slope + length(grad)), rgPhoto, rgN);
          base = mix(base, rgC, rgW);
          n = normalize(mix(n, rgN, rgW));
        }
      }
      if (rgSteep > 0.0 && !(rgBurnt && rock < 0.3)) {   // burnt ground shows its rock through the soot only where the mask says rock
        vec3 rgN = n;
        float rgAo = 1.0;
        vec3 rgC = rgRock(p, vZ, rgWay, rgPxm, rgPhoto, rgN, rgAo);
        base = mix(base, rgC, rgSteep);
        n = normalize(mix(n, rgN, rgSteep));
        rockAo *= mix(1.0, rgAo, rgSteep);
      }
    }
    // J15: damp ground is deeper and greener, also from afar. It keeps its light and dark.
    if (uGreenOn > 0.5 && !rgBurnt && rgSteep < 0.995) {
      float rgDamp = textureLod(uLand, fsGridUv(p, uFireXf), 0.0).a * (1.0 - rgSteep);
      base = mix(base, dot(base, vec3(0.3, 0.59, 0.11)) * vec3(0.52, 1.02, 0.34), rgDamp);
    }
    if (uCliffOn > 0.5 && uHasFire > 0.5 && rgSteep > 0.05) {
      vec2 rgS = rgCliffFire(fsGridUv(p, uFireXf), p, vZ, rgWay) * rgSteep;
      base *= mix(vec3(1.0), vec3(0.13, 0.12, 0.115), 0.92 * clamp(rgS.x, 0.0, 1.0));
      if (rgS.y > 0.004) {
        rgFire = vec3(1.0, 0.40, 0.10) * rgS.y * (0.55 + 0.45 * rockAo) * 1.2;
        rgSpark = vec3(1.6, 0.62, 0.12) * rgSparks(p, vZ, rgWay, rgPxm) * min(1.0, 1.5 * rgS.y);
      }
    }
    gbNatural = mix(gbNatural, base, rgSteep);
  }
`;

const BEFORE_MAIN = 'void main() {\n  vec2 p = vLocal;';
const DETAIL = '  vec3 zoneTint = vec3(0.0);\n';
const GLOW = '  ldr += fsTonemap(emit) * 0.9;\n';
const LIGHT = '  vec3 col = base * (light + glowLight);\n';
const FIRST = '  float crowns = 0.5;\n';

/** Work of today's shader that the looks paint over, left out there. Each pair: the text, and the text with its condition. */
const LEFT_OUT: readonly (readonly [string, string])[] = [
  ['  if (lod > 0.0) {\n    crowns', '  if (lod > 0.0 && !rgSkip) {\n    crowns'],
  ['  rockDetail(rk, p,', '  if (!rgSkip) rockDetail(rk, p,'],
  ['ta = arrivalAt(fuv);', 'ta = rgTa;'],
  ['smoothstep(0.62, 0.9, fsFbm(p / 8.0 + 3.1))', '(rgBurnt ? 0.0 : smoothstep(0.62, 0.9, fsFbm(p / 8.0 + 3.1)))'],
  // The flicker is seen in the line of the front and in today's flaming band only.
  ['float flick = fsNoise(', 'float flick = rgBurnt && abs(tmFront) > 2.0 * wFront ? 0.5 : fsNoise('],
  ['smoothstep(0.68, 0.95, fsNoise(p / 3.0 + uClock * 0.4))', '(rgBurnt ? 0.0 : smoothstep(0.68, 0.95, fsNoise(p / 3.0 + uClock * 0.4)))'],
];

/** The text of burntGroundText() with real ground and rock in it. */
export function realGroundText(text: string): string {
  for (const place of [BEFORE_MAIN, FIRST, DETAIL, LIGHT, GLOW, ...LEFT_OUT.map((x) => x[0])]) if (text.split(place).length !== 2) throw new Error(`The shader of the ground has changed: "${place.trim()}" is not there once.`);
  return LEFT_OUT.reduce((t, [from, to]) => t.replace(from, () => to), text)
    .replace(BEFORE_MAIN, () => PARTS + BEFORE_MAIN)
    .replace(FIRST, () => EARLY + FIRST)
    .replace(DETAIL, () => CALL + DETAIL)
    .replace(LIGHT, () => `  glowLight += rgFire * (1.0 - uFireLit); // G5 already lights the rock from the same flames\n${LIGHT}`)
    .replace(GLOW, () => `  emit += rgSpark;\n${GLOW}`);
}
