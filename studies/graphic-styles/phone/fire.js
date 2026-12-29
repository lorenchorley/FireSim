// The fire of the phone: P1 living flames, P2 tall flames in the trees, P3 fire from afar, P4 glowing burnt edge, P9 embers,
// P10 embers that start fires. Cards and streaks over the finished land picture; no march through a volume. See PHONE.md.
// Everything follows the age of the places that burn (base.flames), so nothing burns where the simulation has no fire.
// Every look writes tone-mapped colour multiplied by its cover, for blendFunc(ONE, ONE_MINUS_SRC_ALPHA).
import { FLAMES } from './flames.js';

const HEAD = `precision highp float; precision highp int;
uniform float uTime, uQuality, uArrive, uLens, uShow; uniform vec2 uSize, uWind; uniform vec3 uEye, uRight, uUp, uForward;
`;
// ---- shared by the vertex shaders
const VERTEX = `${HEAD}
layout(location = 0) in vec4 aFoot; // x, y on the ground, z, age at the start of the loop
layout(location = 1) in vec4 aBurn; // height of the flame, how much it stands in a tree, two random numbers
float hash(float n) { return fract(sin(n * 12.9898 + 4.1) * 43758.5453); }
vec4 place(vec3 p) { vec3 q = p - uEye; return vec4(dot(q, uRight) * uLens * uSize.y / uSize.x, dot(q, uUp) * uLens, 0.0, dot(q, uForward)); }
float pixel(vec3 p) { return 2.0 * max(dot(p - uEye, uForward), 1.0) / (uLens * 640.0); }  // metres of a 640th of the picture's height, there
vec3 blow() { return vec3(uWind.x, 0.0, uWind.y) / max(length(uWind), 0.01); }
float force() { return clamp(length(uWind) / 9.0, 0.0, 1.3); }
vec3 foot() { return aFoot.xyz + vec3(0.0, smoothstep(0.3, 1.5, pixel(aFoot.xyz)) * aBurn.y * 16.0, 0.0); }    // from afar the fire in a forest is seen on top of the trees
const vec4 NOWHERE = vec4(2.0, 2.0, 0.0, 1.0);
`;
const FRAGMENT = `${HEAD}
uniform highp sampler2D uDepth; out vec4 o;
float seen(float d, float soft) { return clamp((texelFetch(uDepth, ivec2(gl_FragCoord.xy * vec2(textureSize(uDepth, 0)) / uSize), 0).r - d) / soft + 1.0, 0.0, 1.0); } // 0 behind the land
vec3 heat(float k) { return vec3(2.1, 0.92, 0.26) * vec3(k * sqrt(k), pow(k, 2.7), pow(k, 4.6)); }   // 0 dull red, 1 yellow white
vec3 tone(vec3 x) { x *= 0.85; return pow(clamp(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0), vec3(1.0 / 2.2)); }
`;
// ---- where an ember of P10 lands: the point of the land that is seen near the guess. w: 1 if nothing has burnt there yet.
const LANDING = `
uniform highp sampler2D uDepth, uArrival; const float LANDS = 1.5;                         // seconds from the start of the ember to its landing
vec4 landing(out float L, out float since) {
  float r = hash(aBurn.z * 31.0 + aBurn.w), side = aBurn.w - 0.5; vec3 w = blow(); since = aFoot.w + uArrive - 0.3;
  L = clamp(aBurn.x, 13.0 * pixel(aFoot.xyz), 90.0 * pixel(aFoot.xyz));
  vec3 guess = aFoot.xyz + L * ((2.0 + 3.4 * r) * w + 3.6 * side * vec3(-w.z, 0.0, w.x)); vec4 q = place(guess); if (q.w < 1.0) return vec4(0);
  vec2 s = q.xy / q.w; if (abs(s.x) > 2.5 || abs(s.y) > 0.97) return vec4(0); s.x = clamp(s.x, -0.45 - 0.45 * r, 0.45 + 0.45 * r);   // in the picture
  ivec2 at = ivec2((0.5 + 0.5 * s) * vec2(textureSize(uDepth, 0))); float d = texelFetch(uDepth, at, 0).r, a = texelFetch(uArrival, at, 0).r + uArrive;
  vec3 p = uEye + (s.x * uSize.x / uSize.y * uRight + s.y * uUp + uLens * uForward) / uLens * d;
  return vec4(p, d < 20000.0 && a < 0.5 && a - since < -LANDS - 0.6 && distance(p, guess) < 8.0 * L ? 1.0 - smoothstep(-0.3, 0.5, a) : 0.0);   // when the front comes, it takes over
}`;

