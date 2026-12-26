/**
 * The shaders of the embers: a glowing head with a short tail for each simulated ember in the air (G12), the larger ember that lit a
 * new fire (H11), and the marks on the ground (H11, J9). All movement is worked out here, from numbers that change only with a snapshot.
 * Every texture is read with an explicit level. Colours: 1 is yellow white, 0.5 orange, 0.2 dark red.
 */
import { AHEAD_S } from './emberPaths';
import { NEW_FOR_S } from './smallFires';
import { SMOKE_READ } from '../fieldsGlsl';
import { DARKNESS, MOST } from '../volume/smokeField';
import { VIEW_GLSL } from '../viewGlsl';

const f = (n: number): string => n.toFixed(5);

/** As the volume look draws it (FULL_FROM in volume/marchGlsl.ts is not exported): smoke near the eye is thinner. A test compares. */
export const SMOKE_NEAR_EYE = 'mix(uSmokeNear, 1.0, smoothstep(80.0, 700.00000, t))';

/** What the vertex shaders share: the place on the screen, and how much light comes through the simulated smoke in front of it. */
const COMMON = /* glsl */ `
${VIEW_GLSL}
${SMOKE_READ}
uniform mat4 viewMatrix;
uniform mat4 projectionMatrix;
uniform vec2 uScreen;            // pixels
uniform float uPxPerRad;
uniform float uDot;              // pixels of the picture for one point of the screen
uniform bool uSmokeHides;        // the smoke with volume is drawn
const vec4 NOWHERE = vec4(2.0, 2.0, 2.0, 1.0);

vec4 onScreen(vec3 p) { return projectionMatrix * (viewMatrix * vec4(p.x, p.z * uVex, -p.y, 1.0)); }
float farAway(vec3 p) { vec3 d = p - uCameraPlace; d.z *= uVex; return length(d); }
/** The same thickness as the smoke with volume, without its billows: those are the shape of the drawing. */
float throughSmoke(vec3 p) {
  if (!uSmokeHides) return 1.0;
  float len = farAway(p), sum = 0.0, above;
  for (int i = 0; i < 14; i++) {
    float part = (float(i) + 0.5) / 14.0, t = part * len;
    vec4 s = smokeRead(mix(uCameraPlace, p, part), above);
    float amount = mix(s.r * s.r, s.g * s.g, uSmokeMix) * ${f(MOST)};
    float shape = 1.0 - exp(-1.7 * amount);
    sum += (smoothstep(0.0, 0.42, shape * 1.08 - 0.40) * (0.35 + 0.65 * shape) * max(1.0, amount) + 0.05 * amount) * ${SMOKE_NEAR_EYE};
  }
  return exp(-sum * len / 14.0 * ${f(DARKNESS)});
}
`;

/** Puts the four corners of a head with its tail on the screen. */
const PUT = /* glsl */ `
in vec3 position;
out vec2 vAt;                    // pixels from the head: along the tail, across
flat out float vTail;            // length of the tail (pixels)
flat out float vSize;            // radius of the head (pixels)
flat out float vHeat;
flat out float vShow;
flat out float vTurn;             // how the ember lies now
void put(vec3 head, vec3 tail, float metres, float least, float most, float heat, float show) {
  gl_Position = NOWHERE; vAt = vec2(0.0); vTail = 0.0; vSize = 1.0; vHeat = heat; vShow = 0.0; vTurn = 0.0;
  vec4 a = onScreen(head), b = onScreen(tail);
  if (show <= 0.002 || a.w < 1.0) return;
  if (b.w < 0.5) b = a;
  vec2 half2 = uScreen * 0.5, h = a.xy / a.w * half2, way = b.xy / b.w * half2 - h;
  vSize = clamp(metres * uPxPerRad / a.w, least * uDot, most * uDot);
  float len = length(way);
  vec2 along = len > 0.01 ? way / len : vec2(1.0, 0.0);
  vTail = min(len, 16.0 * vSize);
  float room = 5.0 * vSize;
  vAt = vec2(position.x < 0.0 ? -room : vTail + room, position.y * room);
  gl_Position = vec4((h + along * vAt.x + vec2(-along.y, along.x) * vAt.y) / half2 * a.w, a.z, a.w);
  vShow = show * throughSmoke(head) * (1.0 - 0.7 * fogPart(farAway(head)));
}
`;

