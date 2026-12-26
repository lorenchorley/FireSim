/**
 * The burnt ground of G16 and J12 and the light of G5, put into the text of today's ground shader (src/render/terrainLayer.ts, frozen). It comes before
 * the coloured layers, the isochrones and the marks, so these are drawn over it with their own colours, as today.
 * Lengths in metres. Every texture is read with an explicit level.
 */
import { GROUND_LIGHT, GROUND_LIT, GROUND_LIT_NEW } from './fireLightGlsl';

const PARTS = /* glsl */ `
uniform sampler2D uBurn;   // brown crowns, green crowns, fuel gone, still burning (burnField.ts)
uniform float uBurntOn;    // G16
uniform float uLeftOn;     // J12
uniform float uMove;       // s, for movement that is decoration

// Hash and noise on a lattice that repeats: they keep their steps 4 km from the origin.
float gbHash(vec2 i) {
  vec2 q = fract(mod(i, 251.0) * vec2(0.1031, 0.1030));
  q += dot(q, q.yx + 33.33);
  return fract((q.x + q.y) * q.x);
}
float gbNoise(vec2 p) {
  vec2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f);
  return mix(mix(gbHash(i), gbHash(i + vec2(1, 0)), u.x), mix(gbHash(i + vec2(0, 1)), gbHash(i + vec2(1, 1)), u.x), u.y);
}
// Distance to the nearest point, distance to the edge between two, a number of the nearest one.
vec3 gbCells(vec2 p) {
  vec2 i = floor(p), f = p - i;
  float a = 9.0, b = 9.0, id = 0.0;
  for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
    vec2 g = vec2(x, y), c = i + g;
    float h = gbHash(c), d = length(g + 0.5 + 0.8 * (vec2(h, gbHash(c + 31.0)) - 0.5) - f);
    if (d < a) { b = a; a = d; id = fract(h * 57.31); } else if (d < b) b = d;
  }
  return vec3(a, b - a, id);
}

/** Ground that the fire has passed: its own colour, before light. soil: 1 where soil and wood can lie, 0 on a steep face. glow: light that it gives. */
vec3 gbGround(vec2 p, float dt, vec4 burn, float pxm, float band, vec2 sunWay, float soil, out vec3 glow) {
  float fine = 1.0 - smoothstep(0.03, 0.22, pxm);    // centimetres can be seen
  float mid = 1.0 - smoothstep(0.35, 2.2, pxm);      // metres can be seen
  float gone = burn.b;
  float n0 = gbNoise(p / 41.0);
  float n1 = gbNoise(p * 0.23), n2 = 0.5, n3 = 0.5, n4 = 0.5;
  if (mid > 0.0) { n2 = mix(0.5, gbNoise(p * 1.1 + 7.0), mid); n3 = mix(0.5, gbNoise(p * 4.3), mid); }
  if (fine > 0.0) n4 = mix(0.5, gbNoise(p * 17.0), fine);

  // Black soil and char, then pale ash in patches: the more fuel is gone, the more of them.
  vec3 c = mix(vec3(0.010, 0.009, 0.009), vec3(0.055, 0.045, 0.039), clamp(0.3 * n0 + 0.45 * n2 + 0.2 * n3 + 0.25 * n4 - 0.15, 0.0, 1.0));
  float settled = 0.3 + 0.7 * smoothstep(120.0, 1800.0, dt);
  float at = 0.74 - 0.24 * gone;
  float white = mix(0.22 * gone, smoothstep(at, at + 0.13, 0.55 * n1 + 0.30 * n2 + 0.10 * n3 + 0.05 * n0), mix(0.35, 1.0, mid));
  c = mix(c, vec3(0.30, 0.29, 0.275) * (0.72 + 0.5 * n4), white * settled * soil * 0.85);

  float young = 1.0 - smoothstep(0.0, band, dt);
  // The simulation says how long a cell burns; it glows less and less in that time, and a few logs glow on after it.
  float ember = max(0.7 * burn.a * (0.25 + 0.75 * exp(-dt / 700.0)), 0.5 * exp(-dt / 800.0));
  float logHeat = 0.0;
  if (fine > 0.0) {
    // One fallen branch or log in some squares of 7 m, where a forest burnt: white ash beside it, black wood, glowing cracks.
    vec2 sq = floor(p / 7.0);
    float h = gbHash(sq + 3.0), a = 6.2832 * gbHash(sq + 11.0);
    if (h < 0.55 && gone > 0.42 && soil > 0.97) {
      vec2 way = vec2(cos(a), sin(a)), q = p - (sq + 0.5) * 7.0 - 1.3 * (vec2(gbHash(sq + 5.0), gbHash(sq + 17.0)) - 0.5);
      float half1 = 0.8 + 1.7 * gbHash(sq + 23.0), r = 0.08 + 0.13 * gbHash(sq + 29.0);
      float along = dot(q, way), across = dot(q, vec2(-way.y, way.x)) + 0.10 * (n2 - 0.5) * along;
      float d = length(vec2(max(abs(along) - half1, 0.0), across)) - r;
      c = mix(c, vec3(0.36, 0.35, 0.335) * (0.7 + 0.5 * n4), 0.7 * fine * settled * (1.0 - smoothstep(0.0, 0.7, d + 1.1 * (n2 - 0.3))));
      float wood = fine * (1.0 - smoothstep(-0.02, 0.02, d));
      if (wood > 0.0) {
        float side = clamp(across / r, -1.0, 1.0);
        float lit = clamp(0.62 + 0.75 * side * dot(vec2(-way.y, way.x), sunWay), 0.15, 1.5);
        vec3 crack = gbCells(vec2(along * 7.0, side * 1.6));
        c = mix(c, mix(vec3(0.03, 0.027, 0.026), vec3(0.17, 0.165, 0.16), smoothstep(0.5, 0.95, n4)) * lit, wood);
        logHeat = wood * (1.0 - smoothstep(0.03, 0.2, crack.y)) * smoothstep(0.35, 0.65, gbNoise(p * 1.7));
      }
    }
    // Small relief: a side of a lump that looks at the sun is lighter.
    float e = 0.06;
    vec2 g = vec2(gbNoise((p + vec2(e, 0)) * 4.3), gbNoise((p + vec2(0, e)) * 4.3)) - gbNoise(p * 4.3);
    c *= mix(1.0, clamp(1.0 - 2.6 * dot(g, sunWay) / (e * 4.3), 0.35, 1.7), fine * 0.55);
  }

  // Glow. Close: beds of embers and cracks. Far: spots that stay as large as a few pixels allow, fewer as it dies down.
  float breath = 0.8 + 0.2 * sin(uMove * 1.1 + 6.28 * n1);
  float bed = smoothstep(0.40, 0.72, 0.55 * n2 + 0.45 * n3) * young * young;
  float crackHeat = 0.0;
  if (fine > 0.0) {
    vec3 v = gbCells(p * 2.6 + 0.6 * n2);
    crackHeat = fine * (1.0 - smoothstep(0.02, 0.15, v.y)) * smoothstep(0.50, 0.75, 0.5 * n1 + 0.6 * n2) * (0.35 * ember + 0.9 * young);
  }
  float spots = smoothstep(0.80 - 0.18 * ember, 0.93, gbNoise(p / 3.1 + 9.0)) * ember;
  spots = mix(0.10 * ember * ember, spots, 1.0 - smoothstep(3.0, 9.0, pxm)) * (1.0 - 0.55 * fine);
  // Close by a spot is not one red patch: points and short lines of embers in dark char.
  if (mid > 0.0) {
    vec3 v = gbCells(p * 1.9 + 1.3 * n2);
    float line = 1.0 - smoothstep(0.03, 0.20, v.y), point = smoothstep(0.60, 0.90, n3) * step(0.45, v.z);
    spots *= mix(1.0, 1.9 * max(line * smoothstep(0.35, 0.65, n2), point), mid);
  }
  float heat = (bed + crackHeat + 0.9 * logHeat * max(ember, young) + 0.8 * spots) * (0.15 + 0.85 * soil);
  glow = mix(vec3(0.85, 0.10, 0.012), vec3(1.25, 0.46, 0.075), clamp(young + 0.25 * heat, 0.0, 1.0)) * heat * breath * (0.55 + 0.9 * n4) * 1.5;
  return c;
}

/** Crowns as they are seen from above or from far, where no single tree is drawn. Gives their cover of the ground in w. */
vec4 gbCrowns(vec2 p, vec4 burn, vec3 natural, float pxm) {
  float detail = 1.0 - smoothstep(2.5, 7.0, pxm);
  vec3 k = detail > 0.0 ? gbCells(p * 0.115) : vec3(0.0);
  float top = mix(0.62, clamp(1.15 - 1.25 * k.x, 0.12, 1.0), detail);
  float tone = gbNoise(p / 23.0);
  vec3 brown = mix(vec3(0.25, 0.115, 0.045), vec3(0.165, 0.105, 0.05), tone) * (0.25 + 1.15 * top);
  vec3 green = natural * (0.55 + 0.7 * top);
  // Close enough to tell crowns apart, each one is brown, green or gone; further away the parts are mixed.
  float r = mix(0.5, k.z, detail);
  float isBrown = mix(burn.r, 1.0 - smoothstep(burn.r - 0.06, burn.r + 0.06, r), detail);
  float isGreen = mix(burn.g, (1.0 - isBrown) * (1.0 - smoothstep(burn.r + burn.g - 0.06, burn.r + burn.g + 0.06, r)), detail);
  float cover = clamp(isBrown + isGreen, 0.0, 1.0) * mix(1.0, smoothstep(0.02, 0.22, top), detail);
  return vec4((brown * isBrown + green * isGreen) / max(isBrown + isGreen, 1e-3), cover);
}
`;