// ---- flames: cards of five steps that bend with the wind. TALL: P2. SPOT: the small fire that an ember of P10 lights.
const flameVertex = (kind) => `${VERTEX}
out vec2 vAt; out float vDist, vSoft, vHot, vShow; flat out vec2 vMoment; flat out float vMix; flat out vec2 vOwn; flat out float vTall;
${kind === 'SPOT' ? LANDING : ''}
void main() {
  gl_Position = NOWHERE; float r0 = aBurn.z, r1 = aBurn.w, r2 = hash(r0 * 57.0 + r1), r3 = hash(r1 * 91.0 + r0), age = aFoot.w + uArrive, H; vec3 p = foot(); vShow = 1.0;
  ${kind === 'SPOT' ? `float L, since; vec4 q = landing(L, since); since -= LANDS; if (q.w <= 0.0 || since < 0.0 || since > 8.5) return;
  p = q.xyz; float grow = smoothstep(0.1, 1.2, since) * (1.0 - smoothstep(6.0, 8.5, since)), least = 12.0 * grow; H = 1.35 * L * (0.8 + 0.4 * r0) * grow; vShow = q.w * uShow * smoothstep(0.0, 0.25, grow);`
    : `float end = ${kind === 'TALL' ? '2.3' : '2.6'} + 0.9 * r2; if (age < -0.15 || age > end) return;
  float grow = smoothstep(-0.15, 0.45, age) * (1.0 - 0.80 * smoothstep(0.7, end, age)); vShow = smoothstep(0.0, 0.4, grow) * (1.0 - smoothstep(end - 0.7, end, age)) * (0.3 + 0.7 * uShow);   // dim while the loop runs back: no flicker
  ${kind === 'TALL' ? 'H = aBurn.x * (1.7 + 1.0 * r0) * grow; float least = 19.0 * grow;' : 'H = aBurn.x * (0.70 + 1.00 * r0 * r0) * grow; float least = 11.0 * grow;'}`}
  H *= 1.0 + 0.16 * sin(uTime * 1.3 + r1 * 40.0) + 0.10 * sin(uTime * 2.9 + r2 * 40.0); H = max(H, least * (0.65 + 0.7 * r0) * pixel(p));    // never too small to be seen
  float side = float(gl_VertexID & 1) * 2.0 - 1.0, u = float(gl_VertexID >> 1) * 0.25, wide = H * ${kind === 'TALL' ? '0.26' : '0.36'} * (0.75 + 0.6 * r3), lean = H * force() * (0.20 * u + 0.45 * u * u) * (0.75 + 0.5 * r1);
  vec3 c = p + side * wide * uRight + vec3(0.0, H * (u * (1.0 - 0.18 * force() * u) - 0.07), 0.0) + blow() * lean;
  gl_Position = place(c); vDist = gl_Position.w${kind === 'TALL' ? ' - 0.6 * aBurn.x' : ''}; vSoft = 0.45 * H + 12.0 * pixel(p); vAt = vec2(r2 < 0.5 ? side : -side, u);
  float m = fract(uTime * (0.50 + 0.35 * r3) * ${kind === 'TALL' ? '0.8' : '1.0'} + r1 * 7.0) * 32.0; vMoment = vec2(floor(m), mod(floor(m) + 1.0, 32.0)); vMix = fract(m); vHot = 0.90 + 0.18 * r2 + 0.20 * (1.0 - r0) * (1.0 - r0); vTall = clamp(H / (1.4 * aBurn.x), 0.25, 1.0); vOwn = vec2(r0, r1 - uTime * (0.10 + 0.05 * r3));
}`;
const flameFragment = (kind) => `${FRAGMENT}
in vec2 vAt; in float vDist, vSoft, vHot, vShow; flat in vec2 vMoment; flat in float vMix; flat in vec2 vOwn; flat in float vTall; uniform sampler2D uSheet, uNoise;
vec2 moment(float m) { return texture(uSheet, (vec2(mod(m, 8.0), floor(m / 8.0)) + vec2(0.5 + 0.485 * vAt.x, 0.01 + 0.98 * vAt.y)) / vec2(8.0, 4.0)).rg; }
void main() {
  vec2 s = moment(vMoment.x); if (uQuality > 1.5) s = mix(s, moment(vMoment.y), vMix);
  float a = s.g, k = max(s.r, ${kind === 'SPOT' ? '0.45' : '0.70'} * (1.0 - smoothstep(0.05, 0.60, vAt.y * vTall))) * vHot;                          // no dark rim round the foot and round small flames
  if (uQuality > 1.5) { float n = texture(uNoise, vOwn + vec2(vAt.x * 0.055, vAt.y * 0.075)).g; a *= clamp(1.0 + 3.6 * (n - 0.44) * (0.25 + vAt.y), 0.0, 1.25); a = min(a, 1.0); k += 0.45 * (n - 0.5); }   // torn, no two alike
  a *= vShow * seen(vDist, vSoft)${kind === 'TALL' ? ' * smoothstep(0.02, 0.34, vAt.y)' : ''};
  ${kind === 'TALL' ? 'k *= 1.06 - 0.42 * vAt.y; vec3 c = tone(heat(k)) * mix(1.0, 0.62, smoothstep(0.45, 0.95, vAt.y));' : 'vec3 c = tone(heat(k));'}
  o = vec4(c, 1.0) * a;
}`;

