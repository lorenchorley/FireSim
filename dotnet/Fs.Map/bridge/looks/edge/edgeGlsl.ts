/**
 * Shader text of the drawn edge of the fire (edgeLook.ts). First the line alone goes into a picture of its own, as wide on the
 * screen everywhere: red the active line, green the glow round it, blue the part that is out, alpha how much of the line lies open.
 * Where pieces meet, the largest value counts, so no joint shows. Then the pass that joins everything puts it on the picture.
 */
import { GROUND_READ } from '../fieldsGlsl';
import { VIEW_GLSL } from '../viewGlsl';

/** Half the width of the line and the reach of its glow, in points of the screen. */
export const HALF_WIDTH = 1.35;
export const REACH = 9;

export const LINE_VERT = /* glsl */ `
${VIEW_GLSL}
${GROUND_READ}
in vec3 position;                // which part of the arc, its end (0 or 1), side of the line (-1 or 1)
in vec4 aFrom;                   // start of the arc and the crossing that it bends towards: east, north
in vec2 aTo;                     // its end
in vec3 aLive;
uniform mat4 uK1Clip;
uniform vec2 uK1Size;            // the picture, in pixels
uniform float uK1Point;          // pixels in a point of the screen
uniform float uK1Cell;           // size of a cell (m)
uniform float uK1Lens;           // pixels that a metre has at a distance of one metre
flat out vec4 vEnds;             // both ends, in pixels
flat out vec2 vNear;             // 1 / distance along the view, at both ends
flat out vec2 vLive;
flat out vec2 vSeen;

/** 1 when no ground stands between this place and the eye, 0 behind a ridge. */
float seen(vec3 p) {
  vec3 way = uCameraPlace - p;
  float over = 0.0;
  for (int i = 1; i < 40; i++) {
    float s = float(i) / 40.0;
    vec3 q = p + way * mix(s, s * s, 0.7);   // closer steps near the line, where the ground is close to the ray
    vec2 uv = (q.xy - uGroundPlace.xy) / uGroundPlace.zw;
    if (uv != clamp(uv, 0.0, 1.0)) break;
    over = max(over, textureLod(uGround, uv, 0.0).r - q.z);
  }
  return 1.0 - smoothstep(1.0, 8.0, over);
}

const vec4 NOTHING = vec4(2.0, 2.0, 2.0, 1.0);
vec2 bent(float t) { return mix(mix(aFrom.xy, aFrom.zw, t), mix(aFrom.zw, aTo, t), t); }
float liveAt(float t) { return t < 0.5 ? mix(aLive.x, aLive.y, t * 2.0) : mix(aLive.y, aLive.z, t * 2.0 - 1.0); }

void main() {
  // An arc is laid on the ground in four parts, and in fewer where a cell is small in the picture.
  float size = uK1Cell * uK1Lens / max(distance(uCameraPlace, vec3(aFrom.zw, groundAt(aFrom.zw))), 1.0) / uK1Point;
  float parts = size > 36.0 ? 4.0 : size > 12.0 ? 2.0 : 1.0;
  if (position.x >= parts) { gl_Position = NOTHING; return; }
  float ta = position.x / parts, tb = (position.x + 1.0) / parts;
  vec2 a = bent(ta), b = bent(tb);
  vec3 pa = vec3(a, groundAt(a) + 1.5), pb = vec3(b, groundAt(b) + 1.5);
  vec4 ca = uK1Clip * vec4(pa.x, pa.z * uVex, -pa.y, 1.0), cb = uK1Clip * vec4(pb.x, pb.z * uVex, -pb.y, 1.0);
  const float LEAST = 0.5;
  if (max(ca.w, cb.w) <= LEAST) { gl_Position = NOTHING; return; }
  // An end behind the eye moves to just before it.
  if (ca.w < LEAST) ca = mix(ca, cb, (LEAST - ca.w) / (cb.w - ca.w));
  if (cb.w < LEAST) cb = mix(cb, ca, (LEAST - cb.w) / (ca.w - cb.w));
  vec2 sa = (ca.xy / ca.w * 0.5 + 0.5) * uK1Size, sb = (cb.xy / cb.w * 0.5 + 0.5) * uK1Size;
  float reach = ${REACH.toFixed(1)} * uK1Point;
  // Beside the picture: nothing to look for.
  if (any(lessThan(max(sa, sb), vec2(-reach))) || any(greaterThan(min(sa, sb), uK1Size + reach))) { gl_Position = NOTHING; return; }
  vec2 along = sb - sa;
  float len = length(along);
  along = len > 0.001 ? along / len : vec2(1.0, 0.0);
  vEnds = vec4(sa, sb);
  vNear = 1.0 / vec2(ca.w, cb.w);
  vLive = vec2(liveAt(ta), liveAt(tb));
  vSeen = vec2(seen(pa), seen(pb));
  vec2 at = (position.y < 0.5 ? sa - along * reach : sb + along * reach) + vec2(-along.y, along.x) * position.z * reach;
  gl_Position = vec4(at / uK1Size * 2.0 - 1.0, 0.0, 1.0);
}
`;