/** After today's burnt ground. With a coloured layer or the plain ground on, today's stays: the layers must read as in their keys. */
const CALL = /* glsl */ `
      if (uBurntOn + uLeftOn > 0.5 && uOverlayScale.z < 0.5 && uPlainBase < 0.5) {
        float gbPxm = uPixelMetres * vDist;
        vec4 gbBurn = textureLod(uBurn, fuv, 0.0);
        vec2 gbSun = uSunDir.y > 0.0 ? vec2(uSunDir.x, -uSunDir.z) * min(1.0, uSunI) : vec2(0.0);
        vec3 gbGlow = emit;
        if (uBurntOn > 0.5) {
          float gbSoil = (1.0 - smoothstep(0.9, 1.9, slope)) * (1.0 - 0.85 * rock);
          // On a steep face the pattern is laid on from the side, or it would run down in long streaks. The change from one side to another is uneven, so no line is seen.
          vec2 gbP = p;
          float gbEdge = gbNoise(p / 6.0) - 0.5;
          // The face that is really drawn decides: beside a cliff the smoothed slope can point another way.
          if (max(slope, 0.6 * length(gbFace.xy) / max(abs(gbFace.z), 1e-6)) > 1.0 + 0.3 * gbEdge) {
            gbP = abs(gbFace.x) > abs(gbFace.y) * (1.0 + 0.5 * gbEdge) ? vec2(p.y, vZ) : vec2(p.x, vZ);
            gbSun = vec2(0.0);
          }
          vec3 gbC = gbGround(gbP, dt, gbBurn, gbPxm, uBurnBand, gbSun, gbSoil, gbGlow);
          gbC = mix(gbC, gbNatural * 0.3, 0.7 * smoothstep(0.3, 0.9, rock)); // rock keeps its bands under the soot
          gbGlow *= 0.35 + 0.65 * fw;
          col = mix(gbBefore, gbC * (light * 0.95 + glowLight + 0.02) * 1.15, smoothstep(0.0, 45.0, dt));
        }
        if (uLeftOn > 0.5) {
          vec3 gbWay = normalize(cameraPosition - vec3(p.x, vZ * uVex, -p.y));
          vec4 gbK = gbCrowns(p, gbBurn, gbNatural, gbPxm);
          gbK.w *= max(smoothstep(0.7, 2.4, gbPxm), smoothstep(0.80, 0.97, gbWay.y)) * smoothstep(90.0, 700.0, dt);
          col = mix(col, gbK.rgb * (light + glowLight), gbK.w);
          gbGlow *= 1.0 - 0.75 * gbK.w;
        }
        emit = gbGlow;
      }
`;