// ---- P3: short soft pieces of a bright line, and a wide glow over them. No single flames.
const lineVertex = (glow) => `${VERTEX}
out vec2 vAt; out float vDist, vSoft, vHot, vShow; flat out vec2 vFrom;
void main() {
  gl_Position = NOWHERE; float age = aFoot.w + uArrive, r2 = hash(aBurn.z * 57.0 + aBurn.w); if (age < -0.2 || age > 2.4) return;
  vShow = smoothstep(-0.2, 0.3, age) * (1.0 - smoothstep(0.9, 2.4, age)); vec3 p = foot();
  vec2 c = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0; float px = pixel(p), H = clamp(aBurn.x * 0.50, 3.6 * px, 8.0 * px) * (0.6 + 0.6 * aBurn.z), W = clamp(aBurn.x * 0.8, 7.0 * px, 15.0 * px);
  ${glow ? 'H = clamp(aBurn.x * 1.6, 17.0 * px, 50.0 * px); W = H * 1.5;' : ''}
  gl_Position = place(p + c.x * W * uRight + (c.y + 0.35) * H * uUp + blow() * force() * 0.35 * H * (c.y + 1.0));
  vAt = c; vDist = dot(p - uEye, uForward); vSoft = 1.5 * H + 12.0 * px; vHot = 0.55 + 0.45 * aBurn.w; vFrom = vec2(aBurn.z, aBurn.w);
}`;
const lineFragment = `${FRAGMENT}
in vec2 vAt; in float vDist, vSoft, vHot, vShow; flat in vec2 vFrom; uniform sampler2D uNoise;
void main() {
  float n = texture(uNoise, vFrom + vec2(vAt.x * 0.07 + uTime * 0.011, vAt.y * 0.05 - uTime * 0.05)).g, y = vAt.y + 0.45;
  float a = clamp(1.35 * (1.0 - vAt.x * vAt.x) * (1.0 - smoothstep(0.0, 0.35 + 2.2 * max(n - 0.32, 0.0), y)) * smoothstep(-0.55, -0.15, y), 0.0, 1.0), k = clamp((1.05 - 0.55 * max(y, 0.0)) * vHot * (0.55 + 0.9 * n), 0.1, 1.05);
  o = vec4(tone(heat(k)), 1.0) * a * vShow * seen(vDist, vSoft);
}`;
const glowFragmentP3 = `${FRAGMENT}
in vec2 vAt; in float vDist, vSoft, vHot, vShow; flat in vec2 vFrom;
void main() { float g = max(1.0 - dot(vAt, vAt), 0.0); o = vec4(vec3(1.0, 0.34, 0.07) * g * g * 0.085 * vHot * vShow * seen(vDist, vSoft), 0.0); }`;