export const EMBER_VERT = /* glsl */ `
${COMMON}
${PUT}
in vec4 aNow;                    // place, temperature
in vec3 aNowWay;                 // m/s
in vec3 aNowTurn;                // m/s2
in vec4 aOld;
in vec3 aOldWay;
in vec3 aOldTurn;
in vec2 aLife;                   // drawn seconds of one flight, offset
uniform float uSwitch;
const float TAU = 6.2831853;
vec3 placeAt(vec3 seed, vec3 way, vec3 turn, float s, float age, float speed) {
  vec3 p = seed + way * s + 0.5 * turn * s * s;
  // The small turns of the air, about a fifth of the wind: decoration, no two embers alike.
  float k = aLife.y * 7.0, own = 0.8 + 0.5 * fract(k * 3.7);
  return p + (0.3 + 0.045 * length(way) * speed) * own * vec3(sin(age * 3.1 * own + k), sin(age * 2.6 * own + 2.0 * k), 0.7 * sin(age * 4.3 * own + 3.0 * k));
}
void main() {
  float begun = floor((uClock + aLife.y) / aLife.x) * aLife.x - aLife.y, age = uClock - begun;
  bool fresh = begun >= uSwitch;
  vec4 seed = fresh ? aNow : aOld;
  vec3 way = fresh ? aNowWay : aOldWay, turn = fresh ? aNowTurn : aOldTurn;
  if (seed.w <= 0.0) { put(uCameraPlace, uCameraPlace, 0.1, 1.0, 1.0, 0.0, 0.0); return; }
  // Near the eye the flight is slower, or nobody could follow it.
  float speed = clamp(farAway(seed.xyz) / 55.0, 1.5, 12.0);
  // Few large ones, many small ones; the large ones leave the longer tail.
  float kind = fract(aLife.y * 37.0), size = 0.55 + 1.35 * kind * kind * kind, trail = 0.07 + 0.09 * fract(aLife.y * 91.0) + 0.05 * size;
  float s = min((age - 0.2 * aLife.x) * speed, ${f(AHEAD_S * 1.5)}), back = min(s, (age - 0.2 * aLife.x - trail) * speed);
  vec3 head = placeAt(seed.xyz, way, turn, s, age, speed), tail = placeAt(seed.xyz, way, turn, back, age - trail, speed);
  float heat = clamp(seed.w * (0.86 + 0.12 * fract(aLife.y * 53.0)) - 0.16 * (age / aLife.x - 0.2), 0.16, 1.0);
  float show = smoothstep(0.0, 0.25, age) * (1.0 - smoothstep(aLife.x - 0.4, aLife.x, age));
  // From far away they are all as small as a point: then the brightness tells them apart.
  show *= mix(1.0, 0.35 + 0.65 * kind, smoothstep(250.0, 1200.0, farAway(head)));
  put(head, tail, 0.20 * size, 0.85 + 0.45 * size, 6.0, heat, show);
  vTurn = aLife.y * 20.0 + age * (1.5 + 3.0 * kind);
}
`;

/** The ember that lit a fire: its flight is shown again and again while the fire is new. */
export const FLIGHT_VERT = /* glsl */ `
${COMMON}
${PUT}
in vec4 aFrom;                   // start, rise over the straight way
in vec4 aTo;                     // landing place, drawn seconds
in vec4 aWhen;                   // offset, period, time the fire began
vec3 placeAt(float u) {
  float w = pow(u, 0.65);
  vec3 p = mix(aFrom.xyz, aTo.xyz, u) + vec3(0.0, 0.0, aFrom.w * 4.0 * w * (1.0 - w));
  float sway = 4.0 * u * (1.0 - u), k = aWhen.x * 9.0;
  return p + sway * vec3(2.5 * sin(u * 7.0 + k), 2.5 * sin(u * 9.0 + 2.0 * k), 1.5 * sin(u * 13.0 + k));
}
void main() {
  float age = mod(uClock + aWhen.x, aWhen.y), u = age / aTo.w, since = uTime - aWhen.z;
  float show = smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(1.0, 1.0 + 0.5 / aTo.w, u)) * step(0.0, since) * (1.0 - smoothstep(${f(NEW_FOR_S - 60)}, ${f(NEW_FOR_S)}, since));
  put(placeAt(clamp(u, 0.0, 1.0)), placeAt(clamp(u - 0.09, 0.0, 1.0)), 0.55, 2.9, 11.0, 1.0 - 0.40 * clamp(u, 0.0, 1.0), show);
}
`;

