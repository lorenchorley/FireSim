/**
 * The shaders of the embers: a glowing head with a short tail for each simulated ember in the air (G12), the larger ember that lit a
 * new fire (H11), and the marks on the ground (H11, J9), and fine embers that are decoration (G13, J8, J10). All movement is worked out here, from numbers that change only with a snapshot.
 * Every texture is read with an explicit level. Colours: 1 is yellow white, 0.5 orange, 0.2 dark red.
 */
import { AHEAD_S } from './emberPaths';
import { NEW_FOR_S } from './smallFires';
import { GROUND_READ, SMOKE_READ, SMOKE_THICK } from '../fieldsGlsl';
import { DARKNESS } from '../volume/smokeField';
import { VIEW_GLSL } from '../viewGlsl';

const f = (n: number): string => n.toFixed(5);

/** What the vertex shaders share: the place on the screen, and how much light comes through the simulated smoke in front of it. */
const COMMON = /* glsl */ `
${VIEW_GLSL}
${SMOKE_READ}
${SMOKE_THICK}
uniform mat4 viewMatrix;
uniform mat4 projectionMatrix;
uniform vec2 uScreen;            // pixels
uniform float uPxPerRad;
uniform float uDot;              // pixels of the picture for one point of the screen
uniform bool uSmokeHides;        // the smoke with volume is drawn
const vec4 NOWHERE = vec4(2.0, 2.0, 2.0, 1.0);

vec4 onScreen(vec3 p) { return projectionMatrix * (viewMatrix * vec4(p.x, p.z * uVex, -p.y, 1.0)); }
float farAway(vec3 p) { vec3 d = p - uCameraPlace; d.z *= uVex; return length(d); }
/** The same thickness as the smoke with volume, without its billows: those are the shape of the drawing. "tint" is what dark smoke does to the colour. */
float throughSmoke(vec3 p, out vec3 tint) {
  tint = vec3(1.0);
  if (!uSmokeHides) return 1.0;
  float len = farAway(p), sum = 0.0, above;
  vec3 back = vec3(0.0);
  for (int i = 0; i < 14; i++) {
    float part = (float(i) + 0.5) / 14.0;
    vec4 s = smokeRead(mix(uCameraPlace, p, part), above);
    float d = smokeThick(smokeAmount(s), SMOKE_PLAIN, smokeLies(above)) * smokeNearEye(part * len);
    sum += d;
    back += d * holdsBack(s.b);
  }
  float scale = len / 14.0 * ${f(DARKNESS)};
  tint = min(exp((sum - back) * scale), vec3(2.0));
  return exp(-sum * scale);
}
float throughSmoke(vec3 p) { vec3 tint; return throughSmoke(p, tint); }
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
flat out float vGlow;            // glow around it
flat out float vLong;             // more than 0: a strip
flat out vec3 vTint;
/** "least" and "most": radius in points of the screen; "longest": tail in points. A radius under 0.7 pixels is drawn as 0.7 and paler. */
void put(vec3 head, vec3 tail, float metres, float least, float most, float longest, float heat, float glow, float show) {
  gl_Position = NOWHERE; vAt = vec2(0.0); vTail = 0.0; vSize = 1.0; vHeat = heat; vShow = 0.0; vTurn = 0.0; vGlow = glow; vLong = 0.0; vTint = vec3(1.0);
  vec4 a = onScreen(head), b = onScreen(tail);
  if (show <= 0.002 || a.w < 1.0) return;
  if (b.w < 0.5) b = a;
  vec2 half2 = uScreen * 0.5, h = a.xy / a.w * half2, way = b.xy / b.w * half2 - h;
  float want = clamp(metres * uPxPerRad / a.w, least * uDot, most * uDot);
  vSize = max(want, 0.7);
  show *= want * want / (vSize * vSize);
  float len = length(way);
  vec2 along = len > 0.01 ? way / len : vec2(1.0, 0.0);
  vTail = min(len, longest * uDot);
  float room = (glow > 0.0 ? 5.0 : 1.3) * vSize + 0.5;
  vAt = vec2(position.x < 0.0 ? -room : vTail + room, position.y * room);
  gl_Position = vec4((h + along * vAt.x + vec2(-along.y, along.x) * vAt.y) / half2 * a.w, a.z, a.w);
  vShow = show * throughSmoke(head, vTint) * (1.0 - 0.7 * fogPart(farAway(head)));
}
`;