// ---- P4: one pass over the picture. Light just before the front, glowing patches behind it, and then black ground.
const edgeFragment = `${FRAGMENT}
uniform highp sampler2D uArrival; uniform sampler2D uNoise, uKind;
void main() {
  ivec2 at = ivec2(gl_FragCoord.xy * vec2(textureSize(uDepth, 0)) / uSize); float a = texelFetch(uArrival, at, 0).r + uArrive; o = vec4(0.0); if (a < -4.0) return;
  float d = texelFetch(uDepth, at, 0).r; vec2 s = (2.0 * gl_FragCoord.xy - uSize) / uSize.y; vec3 p = uEye + (s.x * uRight + s.y * uUp + uLens * uForward) / uLens * d;
  float l = log2(max(d, 1.0)), i = floor(l), n; vec2 q = (p.xz + 0.6 * p.y) * 3.2;                       // the patches keep about the same size in the picture
  n = texture(uNoise, q * exp2(-i)).g; if (uQuality > 1.5) n = mix(n, texture(uNoise, q * exp2(-i - 1.0)).g, l - i);
  float t = max(a, 0.0), slow = 0.5 + 0.5 * sin(uTime * 0.9 + n * 40.0), cool = exp(-t * 0.16);
  float ember = smoothstep(0.62 - 0.32 * cool, 0.74 - 0.20 * cool, n) * smoothstep(-0.2, 0.6, a), before = a < 0.0 ? exp(a * 1.5) : exp(-a * 0.8);
  float k = texelFetch(uKind, at, 0).r * 4.25, black = smoothstep(0.0, 1.8, a + 2.0 * (n - 0.5)) * (k > 3.5 ? 0.62 : k > 1.5 && k < 2.5 ? 0.35 : 0.86) * (0.75 + 0.5 * n); ember *= (0.35 + 0.65 * cool) * (k > 2.5 && d < 200.0 ? 0.22 : 1.0); if (k > 2.5 && d < 200.0) before *= 0.4;    // near: a tree is no ground
  vec3 c = mix(vec3(0.075, 0.066, 0.060) * (0.5 + n) * black, tone(heat(cool * (0.86 + 0.12 * slow))), ember) + vec3(1.0, 0.36, 0.09) * 0.24 * before;
  o = vec4(c, max(min(black, 0.95), ember));
}`;

