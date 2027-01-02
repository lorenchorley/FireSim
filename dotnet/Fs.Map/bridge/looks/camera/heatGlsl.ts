/** H20 [heat camera] and J19 [heat lens]: the small picture of the heat, and the colours that show it. Heat goes from 0 (cold) to 1; it is not a temperature. */
import { FLAME_READ, GROUND_READ, NOISE_READ } from '../fieldsGlsl';
import type { FlameStyle } from '../volume/flameStyles';
import { flamesGlsl } from '../volume/marchGlsl';
import { VIEW_GLSL } from '../viewGlsl';
import { FIRE_READ } from './fireRead';

/**
 * G2 [painted flames] gives each stroke one of four paints, by chance: as heat that would say something wrong. There the heat follows the
 * height in the flame alone, hot below and cooler above, as in G3.
 */
const PAINT_HEAT = 'heat = 1.02 - 0.62 * clamp((q.z - ground) / tall, 0.0, 1.4);';
/** A step inside the flames, as a part of their height: strokes are thin, longer steps would miss some. */
const STEP: Readonly<Record<FlameStyle, string>> = { g4: '0.09', h5: '0.09', g3: '0.09', g2: '0.06' };

/** The shape of the flames is that of the style in use: in the lens and beside it the same flame stands. */
export const heatFrag = (style: FlameStyle): string => /* glsl */ `
${VIEW_GLSL}
${NOISE_READ}
${GROUND_READ}
${FLAME_READ}
${FIRE_READ}
uniform vec2 uLowSize;
uniform vec2 uFullSize;
uniform bool uFires;             // the simulation has flames now
uniform float uCrowns;           // H1 and J1, as in the flames of the picture
uniform float uRanks;
uniform vec3 uLens;              // place in the view, radius in heights of the view; radius 0: the whole view
out vec4 result;
${flamesGlsl(style)}
vec3 placeAt(vec2 uv, out float dist) { vec3 way = viewRay(uv, texelFetch(uDepth, ivec2(clamp(uv, vec2(0.0), vec2(0.9999)) * uFullSize), 0).r, dist); return uCameraPlace + way * dist; }

/** Heat of ground, rock and plants. */
float heatOf(vec3 p, vec3 n, float dist) {
  // Far away the drawn ground is coarser than the height picture: there plants are not told apart.
  float plant = smoothstep(1.0, 3.0, p.z - groundAt(p.xy)) * (1.0 - smoothstep(900.0, 2200.0, dist));
  float close = 1.0 - smoothstep(150.0, 900.0, dist);
  float broad = textureLod(uNoise, p / 260.0, 0.0).g - 0.5, fine = textureLod(uNoise, p.yzx / 23.0, 0.0).g - 0.5;
  float h = mix(0.25, 0.20, plant) - 0.05 * uNight + 0.11 * (1.0 - uNight) * max(dot(n, uToSun), 0.0) + 0.08 * broad + 0.07 * close * fine;
  // Plants and ground close to the flames are warmed by them.
  if (uFires) h += 0.13 * exp(-max(freeAround(p.xy), 0.0) / 16.0);
  bool whole;
  float since = uTime - fireCame(p.xy, whole);
  if (since > 0.0) {
    vec2 uv = (p.xy - uFirePlace.xy) / uFirePlace.zw;
    ivec2 size = textureSize(uFireBytes, 0);
    vec2 at = uv * vec2(size) - 0.5, part = fract(at);
    float tall = 0.0, burning = 0.0;
    for (int k = 0; k < 4; k++) {
      ivec2 o = ivec2(k & 1, k >> 1);
      vec4 b = texelFetch(uFireBytes, clamp(ivec2(floor(at)) + o, ivec2(0), size - 1), 0);
      float w = (o.x == 1 ? part.x : 1.0 - part.x) * (o.y == 1 ? part.y : 1.0 - part.y);
      tall += w * b.a * 63.75;
      burning += w * (abs(b.r * 255.0 - 1.0) < 0.5 ? 1.0 : 0.0);
    }
    // Ground cools behind the front: fast at first, then for hours.
    float strong = clamp(0.35 + tall / 9.0, 0.35, 1.0), patches = 0.6 + 0.8 * textureLod(uNoise, p / 61.0, 0.0).g;
    float warm = strong * patches * (0.26 * exp(-since / 240.0) + 0.15 * exp(-since / 2400.0) + 0.07 * exp(-since / 14400.0));
    // Cells that the simulation still counts as burning: spots of glowing wood under the ash.
    float spots = smoothstep(0.60, 0.74, textureLod(uNoise, p / 37.0 + 0.31, 0.0).g + 0.25 * close * fine) + 0.35 * smoothstep(0.52, 0.66, textureLod(uNoise, p.yxz / 110.0, 0.0).g);
    h += (warm + 0.50 * burning * min(spots, 1.0) * exp(-since / 5400.0)) * (1.0 - 0.55 * plant);
  }
  return h;
}

void main() {
  vec2 uv = (floor(gl_FragCoord.xy) + 0.5) / uLowSize;
  if (uLens.z > 0.0 && length((uv - uLens.xy) * vec2(uFullSize.x / uFullSize.y, 1.0)) > uLens.z * 1.05) { result = vec4(0.0); return; }
  float dist;
  vec3 ro = uCameraPlace, rd = viewRay(uv, texelFetch(uDepth, ivec2(uv * uFullSize), 0).r, dist), p = ro + rd * dist;
  float h;
  if (dist < SKY) {
    // The slope from the places beside: on each side the nearer one, so that an edge does not count as a slope.
    vec2 o = 1.0 / uLowSize;
    float d0, d1;
    vec3 a = placeAt(uv + vec2(o.x, 0.0), d0), b = placeAt(uv - vec2(o.x, 0.0), d1);
    vec3 dx = abs(d0 - dist) < abs(d1 - dist) ? a - p : p - b;
    a = placeAt(uv + vec2(0.0, o.y), d0);
    b = placeAt(uv - vec2(0.0, o.y), d1);
    vec3 n = cross(dx, abs(d0 - dist) < abs(d1 - dist) ? a - p : p - b);
    n = length(n) > 0.0 ? normalize(n) : vec3(0.0, 0.0, 1.0);
    h = mix(heatOf(p, n, dist), 0.15, 1.0 - exp(-dist / 9000.0));
  } else h = 0.05 + 0.09 * exp(-9.0 * max(rd.z, 0.0));

  if (uFires) {
    float t = 0.0, end = min(dist, 2.0e4), through = 1.0, sum = 0.0;
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    for (int i = 0; i < 100; i++) {
      if (t >= end || through < 0.04) break;
      vec3 q = ro + rd * t;
      float highest = max(uTallest, t * uLeastAngle) * 1.6, gap = freeAround(q.xy) - (t * uLeastAngle > uTallest ? uLeanMost : leanNear) * 0.85 * highest, ground = 0.0;
      if (gap <= 0.0) {
        ground = groundAt(q.xy);
        gap = (q.z - ground - highest) * 0.6;
      }
      if (gap > 0.0) { t += max(gap, 0.5) * (0.85 + 0.15 * jitter); continue; }
      float heat, tall, leap, g = flame(q, ground, t, heat, tall, leap);
      ${style === 'g2' ? PAINT_HEAT : ''}
      float way = (g > 0.0 ? ${STEP[style]} * tall : leap) * (i == 0 ? jitter : 1.0) + 0.002 * t + 0.03;
      way = min(way, max((end - t) * 0.6, 0.05 * tall));
      float stop = 1.0 - exp(-g * 5.5 / tall * way);
      sum += through * stop * (0.56 + 0.44 * clamp(heat, 0.0, 1.0));
      through *= 1.0 - stop;
      t += way;
    }
    h = h * through + sum;
  }
  result = vec4(clamp(h, 0.0, 1.0), 0.0, 0.0, 1.0);
}
`;