const HEAT = /* glsl */ `
vec3 heatColour(float h) { return vec3(1.7, 0.06, 0.01) * smoothstep(0.02, 0.70, h) + vec3(0.0, 0.70, 0.0) * smoothstep(0.22, 1.0, h) + vec3(0.0, 0.0, 0.20) * smoothstep(0.62, 1.1, h); }
`;

/** Glow, tail and body one over the other: an ember must stay orange before a bright sky, so nothing is only added. */
export const EMBER_FRAG = /* glsl */ `
${VIEW_GLSL}
in vec2 vAt;
flat in float vTail;
flat in float vSize;
flat in float vHeat;
flat in float vShow;
flat in float vTurn;
uniform float uDot;
out vec4 result;
${HEAT}
void over(inout vec4 c, vec3 colour, float a) { a = clamp(a, 0.0, 1.0); c = vec4(toScreen(colour) * a, a) + c * (1.0 - a); }
void main() {
  if (vShow <= 0.0) discard;
  float s = clamp(vAt.x / max(vTail, 0.001), 0.0, 1.0), d = length(vec2(vAt.x - s * vTail, vAt.y)), head = length(vAt);
  // Near the eye it is a flake that turns, hot in the middle and darker at its edge; from afar a point.
  float near = smoothstep(1.6, 4.0, vSize / uDot), cs = cos(vTurn), sn = sin(vTurn);
  vec2 q = vec2(cs * vAt.x + sn * vAt.y, cs * vAt.y - sn * vAt.x);
  q.y *= 1.0 + near * (1.1 + 0.6 * sin(vTurn * 1.7));
  float flake = length(q + near * 0.18 * vSize * vec2(sin(q.y / vSize * 3.0 + vTurn), 0.0)) / vSize;
  vec4 c = vec4(0.0);
  over(c, vec3(1.7, 0.42, 0.04) * (0.35 + 0.65 * vHeat), max(exp(-head / (vSize * 1.5)) - 0.036, 0.0) * (0.45 + 0.35 * uNight) * (0.3 + 0.7 * vHeat));
  over(c, heatColour(vHeat * (0.92 - 0.45 * s)), (1.0 - smoothstep(vSize * 0.15, vSize * (1.15 - 0.85 * s), d)) * (1.0 - s) * 0.85);
  over(c, heatColour(vHeat * (1.08 - 0.42 * near * smoothstep(0.2, 0.95, flake))) * 1.1, 1.0 - smoothstep(mix(0.55, 0.45, near), 1.2, flake));
  result = c * vShow;
}
`;