// ---- P9 and P10: an ember is a short streak along its way over the picture.
const emberVertex = (spot) => `${VERTEX}
out vec2 vAt; out float vDist, vCool, vShow;
${spot ? `${LANDING}
vec3 way(vec3 a, vec3 b, float L, float k) { vec3 p = mix(a, b, k); p.y += 4.0 * k * (1.0 - k) * (0.9 + 0.8 * aBurn.w) * L; return p; }` : `
vec3 way(vec3 a, float L, float k, float r, vec2 s) {
  float w = 6.28 * (r + k * (1.0 + s.x)); vec3 b = blow(), side = vec3(-b.z, 0.0, b.x);
  return a + L * (b * (0.3 + force()) * (1.5 * k + 2.2 * k * k) * (0.6 + 0.8 * s.y) + vec3(0.0, (3.4 * k - 2.0 * k * k) * (0.45 + 0.9 * r) + 0.13 * sin(w * 1.7) * k, 0.0) + side * (1.6 * (s.x - 0.5) * k + 0.16 * sin(w) * k));
}`}
void main() {
  gl_Position = NOWHERE; vec2 c = vec2(float(gl_VertexID & 1) * 2.0 - 1.0, float(gl_VertexID >> 1)); vec3 a, b; float size, L;
  ${spot ? `float since; vec4 to = landing(L, since); float k = since / LANDS; if (to.w <= 0.0 || k < 0.0 || k > 1.0) return; vec3 from = aFoot.xyz + vec3(0.0, 0.8 * L, 0.0);
  a = way(from, to.xyz, L, k); b = way(from, to.xyz, L, max(k - 0.06, 0.0)); size = clamp(0.12 / pixel(aFoot.xyz), 1.7, 4.0); vCool = 0.30 * k; vShow = uShow * smoothstep(0.0, 0.08, k);`
    : `float r = aBurn.z, r2 = hash(r * 57.0 + aBurn.w), life = 1.8 + 1.6 * aBurn.w, k = (aFoot.w + uArrive - 1.6 * r2) / life; if (k < 0.0 || k > 1.0) return;     // it starts while its place burns
  L = clamp(aBurn.x, 11.0 * pixel(aFoot.xyz), 110.0 * pixel(aFoot.xyz)); vec3 from = aFoot.xyz + vec3(0.0, (0.3 + 0.6 * r) * L, 0.0); vec2 s = vec2(hash(r2 * 33.0), aBurn.w);
  a = way(from, L, k, r, s); b = way(from, L, k - 0.045, r, s); size = max(0.95 + 1.0 * r2 * r2, min((0.05 + 0.06 * r2) / pixel(aFoot.xyz), 2.5)); vCool = 0.8 * k; vShow = uShow * smoothstep(0.0, 0.06, k) * (1.0 - smoothstep(0.75, 1.0, k)) * (0.6 + 0.4 * r2);`}
  vec4 p = place(a), q = place(b); if (p.w < 0.5 || q.w < 0.5) return;
  vec2 h = 0.5 * uSize, P = p.xy / p.w * h, Q = q.xy / q.w * h, d = Q - P; float l = length(d); d = l > 0.001 ? d / l : vec2(0.0, -1.0);
  size = max(size * uSize.y / 640.0, 0.75); l = clamp(l, size, 9.0 * size);
  gl_Position = vec4((P + vec2(-d.y, d.x) * c.x * size + d * mix(-size, l + size, c.y)) / h, 0.0, 1.0); vAt = c; vDist = p.w;
}`;
const emberFragment = `${FRAGMENT}
in vec2 vAt; in float vDist, vCool, vShow;
void main() {
  float tail = 1.0 - vAt.y, a = (1.0 - vAt.x * vAt.x) * tail * min(vAt.y * 9.0, 1.0) * vShow * seen(vDist, 0.02 * vDist), k = 1.0 - 0.75 * vCool;
  vec3 c = vec3(1.0, 0.93, 0.72) * smoothstep(vec3(0.0, 0.22, 0.55), vec3(0.45, 1.0, 1.25), vec3(k * (0.55 + 0.5 * tail)));
  o = vec4(c, 0.65) * min(a * 1.5, 1.0) * (1.0 - 0.45 * vCool);
}`;
const spotVertex = `${VERTEX}
out vec2 vAt; out float vShow;
${LANDING}
void main() {
  gl_Position = NOWHERE; vec2 c = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0; float L, since; vec4 p = landing(L, since); since -= LANDS; if (p.w <= 0.0 || since < 0.0 || since > 9.0) return;
  vShow = p.w * uShow * smoothstep(0.0, 0.7, since) * (1.0 - smoothstep(6.5, 9.0, since)); float R = 0.50 * L; vAt = c; gl_Position = place(p.xyz + R * (c.x * uRight + 0.55 * c.y * uUp));
}`;
const spotFragment = `${FRAGMENT}
in vec2 vAt; in float vShow; void main() { float g = max(1.0 - dot(vAt, vAt), 0.0); o = vec4(vec3(1.0, 0.36, 0.06) * 0.62, 0.62) * g * g * vShow; }`;
const FULL = 'void main() { gl_Position = vec4(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0, 0.0, 1.0); }';