/** The short way of an ember (emberPaths.ts). */
const PATH = /* glsl */ `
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
  // The turns of the air: decoration, no two embers alike. Some fly nearly straight, some swing far out of the way of the wind.
  float k = aLife.y * 7.0, own = 0.7 + 0.8 * fract(k * 3.7), loose = fract(aLife.y * 61.0), pull = length(way);
  p += pull * s * 0.24 * (vec3(fract(k * 5.3), fract(k * 8.9), 0.7 * fract(k * 2.3)) - vec3(0.5, 0.5, 0.35));
  return p + (0.3 + (0.02 + 0.11 * loose * loose) * pull * speed) / own * vec3(sin(age * 3.1 * own + k), sin(age * 2.6 * own + 2.0 * k), 0.8 * sin(age * 3.9 * own + 3.0 * k));
}
`;

export const EMBER_VERT = /* glsl */ `
${COMMON}
${PUT}
${PATH}
void main() {
  float begun = floor((uClock + aLife.y) / aLife.x) * aLife.x - aLife.y, age = uClock - begun;
  bool fresh = begun >= uSwitch;
  vec4 seed = fresh ? aNow : aOld;
  vec3 way = fresh ? aNowWay : aOldWay, turn = fresh ? aNowTurn : aOldTurn;
  if (seed.w <= 0.0) { put(uCameraPlace, uCameraPlace, 0.1, 1.0, 1.0, 1.0, 0.0, 0.0, 0.0); return; }
  // Near the eye the flight is slower, or nobody could follow it.
  float far = farAway(seed.xyz), speed = clamp(far / 55.0, 1.5, 12.0);
  // Many fine ones, some larger, one in twenty a large flake. Light ones are quicker. A tail is what the eye keeps of the way, so it
  // is longer for a quick ember; a third of the larger ones tumble and leave nearly none.
  float kind = fract(aLife.y * 37.0), own = fract(aLife.y * 91.0);
  float size = kind < 0.72 ? mix(0.42, 0.75, kind / 0.72) : kind < 0.95 ? mix(0.8, 1.35, (kind - 0.72) / 0.23) : mix(1.9, 2.8, (kind - 0.95) / 0.05);
  bool tumbles = kind >= 0.72 && fract(aLife.y * 23.0) < 0.36;
  speed *= mix(1.45, 0.55, clamp(0.55 * own + 0.25 * size, 0.0, 1.0));
  float trail = tumbles ? 0.012 : 0.03 + 0.15 * own * own;
  float s = min((age - 0.2 * aLife.x) * speed, ${f(AHEAD_S * 1.5)}), back = min(s, (age - 0.2 * aLife.x - trail) * speed);
  vec3 head = placeAt(seed.xyz, way, turn, s, age, speed), tail = placeAt(seed.xyz, way, turn, back, age - trail, speed);
  float heat = clamp(seed.w * (0.86 + 0.12 * fract(aLife.y * 53.0)) - 0.16 * (age / aLife.x - 0.2), 0.16, 1.0);
  float show = smoothstep(0.0, 0.25, age) * (1.0 - smoothstep(aLife.x - 0.4, aLife.x, age));
  // From far away they are fine points: then the brightness tells them apart.
  float away = smoothstep(250.0, 1200.0, far);
  show *= mix(1.0, 0.45 + 0.55 * kind, away);
  put(head, tail, 0.17 * size, mix(0.55 + 0.45 * size, 0.40 + 0.28 * size, away), 7.0, 14.0 + 34.0 * own, heat, mix(1.0, 0.6, away), show);
  vTurn = aLife.y * 20.0 + age * (1.5 + 3.0 * kind);
}
`;

/**
 * Fine embers that are decoration (fineEmbers.ts): over the flames (uKind 0, G13), along the ground (1, J8), over an edge (2, J10).
 * Always smaller than the simulated ones, without a glow around them, and gone before they land.
 */