/** A square on the screen round a place on the ground; the shader of the pixels finds what stands there from the depth of the picture. */
export const MARK_VERT = /* glsl */ `
${COMMON}
in vec3 position;
in vec4 aFrom;                   // place and size at the start of the shown time
in vec4 aTo;                     // the same at its end
in vec4 aWhen;                   // shine at the start and the end, time the fire began, kind
uniform float uPart;             // how far the shown time is between the two
uniform bool uLandings;
uniform bool uLights;
flat out vec4 vPlace;
flat out float vShine;
flat out float vLight;
flat out float vReach;
flat out float vSeed;
void main() {
  gl_Position = NOWHERE;
  vPlace = mix(aFrom, aTo, uPart); vLight = aWhen.w; vSeed = fract(aWhen.z * 0.137);
  float since = uTime - aWhen.z, dist = farAway(vPlace.xyz);
  bool light = vLight > 0.5;
  vShine = light ? mix(aWhen.x, aWhen.y, uPart) * smoothstep(0.0, 20.0, since) : smoothstep(0.0, 8.0, since) * (1.0 - smoothstep(${f(NEW_FOR_S * 0.4)}, ${f(NEW_FOR_S)}, since));
  // From far away the landing place is drawn larger than it is, so that it can be seen.
  if (!light) vPlace.w = max(vPlace.w, 4.5 * uDot * dist / uPxPerRad);
  vReach = light ? vPlace.w * 2.2 + 70.0 : vPlace.w * 8.0;
  if (vShine <= 0.0 || !(light ? uLights : uLandings)) return;
  vShine *= throughSmoke(vPlace.xyz) * (1.0 - 0.7 * fogPart(dist));
  if (vShine < 0.004) return;
  vec4 c = onScreen(vPlace.xyz);
  if (dist < vReach * 1.4) { gl_Position = vec4(position.xy, 0.0, 1.0); return; }
  if (c.w < 1.0) return;
  gl_Position = vec4(c.xy / c.w + position.xy * vReach * 1.15 * uPxPerRad / c.w / (uScreen * 0.5), 0.0, 1.0);
}
`;

export const MARK_FRAG = /* glsl */ `
${VIEW_GLSL}
uniform vec2 uScreen;
flat in vec4 vPlace;
flat in float vShine;
flat in float vLight;
flat in float vReach;
flat in float vSeed;
out vec4 result;
float dots(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float grain(vec2 p) {
  vec2 i = floor(p), q = p - i; q = q * q * (3.0 - 2.0 * q);
  return mix(mix(dots(i), dots(i + vec2(1.0, 0.0)), q.x), mix(dots(i + vec2(0.0, 1.0)), dots(i + vec2(1.0, 1.0)), q.x), q.y);
}
void main() {
  vec2 uv = gl_FragCoord.xy / uScreen;
  float dist;
  vec3 way = viewRay(uv, textureLod(uDepth, uv, 0.0).r, dist);
  if (dist >= SKY) discard;
  vec3 v = uCameraPlace + way * dist - vPlace.xyz;
  float d = length(vec3(v.xy, max(abs(v.z) - 12.0, 0.0)));
  if (d > vReach) discard;
  vec3 base = toLinear(textureLod(uPicture, uv, 0.0).rgb), add;
  // What the light falls on: at night the picture of the ground is nearly black, and flames are not lit by their own light.
  vec3 ground = min(base + 0.02 + 0.05 * uNight, vec3(0.30)) * (1.0 - smoothstep(0.35, 0.8, base.r));
  // Slow: one breath in about four seconds, and never dark.
  float breath = 0.88 + 0.12 * sin(uClock * 1.6 + vSeed * 40.0), edge = 1.0 - smoothstep(0.55, 1.0, d / vReach);
  if (vLight > 0.5) {
    float x = max(d - vPlace.w, 0.0) / (14.0 + 0.45 * vPlace.w);
    add = ground * vec3(1.0, 0.36, 0.08) * (0.7 + 2.6 * uNight) * breath * edge / (1.0 + x * x);
  } else {
    vec2 q = v.xy + vSeed * 50.0;
    float w = d / vPlace.w + 0.6 * (grain(q * 1.1) - 0.5), bed = 1.0 - smoothstep(0.55, 1.0, w), bits = smoothstep(0.35, 0.75, grain(q * 3.7));
    bits = mix(bits, 0.7, smoothstep(3.0, 9.0, vPlace.w));
    add = mix(vec3(1.9, 0.28, 0.02), vec3(3.4, 1.25, 0.18), bits) * bed * (0.35 + 0.65 * bits) * breath + ground * vec3(1.6, 0.55, 0.11) * (1.0 + 1.5 * uNight) * edge / (1.0 + d * d / (vPlace.w * vPlace.w * 6.0));
  }
  result = vec4((toScreen(base + add * vShine) - toScreen(base)), 0.0);
}
`;