export const LINE_FRAG = /* glsl */ `
${VIEW_GLSL}
uniform vec2 uK1Size;
uniform float uK1Point;
flat in vec4 vEnds;
flat in vec2 vNear;
flat in vec2 vLive;
flat in vec2 vSeen;
out vec4 result;
void main() {
  vec2 along = vEnds.zw - vEnds.xy;
  float t = clamp(dot(gl_FragCoord.xy - vEnds.xy, along) / max(dot(along, along), 1e-6), 0.0, 1.0);
  vec2 here = vEnds.xy + along * t;
  float d = distance(gl_FragCoord.xy, here) / uK1Point, soft = 0.5 / uK1Point;
  float line = 1.0 - smoothstep(${HALF_WIDTH.toFixed(2)} - soft, ${HALF_WIDTH.toFixed(2)} + soft, d);
  float glow = exp(-d * d / 14.0) * (1.0 - smoothstep(${(REACH * 0.6).toFixed(1)}, ${REACH.toFixed(1)}, d));
  float live = mix(vLive.x, vLive.y, t), see = mix(vSeen.x, vSeen.y, t);
  // Does a tree or another thing stand before this place of the line? Distances along the view.
  float far = 1.0 / mix(vNear.x, vNear.y, t);
  vec4 v = uInvProjection * vec4(0.0, 0.0, textureLod(uDepth, here / uK1Size, 0.0).r * 2.0 - 1.0, 1.0);
  float open = 1.0 - smoothstep(2.0 + 0.01 * far, 6.0 + 0.02 * far, far + v.z / v.w);
  result = vec4(line * live, glow * live, line * (1.0 - live), line * open) * see;
}
`;

/** The line on the picture. Colours are linear. */
export const EDGE_GLSL = /* glsl */ `
uniform bool uK1On;
uniform bool uK1Layers;          // a coloured layer with a key is shown: only the line, no glow, so that no colour of the key changes beside it
uniform sampler2D uK1Line;
uniform vec4 uK1Box;             // the part of the picture (pixels) that can hold the line: the rest of it costs nothing
uniform vec4 uK1Ring;            // middle and radius (pixels) of the ring round a fire that is small in the picture, and how much of it shows
uniform float uK1Dot;            // pixels in a point of the screen
const vec3 K1_LIVE = vec3(1.0, 0.50, 0.09), K1_GLOW = vec3(0.90, 0.10, 0.01), K1_OUT = vec3(0.045, 0.012, 0.008);
/** Strength of the line where something covers it. */
const float K1_COVERED = 0.62;
bool k1Here() { return uK1On && all(greaterThan(gl_FragCoord.xy, uK1Box.xy)) && all(lessThan(gl_FragCoord.xy, uK1Box.zw)); }
vec4 k1Line() { return texelFetch(uK1Line, ivec2(gl_FragCoord.xy), 0); }
/** On the ground, before smoke and flames: at full strength, and they cover it. */
vec3 k1Ground(vec3 c, vec3 place, float dist) {
  if (uK1Layers || !k1Here()) return c;
  vec4 l = k1Line();
  return mix(c, (K1_LIVE * l.r + K1_OUT * l.b) / max(l.r + l.b, 0.001), l.a);
}
/** A dashed ring round the place of a small fire: the markers of the map stand on the fire and would cover the line. It says "here", not how large. */
vec3 k1Ring(vec3 c) {
  vec2 way = gl_FragCoord.xy - uK1Ring.xy;
  float d = abs(length(way) - uK1Ring.z) / uK1Dot;
  if (d > 3.5) return c;
  float dash = smoothstep(-0.45, -0.15, cos(atan(way.y, way.x) * 12.0)) * uK1Ring.w;
  c = mix(c, K1_OUT, 0.45 * dash * (1.0 - smoothstep(1.2, 3.5, d)));
  return mix(c, K1_LIVE, 0.9 * dash * (1.0 - smoothstep(0.8, 1.6, d)));
}
/** Once more on the finished picture, at a lower strength: this is what shows through smoke and trees and in every exposure. */
vec3 k1Finish(vec3 c, vec2 uv) {
  if (uK1On && uK1Ring.w > 0.0) c = k1Ring(c);
  if (!k1Here()) return c;
  vec4 l = k1Line();
  if (!uK1Layers) c = mix(c, K1_GLOW, 0.5 * l.g);
  c = mix(c, K1_LIVE, K1_COVERED * l.r);
  return mix(c, K1_OUT, K1_COVERED * l.b);
}
`;