export const FINE_VERT = /* glsl */ `
${COMMON}
${GROUND_READ}
${PUT}
${PATH}
uniform int uKind;
void main() {
  float begun = floor((uClock + aLife.y) / aLife.x) * aLife.x - aLife.y, age = uClock - begun;
  bool fresh = begun >= uSwitch;
  vec4 seed = fresh ? aNow : aOld;
  vec3 way = fresh ? aNowWay : aOldWay, turn = fresh ? aNowTurn : aOldTurn;
  gl_Position = NOWHERE; vAt = vec2(0.0); vTail = 0.0; vSize = 1.0; vHeat = 0.0; vShow = 0.0; vTurn = 0.0; vGlow = 0.0; vLong = 0.0; vTint = vec3(1.0);
  float far = farAway(seed.xyz), gone = uKind == 0 ? 750.0 : uKind == 1 ? 550.0 : 2200.0;
  if (seed.w <= 0.0 || far > gone) return;
  float kind = fract(aLife.y * 37.0), own = fract(aLife.y * 91.0), size = 0.6 + 0.9 * kind * kind * kind;
  // Each flight begins a little elsewhere: the same ones do not come again and again.
  float again = fract(begun * 0.731 + aLife.y * 3.3);
  // On the ground only along the wind: they stay in their streams.
  seed.xy += uKind == 1 ? way.xy / max(length(way.xy), 0.1) * (again - 0.5) * 24.0 : (vec2(again, fract(again * 17.0)) - 0.5) * 14.0;
  float speed = clamp(far / 55.0, 1.5, uKind == 2 ? 5.0 : 3.5) * mix(0.65, 1.35, own), trail = 0.03 + 0.10 * own * own;
  float s = age * speed, before = max(age - trail, 0.0);
  float show = smoothstep(0.0, 0.2, age) * (1.0 - smoothstep(aLife.x * 0.6, aLife.x, age)) * (1.0 - smoothstep(0.45 * gone, gone, far));
  vec3 head, tail;
  if (uKind == 1) {
    // Rolling and hopping, slower than the wind; the tail lies on the ground too.
    way *= vec3(0.6, 0.6, 0.0); turn = vec3(0.0);
    head = placeAt(seed.xyz, way, turn, s, age, speed * 0.5); tail = placeAt(seed.xyz, way, turn, before * speed, before, speed * 0.5);
    float beat = 3.0 + 3.0 * own, high = 0.15 + 0.8 * kind * kind;
    head.z = groundAt(head.xy) + 0.3 + high * abs(sin(age * beat + aLife.y * 9.0));
    tail.z = groundAt(tail.xy) + 0.3 + high * abs(sin(before * beat + aLife.y * 9.0));
  } else {
    head = placeAt(seed.xyz, way, turn, s, age, speed); tail = placeAt(seed.xyz, way, turn, before * speed, before, speed);
    show *= smoothstep(0.5, 4.0, head.z - groundAt(head.xy));
  }
  if (show <= 0.002) return;
  float heat = clamp(seed.w - 0.35 * age / aLife.x, 0.12, 0.85);
  put(head, tail, 0.085 * size, (uKind == 0 ? 0.30 : 0.40) + 0.14 * size, 4.5, 10.0 + 24.0 * own, heat, 0.0, show);
  // Strips of bark among the leaves and twigs: seen only close up.
  vLong = kind > 0.6 ? 2.5 : 0.0;
  vTurn = aLife.y * 20.0 + age * (1.0 + 3.0 * own);
  if (uKind == 1 && gl_Position.w > 0.0) {
    // The drawn ground is a little coarser than the height that is read here: so they are taken as four metres nearer.
    vec4 n = onScreen(head + (uCameraPlace - head) * min(0.3, 4.0 / far));
    gl_Position.z = n.z / n.w * gl_Position.w;
  }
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
  put(placeAt(clamp(u, 0.0, 1.0)), placeAt(clamp(u - 0.09, 0.0, 1.0)), 0.55, 2.6, 11.0, 48.0, 1.0 - 0.40 * clamp(u, 0.0, 1.0), 1.0, show);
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
flat in float vGlow;
flat in float vLong;
flat in vec3 vTint;
uniform float uDot;
out vec4 result;
${HEAT}
void over(inout vec4 c, vec3 colour, float a) { a = clamp(a, 0.0, 1.0); c = vec4(toScreen(colour * vTint) * a, a) + c * (1.0 - a); }
void main() {
  if (vShow <= 0.0) discard;
  float s = clamp(vAt.x / max(vTail, 0.001), 0.0, 1.0), d = length(vec2(vAt.x - s * vTail, vAt.y)), head = length(vAt);
  // Near the eye it is a flake that turns, hot in the middle and darker at its edge; from afar a point.
  float near = smoothstep(1.6, 4.0, vSize / uDot), cs = cos(vTurn), sn = sin(vTurn);
  vec2 q = vec2(cs * vAt.x + sn * vAt.y, cs * vAt.y - sn * vAt.x);
  q.y *= 1.0 + near * (1.1 + vLong + 0.6 * sin(vTurn * 1.7));
  float flake = length(q + near * 0.18 * vSize * vec2(sin(q.y / vSize * 3.0 + vTurn), 0.0)) / vSize;
  vec4 c = vec4(0.0);
  if (vGlow > 0.0) over(c, vec3(1.7, 0.42, 0.04) * (0.35 + 0.65 * vHeat), max(exp(-head / (vSize * 1.5)) - 0.036, 0.0) * (0.45 + 0.35 * uNight) * (0.3 + 0.7 * vHeat) * vGlow);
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