// ---- one sheet of flames for all looks of one gl
const sheets = new WeakMap();
function sheet(gl) {
  let s = sheets.get(gl);
  if (!s) {
    s = { t: gl.createTexture(), users: 0 }; gl.bindTexture(gl.TEXTURE_2D, s.t); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4));
    const i = new Image(); s.ready = new Promise((done) => { i.onload = () => {
      if (s.users) {
        const was = gl.getParameter(gl.TEXTURE_BINDING_2D); gl.bindTexture(gl.TEXTURE_2D, s.t); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, i); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false); gl.generateMipmap(gl.TEXTURE_2D);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAX_LEVEL, 4); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.bindTexture(gl.TEXTURE_2D, was);
      } done(); }; }); i.src = FLAMES; sheets.set(gl, s);
  }
  s.users++; return s;
}
const dropSheet = (gl, s) => { if (!--s.users) { gl.deleteTexture(s.t); sheets.delete(gl); } };
const random = (seed) => () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };

// The cards of a look for one view and quality: share(place, view, quality) is the chance (above 1: more than one card) that a
// place gets one. They keep the order of base.flames, far ones first, so that near flames cover them.
function cards(gl, base, view, quality, seed, share, trees) {
  const rnd = random(seed), list = [], raw = trees && view === 'near' ? burningTrees(base.trees(view), rnd) : base.flames(view);
  for (let i = 0; i + 7 < raw.length; i += 8) for (let n = share(raw.subarray(i, i + 8), view, quality), k = 0; n > 0; n--, k++) if (rnd() < n) { const p = raw.slice(i, i + 8); if (k) for (const c of [0, 2]) p[c] += (rnd() - 0.5) * 0.7 * p[4]; if (k || seed !== 11) p[6] = rnd(), p[7] = rnd(); list.push(p); }
  const data = new Float32Array(list.length * 8); list.forEach((p, i) => data.set(p, i * 8));
  const array = gl.createVertexArray(), buffer = gl.createBuffer(); gl.bindVertexArray(array); gl.bindBuffer(gl.ARRAY_BUFFER, buffer); gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW);
  for (const l of [0, 1]) { gl.enableVertexAttribArray(l); gl.vertexAttribPointer(l, 4, gl.FLOAT, false, 32, l * 16); gl.vertexAttribDivisor(l, 1); }
  gl.bindVertexArray(null); return { array, buffer, count: list.length };
}
// Near: the crowns that burn, fourteen cards for each tree, from a third of its height. They catch fire one after the other.
const burningTrees = (t, rnd) => { const o = []; for (let i = 0; i + 5 < t.length; i += 6) for (let k = 0; k < 14; k++) { const h = t[i + 3]; o.push(t[i] + (rnd() - 0.5) * 0.40 * h, t[i + 1] + (0.16 + 0.50 * rnd()) * h, t[i + 2] + (rnd() - 0.5) * 0.45 * h, t[i + 4] + 0.7 - 1.8 * rnd(), 0.46 * h, 1, rnd(), rnd()); } return new Float32Array(o); };
// Turns programs and lists of cards into a look. passes: { vs, fs, corners, share, seed, least }; no corners: one pass over the picture.
function look(id, passes) {
  return { id, make(gl, base) {
    const s = sheet(gl), all = passes.map((p) => ({ ...p, prog: base.program(p.vs, p.fs), sets: {} })), bare = gl.createVertexArray(); let last = null, show = 1;
    return {
      ready: s.ready,
      draw(state) {
        if (!state.quality) return; const c = base.camera(state.view);
        if (last) { const dt = Math.abs(state.time - last.time); show = dt > 0.5 ? 1 : Math.max(0, Math.min(1, show + (state.arrival < last.arrival - 1e-4 ? -6 : 1.5) * dt)); } last = { time: state.time, arrival: state.arrival };   // no embers that fly backwards when the loop goes back
        for (const p of all) {
          if (p.least > state.quality) continue;
          const u = p.prog.at, set = p.corners ? (p.sets[`${state.view} ${state.quality}`] ??= cards(gl, base, state.view, state.quality, p.seed, p.share, p.trees)) : null; gl.useProgram(p.prog.p);
          for (const [n, v] of [['uTime', state.time], ['uQuality', state.quality], ['uArrive', state.arrival], ['uLens', c.f], ['uShow', show]]) gl.uniform1f(u(n), v);
          gl.uniform2f(u('uSize'), state.width, state.height); gl.uniform2f(u('uWind'), state.wind[0], state.wind[1]);
          gl.uniform3fv(u('uEye'), c.eye); gl.uniform3fv(u('uRight'), c.right); gl.uniform3fv(u('uUp'), c.up); gl.uniform3fv(u('uForward'), c.forward);
          for (const [unit, name, t] of [[0, 'uDepth', base.depth], [1, 'uArrival', base.arrival], [2, 'uSheet', s.t], [3, 'uNoise', base.noise], [4, 'uKind', base.kind]]) if (u(name)) { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, t); gl.uniform1i(u(name), unit); }
          gl.bindVertexArray(set ? set.array : bare); if (set) gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, p.corners, set.count); else gl.drawArrays(gl.TRIANGLES, 0, 3);
        }
        gl.bindVertexArray(null); gl.activeTexture(gl.TEXTURE0);
      },
      free() { for (const p of all) { gl.deleteProgram(p.prog.p); for (const v of Object.values(p.sets)) { gl.deleteVertexArray(v.array); gl.deleteBuffer(v.buffer); } } gl.deleteVertexArray(bare); dropSheet(gl, s); },
    };
  } };
}
const by = (far, close) => (p, view, q) => (view === 'far' ? far : close)[Math.min(q, 3) - 1];   // [simple, full, more than full]