/** The places in today's text. Each must be there once: a test and the first use both check it. */
const BEFORE_MAIN = 'void main() {\n  vec2 p = vLocal;';
const NATURAL = 'float rockAo = 1.0;';
const START = 'burntMask = 1.0;\n';
const END = 'emit += vec3(0.8, 0.08, 0.01) * smoulder * smoothstep(0.68, 0.95, fsNoise(p / 3.0 + uClock * 0.4)) * 0.9;\n';

/** Today's text of the ground shader with the burnt ground of this folder in it. */
export function burntGroundText(today: string): string {
  const text = today.replace(/\r\n/g, '\n');
  for (const place of [BEFORE_MAIN, NATURAL, GROUND_LIT, START, END]) if (text.split(place).length !== 2) throw new Error(`The shader of the ground has changed: "${place.trim()}" is not there once.`);
  return text
    .replace(BEFORE_MAIN, () => PARTS + GROUND_LIGHT + BEFORE_MAIN)
    .replace(GROUND_LIT, () => GROUND_LIT_NEW)
    .replace(NATURAL, () => `vec3 gbNatural = base;\n  vec3 gbFace = cross(vec3(dFdx(p), dFdx(vZ)), vec3(dFdy(p), dFdy(vZ)));\n  ${NATURAL}`)
    .replace(START, () => `${START}      vec3 gbBefore = col;\n`)
    .replace(END, () => END + CALL);
}
