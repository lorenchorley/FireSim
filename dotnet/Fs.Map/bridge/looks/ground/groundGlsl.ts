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
uniform float uAfterOn;    // H17
uniform float uWet;        // J13: how wet the simulated rain has made burnt ground (wetField.ts), 0 while it is off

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

/** Colour and light of glowing wood, 0 dull to 1 white-orange: green and blue go out first when it cools, as in a hot body. */
vec3 gbEmber(float k) { return vec3(1.45, 0.60, 0.17) * pow(vec3(clamp(k, 0.0, 1.15)), vec3(1.5, 2.9, 4.8)); }
/** Lumps of charcoal: 1 in the narrow cracks between them, broken off here and there. px: size of a pixel; a crack is never drawn thinner, but weaker. */
float gbCracks(vec2 p, float wide, float px) {
  float w = max(wide, 1.5 * px);
  return wide / w * (1.0 - smoothstep(0.25 * w, w, gbCells(p).y)) * smoothstep(0.30, 0.62, gbNoise(p * 0.8 + 21.0));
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
  float white = mix(0.22 * gone, smoothstep(at - 0.10, at + 0.22, 0.45 * n1 + 0.27 * n2 + 0.20 * n3 + 0.06 * n4 + 0.05 * n0), mix(0.35, 1.0, mid));
  // Ash lies thin and in flakes: char shows through, more at the rim of a patch than in its middle.
  float flakes = 0.5;
  if (fine > 0.0) flakes = mix(0.5, 0.55 * gbNoise(p * 8.5 + 3.0) + 0.45 * gbNoise(p * 31.0), fine);
  white *= mix(1.0, smoothstep(0.52 - 0.55 * white, 1.02 - 0.55 * white, flakes), 0.85 * fine);
  vec3 ashy = mix(vec3(0.19, 0.175, 0.16), vec3(0.31, 0.305, 0.30), n3) * (0.72 + 0.5 * n4);
  c = mix(c, ashy, white * settled * soil * 0.85);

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
      c = mix(c, vec3(0.36, 0.35, 0.335) * (0.7 + 0.5 * n4), 0.7 * fine * settled * smoothstep(0.30, 0.62, flakes + 0.12) * (1.0 - smoothstep(0.0, 0.7, d + 1.1 * (n2 - 0.3) + 0.5 * (n3 - 0.5))));
      float wood = fine * (1.0 - smoothstep(-0.02, 0.02, d));
      // Hours later some logs have burnt away: their shape lies there in white ash.
      if (h < 0.33) {
        float away = uAfterOn * smoothstep(7200.0, 18000.0, dt);
        c = mix(c, vec3(0.46, 0.455, 0.45) * (0.62 + 0.45 * n4 + 0.25 * n3), 0.95 * away * fine * (1.0 - smoothstep(0.0, 0.22, d + 0.22 * (n3 - 0.4) + 0.10 * (n4 - 0.5))));
        wood *= 1.0 - away;
      }
      if (wood > 0.0) {
        float side = clamp(across / r, -1.0, 1.0);
        float lit = clamp(0.62 + 0.75 * side * dot(vec2(-way.y, way.x), sunWay), 0.15, 1.5);
        vec3 crack = gbCells(vec2(along * 7.0, side * 1.6));
        c = mix(c, mix(vec3(0.03, 0.027, 0.026), vec3(0.17, 0.165, 0.16), smoothstep(0.5, 0.95, n4)) * lit, wood);
        // Hottest at the ends, where the air comes in from three sides.
        float end = smoothstep(half1 - 0.45, half1 + 0.05, abs(along));
        logHeat = wood * (1.0 - smoothstep(0.02, 0.14, crack.y)) * max(smoothstep(0.45, 0.72, gbNoise(p * 1.7)), end * smoothstep(0.25, 0.5, n4));
      }
    }
    // Small relief: a side of a lump that looks at the sun is lighter.
    float e = 0.06;
    vec2 g = vec2(gbNoise((p + vec2(e, 0)) * 4.3), gbNoise((p + vec2(0, e)) * 4.3)) - n3;
    c *= mix(1.0, clamp(1.0 - 2.6 * dot(g, sunWay) / (e * 4.3), 0.35, 1.7), fine * 0.55);
  }

  // Glow. How much of the ground glows, and where, is the same at every distance: beds behind the front, later spots, fewer as it dies down.
  float breath = 0.8 + 0.2 * sin(uMove * 1.1 + 6.28 * n1);
  float bed = smoothstep(0.40, 0.72, 0.55 * n2 + 0.45 * n3) * young * young;
  float spots = smoothstep(0.80 - 0.18 * ember, 0.93, gbNoise(p / 3.1 + 9.0)) * ember;
  spots = mix(0.10 * ember * ember, spots, 1.0 - smoothstep(3.0, 9.0, pxm));
  float hot = (bed + 0.8 * spots) * (0.15 + 0.85 * soil);
  // Some metres away: points and short lines. Close: only the cracks between lumps of charcoal glow, in two sizes, with a dark crust and thin ash over most of them.
  float grain = 1.0;
  if (mid > 0.0 && hot > 0.004) {
    vec3 v = gbCells(p * 1.9 + 1.3 * n2);
    float line = (1.0 - smoothstep(0.03, 0.20, v.y)) * smoothstep(0.35, 0.65, n2), point = smoothstep(0.60, 0.90, n3) * step(0.45, v.z);
    grain = mix(1.0, 1.7 * max(line, point), mid);
  }
  if (fine > 0.0 && hot > 0.004) {
    float crust = smoothstep(0.42, 0.70, gbNoise(p * 6.5 + 40.0));
    float cracks = max(gbCracks(p * 7.0 + 0.8 * n3, 0.16, pxm * 7.0), 0.75 * gbCracks(p * 19.0, 0.20, pxm * 19.0));
    grain = mix(grain, 1.9 * cracks * crust * (1.0 - 0.6 * flakes * settled), fine);
    // No ash lies light where it glows: a red light on pale ground would look like paint.
    c = mix(c, vec3(0.013, 0.011, 0.010) * (0.6 + 0.8 * n4), fine * smoothstep(0.05, 0.45, hot));
  }
  float heat = hot * grain + 1.1 * fine * logHeat * max(ember, young);
  // An ember stays hot while it lasts: with time there are fewer, not duller ones. Behind the front flames still lick over the bed.
  glow = gbEmber(pow(max(heat, 0.0), mix(0.5, 0.33, fine)) * (0.72 + 0.28 * young)) * breath * (0.7 + 0.6 * n4) * (1.0 + 0.6 * young);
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
      if ((uBurntOn + uLeftOn > 0.5 || uWet > 0.004) && uOverlayScale.z < 0.5 && uPlainBase < 0.5) {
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
          // Embers are much weaker than sunlit ground: the brighter the place, the less is seen of them. Flames right behind the front are not so weak.
          gbGlow /= 1.0 + 7.0 * dot(light, vec3(0.3, 0.59, 0.11)) * (1.0 - 0.8 * smoothstep(0.55, 1.0, 1.0 - dt / uBurnBand));
          col = mix(gbBefore, gbC * (light * 0.95 + glowLight + 0.02) * 1.15, smoothstep(0.0, 45.0, dt));
        }
        vec3 gbWay = normalize(cameraPosition - vec3(p.x, vZ * uVex, -p.y));
        if (uWet > 0.004) {
          float gbWet = uWet * smoothstep(0.0, 45.0, dt);
          // Water fills the soil, and pale ash most of all: it throws less light in all directions, and its smooth film mirrors the sky, the sun and the fire.
          float gbNear = 1.0 - smoothstep(0.1, 0.9, gbPxm);
          vec2 gbQ = mat2(0.8, 0.6, -0.6, 0.8) * p, gbLump = gbNear > 0.0 ? gbNear * (vec2(gbNoise(gbQ * 3.1), gbNoise(p * 7.3)) - 0.5) : vec2(0.0);
          vec3 gbN = normalize(n + vec3(gbLump.x, 0.0, gbLump.y) * 0.24);
          float gbFilm = gbWet * (0.25 + 0.75 * smoothstep(0.42, 0.72, gbNoise(p * 0.7 + 3.0))) * (1.0 - 0.6 * smoothstep(0.5, 1.4, slope));
          float gbMirror = min(0.03 + 0.97 * pow(1.0 - max(dot(gbN, gbWay), 0.0), 5.0), 0.45);
          float gbGlint = pow(max(dot(gbN, normalize(uSunDir + gbWay)), 0.0), 70.0) * (1.0 - 0.92 * shadow) * step(0.0, uSunDir.y);
          col = col * (1.0 - gbWet * (0.45 + 0.27 * smoothstep(0.06, 0.25, dot(col, vec3(1.0)) / max(dot(light + glowLight, vec3(1.0)), 0.02)))) + gbFilm * ((uSkyAmb * uAmbI / LIGHT_REF + 0.6 * glowLight) * gbMirror + 0.12 * uSunColour * uSunI / LIGHT_REF * gbGlint);
        }
        if (uLeftOn > 0.5) {
          float gbShare = max(smoothstep(0.7, 2.4, gbPxm), smoothstep(0.80, 0.97, gbWay.y)) * smoothstep(90.0, 700.0, dt);
          if (gbShare * (gbBurn.r + gbBurn.g) > 0.002) {
            vec4 gbK = gbCrowns(p, gbBurn, gbNatural, gbPxm);
            gbK.w *= gbShare;
            col = mix(col, gbK.rgb * (light + glowLight), gbK.w);
            gbGlow *= 1.0 - 0.75 * gbK.w;
          }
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