export const FIRE = [
  look('P1', [{ vs: flameVertex(''), fs: flameFragment(''), corners: 10, seed: 11, share: by([0.6, 1.3, 2.6], [0.7, 1.6, 2.8]) }]),
  look('P2', [{ vs: flameVertex('TALL'), fs: flameFragment('TALL'), corners: 10, seed: 23, trees: true, share: (p, view, q) => (p[5] > 0.25 ? by([0.12, 0.25, 0.5], [0.5, 1, 1.6])(p, view, q) : 0) }]),
  look('P3', [
    { vs: lineVertex(false), fs: lineFragment, corners: 4, seed: 31, share: by([0.5, 1, 1.5], [0.35, 0.7, 0.7]) },
    { vs: lineVertex(true), fs: glowFragmentP3, corners: 4, seed: 37, least: 2, share: by([0, 0.12, 0.2], [0, 0.12, 0.2]) }]),
  look('P4', [{ vs: FULL, fs: edgeFragment }]),
  look('P9', [{ vs: emberVertex(false), fs: emberFragment, corners: 4, seed: 41, share: by([0.3, 0.8, 1.8], [1.5, 3.5, 7]) }]),
  look('P10', [
    { vs: spotVertex, fs: spotFragment, corners: 4, seed: 53, share: by([0.005, 0.010, 0.02], [0.10, 0.16, 0.25]) },
    { vs: flameVertex('SPOT'), fs: flameFragment('SPOT'), corners: 10, seed: 53, share: by([0.005, 0.010, 0.02], [0.10, 0.16, 0.25]) },
    { vs: emberVertex(true), fs: emberFragment, corners: 4, seed: 53, share: by([0.005, 0.010, 0.02], [0.10, 0.16, 0.25]) }]),
];