/**
 * The colours of the scale, as the screen shows them: grey to white is cool to warm, the hottest parts are yellow, orange and white, as
 * on the camera of a crew. The same scale is in ViewKey.razor. Whatever the map drew before is replaced, so exposure cannot change it.
 */
export const HEAT_GLSL = /* glsl */ `
uniform bool uHeatOn;
uniform sampler2D uHeat;
uniform vec3 uHeatLens;
uniform vec3 uHeatView;          // width through height of the view, lines of the heat picture, number of the grain picture
float heatHash(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yzx + 33.33); return fract((p.x + p.y) * p.z); }
vec3 heatColour(float h) {
  vec3 c = vec3(0.90, 0.96, 1.0) * pow(h, 1.25);
  c = mix(c, vec3(1.0, 0.83, 0.32), smoothstep(0.55, 0.68, h));
  c = mix(c, vec3(1.0, 0.50, 0.10), smoothstep(0.66, 0.78, h));
  return mix(c, vec3(1.0, 0.97, 0.90), smoothstep(0.80, 0.96, h));
}
vec3 heatFinish(vec3 c, vec2 uv) {
  if (!uHeatOn) return c;
  vec2 e = (uv - uHeatLens.xy) * vec2(uHeatView.x, 1.0);
  float r = uHeatLens.z > 0.0 ? length(e) / uHeatLens.z : 0.0, soft = 0.0022 / max(uHeatLens.z, 0.01);
  if (r < 1.0) {
    float h = textureLod(uHeat, uv, 0.0).r + 0.022 * (heatHash(vec3(floor(uv * vec2(uHeatView.x, 1.0) * uHeatView.y), uHeatView.z)) - 0.5);
    vec3 shown = heatColour(clamp(h, 0.0, 1.0));
    vec2 q = abs(e);
    if (max(q.x, q.y) < 0.022 && max(q.x, q.y) > 0.007 && min(q.x, q.y) < 0.0012) shown = vec3(0.35, 1.0, 0.55);
    c = mix(c, toLinear(shown), uHeatLens.z > 0.0 ? 1.0 - smoothstep(1.0 - 2.0 * soft, 1.0, r) : 1.0);
  }
  if (uHeatLens.z > 0.0) {
    c *= 1.0 - 0.45 * exp(-pow((r - 1.02) / 0.05, 2.0)) * step(1.0, r);
    c = mix(c, vec3(0.84, 0.88, 0.90), 1.0 - smoothstep(0.010, 0.010 + 2.0 * soft, abs(r - 1.0)));
  }
  return c;
}
`;
