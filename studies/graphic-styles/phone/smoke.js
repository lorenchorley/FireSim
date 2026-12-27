// Smoke, cloud, dark day, night and rain for a phone: P5, P6, P7, P8, P12, P13, P14, P18. See ../PHONE.md and ../READYP.txt.
// The smoke is one belt of cards for each plume. A card is born at the front, follows the path of the plume, grows, tears and ends. The belt keeps the
// cards in order (old and far first), so nothing is sorted and nothing jumps. The picture on the card (puffs.mjs) holds how it takes light from the right
// and from above; so a card can turn and is still lit from the sun. No march, no loop over noise.
import { PUFFS, STORM } from './puffs.js';

// The prepared pictures are read as soon as the file is loaded; each graphics context gets them at the first picture after that.
const decode = (url) => createImageBitmap(new Blob([Uint8Array.from(atob(url.split(',')[1]), (c) => c.charCodeAt(0))], { type: 'image/png' }), { premultiplyAlpha: 'none', colorSpaceConversion: 'none', imageOrientation: 'flipY' });
const BITMAPS = {};
export const smokeReady = Promise.all(Object.entries({ PUFFS, STORM }).map(async ([k, url]) => { BITMAPS[k] = await decode(url); }));   // wait for this before you measure
const SHEETS = new WeakMap();                                   // gl -> { PUFFS: { tex, users } }: one texture for all looks
function sheet(gl, name) {
  let all = SHEETS.get(gl); if (!all) SHEETS.set(gl, all = {}); const s = all[name] ??= { tex: null, users: 0 }; s.users++;
  return {
    get() { // the texture, or null as long as the picture is not read
      if (s.tex || !BITMAPS[name]) return s.tex; s.tex = gl.createTexture(); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, s.tex);
      gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, BITMAPS[name]); gl.generateMipmap(gl.TEXTURE_2D);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_NEAREST); for (const w of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, w, gl.CLAMP_TO_EDGE); return s.tex;
    },
    free() { if (!--s.users) { if (s.tex) gl.deleteTexture(s.tex); delete all[name]; } },
  };
}

const SUN = { far: [-0.7605, 0.4056, 0.5070], near: [-0.8132, 0.3456, -0.4676] };
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const bind = (gl, at, name, unit, tex) => { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, tex); gl.uniform1i(at(name), unit); };

// Eight places on the front, from left to right, that move slowly: x, y, z and how much of the fire there stands in trees.
function anchors(base) {
  const K = 8, out = new Float32Array(K * 4); let view = '', last = 0, fuelAt = -9; const now = new Float32Array(K * 4);
  return (s) => {
    const f = base.front(s.view, s.arrival), r = base.camera(s.view).right, list = []; let sum = 0;
    for (let i = 0; i < f.length; i += 4) { const w = 0.03 + f[i + 3] ** 2; list.push([f[i] * r[0] + f[i + 1] * r[1] + f[i + 2] * r[2], i, w]); sum += w; }
    if (!list.length) return view === s.view ? out : null;
    list.sort((a, b) => a[0] - b[0]); let j = 0, left = list[0][2];
    for (let k = 0; k < K; k++) { // equal shares of the fire's strength
      let need = sum / K, x = 0, y = 0, z = 0; while (need > 1e-6 && j < list.length) { const t = Math.min(need, left), i = list[j][1]; x += t * f[i]; y += t * f[i + 1]; z += t * f[i + 2]; need -= t; left -= t; if (left <= 1e-6 && ++j < list.length) left = list[j][2]; }
      const got = sum / K - Math.max(need, 0); now[k * 4] = x / got; now[k * 4 + 1] = y / got; now[k * 4 + 2] = z / got;
    }
    if (view !== s.view || s.time - fuelAt > 0.5 || s.time < fuelAt) { // what burns there; twice a second is enough
      fuelAt = s.time; const p = base.flames(s.view), wide = Math.hypot(now[28] - now[0], now[30] - now[2]) / 6 + 0.01;
      for (let k = 0; k < K; k++) { let a = 0, w = 1e-6; for (let i = 0; i < p.length; i += 8) { const age = p[i + 3] + s.arrival; if (age < 0 || age > 3) continue; const g = Math.exp(-((p[i] - now[k * 4]) ** 2 + (p[i + 2] - now[k * 4 + 2]) ** 2) / (wide * wide)); a += g * p[i + 5]; w += g; } now[k * 4 + 3] = a / w; }
    }
    const k = view === s.view ? 1 - Math.exp(-Math.min(Math.abs(s.time - last), 1) / 1.6) : 1; for (let i = 0; i < out.length; i++) out[i] += (now[i] - out[i]) * k;
    view = s.view; last = s.time; return out;
  };
}

const RND = `uint mixUp(uint x) { x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16; return x; }
vec4 rnd(uint i) { uint a = mixUp(i), b = mixUp(a + 0x9e3779b9U); return vec4(a & 0xffffU, a >> 16, b & 0xffffU, b >> 16) / 65535.0; }
`;
const PUFF_VS = `${RND}
uniform mat4 uMatrix; uniform vec3 uRight, uUp, uSun; uniform vec4 uFront[8], uPath, uSize, uBelt, uLook, uCard; uniform vec3 uMid, uYoungB, uYoungD, uOldB, uOldD, uFire; uniform vec2 uWind; uniform float uTime, uFuel, uGlowTop, uFocus;
out vec2 vUv; out vec4 vLight, vK; out vec3 vBright, vDark, vGlow;
void main() {
  float j = uBelt.w > 0.0 ? uBelt.x - 1.0 - float(gl_InstanceID) : float(gl_InstanceID), age = pow((j + uBelt.z) / uBelt.x, 1.55);          // 0 just born, 1 gone; many young ones, so the foot is closed
  uint id = uint(int(uBelt.y) - int(j) + 100000); vec4 r = rnd(id * 3U), q = rnd(id * 3U + 1U), e = rnd(id * 3U + 2U);
  float f = 3.5 + (r.x - 0.5) * 7.0 * uFocus; int i = int(min(f, 6.0)); vec4 foot = mix(uFront[i], uFront[i + 1], f - float(i));
  float h = uPath.x * (1.0 - exp(-uPath.y * age)) / (1.0 - exp(-uPath.y)), along = uPath.z * pow(age, uPath.w), R = mix(uSize.x, uSize.y, pow(age, uSize.w));
  vec3 way = vec3(uWind.x, 0.0, uWind.y), o = normalize(vec3(q.xyz * 2.0 - 1.0) + 0.001) * pow(q.w, 0.45) * R * uSize.z;                    // where in the plume this puff is
  o += 0.10 * R * sin(uTime * (0.25 + 0.3 * e.x) + vec3(0.0, 2.0, 4.0) + 6.28 * e.y);
  vec3 p = mix(foot.xyz, uMid, uCard.w * sqrt(age)) + way * along + vec3(0.0, h, 0.0) + o * vec3(1.0, 0.8, 1.0);
  vec2 wind = vec2(dot(way, uRight), dot(way, uUp)); float s = R * (0.62 + 0.62 * r.y) * (1.0 + 0.45 * exp(-age * 14.0)), turn = uCard.x > 0.5 ? atan(wind.y + 0.0001, wind.x) + 0.35 * (r.z - 0.5) + 3.1416 * step(0.5, r.w) : 6.2832 * r.z; turn += (e.z - 0.5) * 0.9 * age;
  float torn = max(uLook.w * smoothstep(0.1, 1.0, age), 0.06 + 0.24 * exp(-age * 12.0)), a = (float(gl_VertexID) + 0.5) * 0.785398; vec2 c = vec2(cos(a), sin(a)) * 1.0824 * (0.95 - 0.25 * torn), t = vec2(cos(turn), sin(turn)), b = c * s * vec2(uCard.y, 1.0);   // eight corners, close to what is seen: little empty edge to paint
  p += uRight * (t.x * b.x - t.y * b.y) + uUp * (t.y * b.x + t.x * b.y); gl_Position = uMatrix * vec4(p, 1.0);
  float cell = floor(uCard.z + e.w * (15.99 - uCard.z)); vUv = (vec2(mod(cell, 4.0), 3.0 - floor(cell / 4.0)) + 0.5 + 0.5 * c) / 4.0;
  vec2 l = vec2(dot(uSun, uRight), dot(uSun, uUp)); vLight = vec4(t.x * l.x + t.y * l.y, t.x * l.y - t.y * l.x, -t.y, -t.x);                // the sun and "below", as the turned card sees them
  float side = clamp(0.5 + 0.55 * dot(o / (R * uSize.z), uSun), 0.0, 1.0), old = smoothstep(0.0, 0.55, age), soot = uFuel * smoothstep(0.12, 0.55, foot.w), pale = uFuel * (1.0 - smoothstep(0.05, 0.35, foot.w));
  vBright = mix(uYoungB, uOldB, old); vDark = mix(uYoungD, uOldD, old);
  vBright = mix(mix(vBright, vec3(0.45, 0.36, 0.30) * uBeltNight(), soot * (1.0 - 0.45 * old)), vec3(0.97, 0.95, 0.91) * uBeltNight(), 0.75 * pale); vDark = mix(mix(vDark, vec3(0.13, 0.10, 0.09) * uBeltNight(), soot * (1.0 - 0.40 * old)), vec3(0.66, 0.65, 0.64) * uBeltNight(), 0.75 * pale);
  vBright = mix(vDark, vBright, 0.42 + 0.58 * side); vGlow = uFire * exp(-max(h + o.y, 0.0) / uGlowTop) * (0.7 + 0.3 * sin(uTime * 0.9 + 6.28 * e.x));
  vK = vec4(smoothstep(0.0, uLook.x, age) * (1.0 - smoothstep(uLook.y, 1.0, age)) * uLook.z * (0.75 + 0.25 * r.y), torn, gl_Position.w, 1.0 / (0.7 * s));
}`.replace('void main() {', 'uniform float uNight; float uBeltNight() { return mix(1.0, 0.16, uNight); }\nvoid main() {').replaceAll('uBeltNight', 'dim');
const PUFF_FS = `uniform sampler2D uPuffs; uniform highp sampler2D uDepth; uniform vec2 uRes; in vec2 vUv; in vec4 vLight, vK; in vec3 vBright, vDark, vGlow; out vec4 o;
void main() {
  vec4 t = texture(uPuffs, vUv); float a = smoothstep(vK.y, vK.y + 0.66, t.a) * vK.x; if (a < 0.004) { o = vec4(0.0); return; }
  a *= clamp((texture(uDepth, gl_FragCoord.xy / uRes).r - vK.z) * vK.w + 0.35, 0.0, 1.0);                                                     // no hard line where the card enters the ground
  vec2 g = t.rg * 2.0 - 1.0; float l = t.b + 0.85 * dot(g, vLight.xy), u = clamp(t.b + dot(g, vLight.zw), 0.0, 1.0);
  o = vec4(mix(vDark, vBright, smoothstep(0.18, 0.92, l)) + vGlow * u, 1.0) * a;
}`;

// One plume of cards. set(state) gives, for each view, the path and the look of the plume.
function plume(gl, base, set) {
  const pic = sheet(gl, 'PUFFS'), pr = base.program(PUFF_VS, PUFF_FS), at = pr.at, places = anchors(base);
  return {
    draw(s) {
      const A = places(s), tex = pic.get(); if (!A || !tex) return; const o = set(s), c = base.camera(s.view), n = o.count, night = s.night ? 1 : 0, U = Math.hypot(s.wind[0], s.wind[1]) || 1e-3, w = [s.wind[0] / U, s.wind[1] / U], belt = (s.time * n) / o.life;
      let sun = SUN[s.view]; if (night) sun = [0.3, 0.8, 0.5]; const mid = [0, 0, 0]; for (let i = 0; i < 32; i += 4) for (let k = 0; k < 3; k++) mid[k] += A[i + k] / 8; const dim = (v, k = [0.13, 0.15, 0.20]) => (night ? v.map((x, i) => x * k[i]) : v);
      gl.useProgram(pr.p); gl.uniformMatrix4fv(at('uMatrix'), false, c.matrix); gl.uniform3fv(at('uRight'), c.right); gl.uniform3fv(at('uUp'), c.up); gl.uniform3fv(at('uSun'), sun); gl.uniform4fv(at('uFront[0]'), A); gl.uniform3fv(at('uMid'), mid);
      gl.uniform2fv(at('uWind'), w); gl.uniform1f(at('uTime'), s.time % 1256.637); gl.uniform1f(at('uNight'), night); gl.uniform1f(at('uFuel'), o.fuel ?? 0); gl.uniform1f(at('uFocus'), o.focus ?? 1); gl.uniform1f(at('uGlowTop'), o.glowTop * (night ? 1.9 : 1));
      gl.uniform4f(at('uPath'), o.rise, o.bend, o.reach * Math.min(Math.max(U / 5.4, 0.35), 1.8), o.bow); gl.uniform4f(at('uSize'), o.r0, o.r1, o.spread ?? 0.75, o.grow ?? 0.8);
      gl.uniform4f(at('uBelt'), n, Math.floor(belt), belt - Math.floor(belt), w[0] * c.forward[0] + w[1] * c.forward[2] > (o.up ? 9 : -0.15) ? 1 : 0); gl.uniform4f(at('uLook'), o.fadeIn ?? 0.045, o.fadeOut ?? 0.6, o.cover, o.tear ?? 0.4); gl.uniform4f(at('uCard'), o.along ? 1 : 0, o.stretch ?? 1.12, o.cells ?? 0, o.gather ?? 0);
      gl.uniform3fv(at('uYoungB'), dim(o.young[0])); gl.uniform3fv(at('uYoungD'), dim(o.young[1])); gl.uniform3fv(at('uOldB'), dim(o.old[0])); gl.uniform3fv(at('uOldD'), dim(o.old[1])); gl.uniform3fv(at('uFire'), o.fire.map((x) => x * (night ? 1.15 : 1)));
      gl.uniform2f(at('uRes'), s.width, s.height); bind(gl, at, 'uPuffs', 0, tex); bind(gl, at, 'uDepth', 1, base.depth); gl.drawArraysInstanced(gl.TRIANGLE_FAN, 0, 8, n);
    },
    free() { pic.free(); gl.deleteProgram(pr.p); },
  };
}

// The paths. Metres; far is the valley (a plume of 1300 m), near the hillside (40 m).
const FIRE = [0.44, 0.15, 0.03];
const SOFT = {
  far: { life: 46, rise: 1250, bend: 0.5, reach: 900, bow: 1.45, r0: 62, r1: 330, gather: 0.75, glowTop: 75, fire: FIRE, cover: 0.92, young: [[0.80, 0.73, 0.66], [0.36, 0.31, 0.29]], old: [[0.95, 0.93, 0.90], [0.56, 0.56, 0.59]] },
  near: { life: 15, rise: 46, bend: 0.4, reach: 44, bow: 1.3, r0: 2.0, r1: 11.5, gather: 0.35, glowTop: 5.5, fire: FIRE, cover: 0.90, young: [[0.66, 0.51, 0.40], [0.27, 0.20, 0.17]], old: [[0.80, 0.73, 0.65], [0.38, 0.34, 0.33]] },
};
const BENT = {
  far: { life: 60, rise: 820, bend: 2.6, reach: 3600, bow: 1.4, r0: 60, r1: 430, grow: 0.85, gather: 0.7, spread: 0.7, glowTop: 65, fire: FIRE, cover: 0.90, along: true, stretch: 1.45, cells: 6, tear: 0.62, fadeOut: 0.5, young: [[0.74, 0.65, 0.57], [0.33, 0.27, 0.25]], old: [[0.90, 0.87, 0.83], [0.55, 0.54, 0.56]] },
  near: { life: 13, rise: 21, bend: 1.7, reach: 80, bow: 1.3, r0: 1.7, r1: 10, gather: 0.2, spread: 0.7, glowTop: 4, fire: FIRE, cover: 0.88, along: true, stretch: 1.5, cells: 6, tear: 0.58, fadeOut: 0.55, young: [[0.66, 0.51, 0.40], [0.27, 0.20, 0.17]], old: [[0.80, 0.74, 0.67], [0.42, 0.38, 0.37]] },
};
const STEAM = {
  far: { life: 24, rise: 300, bend: 0.7, reach: 420, bow: 1.3, r0: 55, r1: 190, gather: 0.25, spread: 1.7, glowTop: 20, fire: [0, 0, 0], cover: 0.40, cells: 9, stretch: 1.3, tear: 0.75, fadeIn: 0.2, fadeOut: 0.4, young: [[0.90, 0.91, 0.93], [0.62, 0.65, 0.69]], old: [[0.86, 0.88, 0.91], [0.64, 0.67, 0.71]] },
  near: { life: 9, rise: 11, bend: 0.7, reach: 11, bow: 1.3, r0: 1.8, r1: 7, gather: 0.1, spread: 1.5, glowTop: 1, fire: [0, 0, 0], cover: 0.36, cells: 9, stretch: 1.3, tear: 0.75, fadeIn: 0.2, fadeOut: 0.4, young: [[0.90, 0.91, 0.93], [0.62, 0.65, 0.69]], old: [[0.86, 0.88, 0.91], [0.64, 0.67, 0.71]] },
};
// Simple: half of the cards, packed closer so that none floats alone. Level 3 ("Best picture"): half as many again, smaller at the foot.
const amount = (q, v) => (q > 2 ? { count: 130, r0: v.r0 * 0.72, r1: v.r1 * 0.95 } : q > 1 ? { count: 84 } : { count: 48, spread: 0.50, focus: 0.62 });
const soft = (s, q) => ({ ...SOFT[s.view], ...amount(q, SOFT[s.view]), fuel: s.on?.P7 ? 1 : 0 });
const bent = (s, q) => ({ ...BENT[s.view], ...amount(q, BENT[s.view]), fuel: s.on?.P7 ? 1 : 0 });

// Full pictures. A point of the land: eye + way * depth, because the depth is straight ahead.
const FULL_VS = `uniform vec3 uRight, uUp, uForward; uniform float uF, uWide; out vec2 vUv; out vec3 vWay;
void main() { vec2 p = vec2(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0); gl_Position = vec4(p, 0.0, 1.0); vUv = 0.5 + 0.5 * p; vWay = uForward + (uRight * p.x * uWide + uUp * p.y) / uF; }`;
function full(gl, base, fs, more) {
  const pr = base.program(FULL_VS, `in vec2 vUv; in vec3 vWay; out vec4 o; uniform vec3 uEye; uniform float uTime, uNight, uFull; uniform highp sampler2D uDepth; uniform sampler2D uNoise;\n${fs}`), at = pr.at;
  return {
    draw(s) {
      const c = base.camera(s.view); gl.useProgram(pr.p); gl.uniform3fv(at('uEye'), c.eye); gl.uniform3fv(at('uRight'), c.right); gl.uniform3fv(at('uUp'), c.up); gl.uniform3fv(at('uForward'), c.forward); gl.uniform1f(at('uF'), c.f); gl.uniform1f(at('uWide'), s.width / s.height);
      gl.uniform1f(at('uTime'), s.time % 3600); gl.uniform1f(at('uNight'), s.night ? 1 : 0); gl.uniform1f(at('uFull'), s.quality > 1 ? 1 : 0); bind(gl, at, 'uDepth', 0, base.depth); bind(gl, at, 'uNoise', 1, base.noise);
      if (more && more(s, at, c) === false) return; gl.drawArrays(gl.TRIANGLES, 0, 3);
    },
    free() { gl.deleteProgram(pr.p); },
  };
}

// P8: one flat sheet of smoke below one height: how long the look goes through it, and one picture of its patches. From above it lies in the valley, from
// inside it the low trees stand in it. 3 to 4 reads.
const VALLEY = `uniform vec4 uSheet; uniform vec2 uDrift;                       // height, how deep until it is thick, size of the patches, how far it reaches
void main() {
  float d = min(texture(uDepth, vUv).r, 30000.0), up = vWay.y, top = (uSheet.x - uEye.y) / (abs(up) < 0.002 ? 0.002 : up); bool in_ = uEye.y < uSheet.x; if (!in_ && (up > -0.002 || top > d)) { o = vec4(0.0); return; }
  float t0 = in_ ? 0.0 : top, t1 = in_ && up > 0.0 ? min(d, top) : d, deep = in_ ? 1.0 - exp(-max(t1 - 7.0, 0.0) / uSheet.y) : 1.0 - exp((t1 - t0) * up / uSheet.y), t = in_ ? min(t1, 45.0) : t0;
  vec2 q = (uEye.xz + vWay.xz * t) / uSheet.z; float a = texture(uNoise, q - uDrift * uTime).g, b = texture(uNoise, q * 2.7 + uDrift * 1.7 * uTime).a, n = 0.68 * a + 0.32 * b, e = uFull > 0.5 ? texture(uNoise, q - uDrift * uTime + vec2(-0.016, 0.012)).g : 0.5 + 0.7 * (a - 0.5);
  float k = deep * smoothstep(0.28, 0.62, n + 0.12 * deep) * 0.90 * (1.0 - smoothstep(0.6, 1.0, min(t, 0.99 * uSheet.w * (in_ ? 0.6 : 1.0)) / uSheet.w)) * (in_ ? 1.0 : smoothstep(0.0, 0.05, t / uSheet.w));
  float l = clamp(0.66 + 2.4 * (a - e) + 0.5 * (n - 0.5), 0.0, 1.0); vec3 c = mix(vec3(0.56, 0.52, 0.50), vec3(0.94, 0.89, 0.82), l); o = vec4(mix(c, c * vec3(0.13, 0.15, 0.20), uNight), 1.0) * k;
}`;

// P12: every colour goes to copper; slow patches of thicker smoke, haze with the distance, a small red sun. The fire stays bright. 4 reads, simple: 3.
const COPPER = `uniform sampler2D uPicture, uClear; uniform vec3 uSun; uniform vec2 uScale;
void main() {
  vec3 c = texture(uPicture, vUv).rgb; float d = texture(uDepth, vUv).r, sky = step(30000.0, d) * smoothstep(-0.012, -0.002, normalize(vWay).y), g = dot(c, vec3(0.32, 0.52, 0.16)), hot = smoothstep(0.30, 0.62, c.r - c.b) * smoothstep(0.66, 0.92, c.r); vec3 w = normalize(vWay);
  vec2 q = sky > 0.5 ? w.xz / (max(w.y, 0.0) + 0.16) * vec2(0.10, 0.17) : (uEye.xz + vWay.xz * min(d, 30000.0)) * uScale.x; float n = uFull > 0.5 ? texture(uNoise, q + vec2(0.006, 0.002) * uTime).g : 0.55, band = smoothstep(0.32, 0.68, n), s = max(dot(w, uSun), 0.0);
  vec3 clear = texture(uClear, vUv).rgb; float smoke = max(smoothstep(0.10, 0.40, length(c - clear)), 1.0 - smoothstep(0.10, 0.85, (c.b - c.r + 0.01) / max(clear.b - clear.r, 0.06))); vec3 dim = mix(vec3(g), c, 0.36) * vec3(0.96, 0.585, 0.30), air = mix(vec3(0.80, 0.50, 0.215), vec3(0.55, 0.30, 0.13), clamp(w.y * 1.7, 0.0, 1.0));      // smoke takes the blue out of the sky
  vec3 land = mix(dim * mix(0.64, 1.02, band), air * 0.86, (1.0 - exp(-min(d, 30000.0) * uScale.y)) * 0.66 + 0.34 * smoothstep(9000.0, 15000.0, d)), up = air * mix(0.84, 1.10, band) + vec3(0.17, 0.11, 0.05) * pow(s, 7.0);
  up = mix(up, vec3(0.93, 0.30, 0.10), smoothstep(0.99950, 0.99965, s) * mix(0.75, 1.0, band)); up = mix(up, dim * 0.88, smoke);
  o = vec4(mix(mix(mix(land, up, sky), c, hot), c * vec3(1.0, 0.86, 0.72), uNight), 1.0);
}`;

// P13: dark blue land when the picture is still a day; red light near the front, on the ground and in the air above it. 2 reads and eight lights without a read.
const NIGHT = `uniform sampler2D uPicture; uniform vec4 uFront[8], uSpot[8]; uniform vec3 uSize;                                                    // reach on the ground, reach in the air, strength
void main() {
  vec3 c = texture(uPicture, vUv).rgb; float d = texture(uDepth, vUv).r, sky = step(30000.0, d) * smoothstep(-0.012, -0.002, normalize(vWay).y), g = dot(c, vec3(0.3, 0.5, 0.2)), hot = smoothstep(0.30, 0.60, c.r - c.b) * smoothstep(0.60, 0.88, c.r);
  vec3 dark = mix(vec3(g), c, 0.45) * mix(vec3(0.13, 0.165, 0.25), vec3(0.06, 0.08, 0.15), sky), r = mix(mix(dark, c, uNight), c, hot), p = uEye + vWay * d; float land = 0.0, air = 0.0; int hop = uFull > 0.5 ? 1 : 2;      // simple: every second light
  for (int i = 0; i < 8; i += hop) { vec3 v = p - uFront[i].xyz; land += uFront[i].w / (1.0 + dot(v, v) * uSize.x); vec2 a = (vUv - uSpot[i].xy) * vec2(uSpot[i].w, 1.0); a.y *= a.y > 0.0 ? 0.55 : 1.6; air += uFront[i].w / (1.0 + dot(a, a) * uSize.y); }
  float beat = 0.95 + 0.05 * sin(uTime * 1.7); beat *= float(hop) / 8.0; land *= (1.0 - sky) * beat; air *= beat;
  r += (r * 2.2 + 0.05) * vec3(1.0, 0.34, 0.10) * land * uSize.z * (1.0 - hot) + vec3(0.62, 0.17, 0.045) * air * (0.55 + 0.9 * dot(r, vec3(0.6)));
  o = vec4(r, 1.0);
}`;

// P14: the cloud is one prepared picture. Noise that climbs pushes its parts, so it boils; it swells slowly. Only in the sky.
const STORM_VS = `uniform vec4 uBox; out vec2 vUv; void main() { vec2 c = vec2(gl_VertexID & 1, gl_VertexID >> 1); vUv = c; gl_Position = vec4((uBox.xy + (c - vec2(0.5, 0.0)) * uBox.zw) * 2.0 - 1.0, 0.0, 1.0); }`;
const STORM_FS = `uniform sampler2D uCloud, uNoise; uniform highp sampler2D uDepth; uniform vec2 uRes; uniform vec3 uLight; uniform float uTime, uNight, uFull, uFoot; in vec2 vUv; out vec4 o;
void main() {
  if (texture(uDepth, gl_FragCoord.xy / uRes).r < 30000.0) { o = vec4(0.0); return; }
  vec2 q = vUv, n = texture(uNoise, vec2(q.x * 0.42, q.y * 0.42 - 0.010 * uTime)).ga - 0.5; q += n * vec2(0.045, 0.040) * smoothstep(0.02, 0.30, q.y);
  if (uFull > 0.5) q += (texture(uNoise, vec2(vUv.x * 1.5 + 0.004 * uTime, vUv.y * 1.5 - 0.022 * uTime)).ag - 0.5) * 0.028;
  vec4 t = texture(uCloud, q); t.a *= smoothstep(uFoot, uFoot + 0.035, gl_FragCoord.y / uRes.y); vec2 g = t.rg * 2.0 - 1.0; float l = t.b + 0.50 * dot(g, uLight.xy), foot = 1.0 - smoothstep(0.10, 0.62, q.y);
  vec3 c = mix(vec3(0.40, 0.41, 0.46), vec3(0.98, 0.95, 0.90), smoothstep(0.10, 1.02, l)); c = mix(c, c * vec3(0.72, 0.64, 0.58), foot); c = mix(c, c * vec3(0.13, 0.15, 0.20) + vec3(0.34, 0.10, 0.03) * foot * clamp(t.b - g.y, 0.0, 1.0), uNight);
  o = vec4(c, 1.0) * t.a * smoothstep(0.0, 0.06, q.x) * smoothstep(1.0, 0.94, q.x) * smoothstep(1.0, 0.95, q.y);
}`;

// P18: the land gets darker, burnt ground gets a wet shine, far things go grey; then lines of rain, then a few puffs of steam.
const WET = `uniform highp sampler2D uArrival; uniform float uAge, uFog, uShine;
void main() {
  float d = texture(uDepth, vUv).r, sky = step(30000.0, d) * smoothstep(-0.012, -0.002, normalize(vWay).y), old = uFull * smoothstep(0.5, 3.0, texture(uArrival, vUv).r + uAge) * (1.0 - sky), fog = 1.0 - exp(-min(d, 30000.0) * uFog); vec3 p = uEye + vWay * min(d, 30000.0), w = normalize(vWay);
  float n = uFull > 0.5 ? texture(uNoise, sky > 0.5 ? w.xz / (max(w.y, 0.0) + 0.2) * 0.12 + 0.004 * uTime : p.xz * uFog * 14.0 + vec2(0.0, 0.02 * uTime)).g : 0.5;
  vec3 grey = mix(vec3(0.44, 0.47, 0.51), vec3(0.62, 0.65, 0.69), smoothstep(0.3, 0.7, n)) * (1.0 - 0.25 * sky * clamp(w.y * 2.0, 0.0, 1.0)); float shine = old * smoothstep(0.50, 0.70, n) * uShine, a = mix(max(0.34, 0.80 * fog), 0.88, sky);
  vec3 c = mix(vec3(0.07, 0.08, 0.09), grey, max(fog, sky)) * a + vec3(0.60, 0.65, 0.70) * shine; o = vec4(mix(c, c * vec3(0.10, 0.12, 0.17), uNight), min(a + 0.5 * shine, 1.0));
}`;
const RAIN_VS = `${RND} uniform vec4 uRain; out vec2 vX; out float vA;                                                                         // time, lean, width of a line, how wide the picture is
void main() {
  vec4 r = rnd(uint(gl_InstanceID)); float near = r.z, turn = floor(uRain.x * (1.1 + 0.7 * near) + r.x), y = 1.25 - 2.5 * fract(uRain.x * (1.1 + 0.7 * near) + r.x), x = rnd(uint(gl_InstanceID) + 4096U * uint(int(turn) & 1023)).y * 2.6 - 1.3, len = 0.07 + 0.13 * near;
  vec2 c = vec2(gl_VertexID & 1, gl_VertexID >> 1); vX = c; vA = 0.24 + 0.38 * near; float s = c.y * len; gl_Position = vec4(x + uRain.y * (y + s) + (c.x - 0.5) * uRain.z * (0.7 + 0.8 * near), y + s, 0.0, 1.0);
}`;
const RAIN_FS = `uniform float uNight; in vec2 vX; in float vA; out vec4 o; void main() { float a = vA * (1.0 - abs(vX.x * 2.0 - 1.0)) * smoothstep(0.0, 0.4, vX.y) * (1.0 - smoothstep(0.6, 1.0, vX.y)); o = vec4(mix(vec3(0.86, 0.89, 0.93), vec3(0.30, 0.33, 0.40), uNight), 1.0) * a; }`;

const light = (base, s, sun = SUN[s.view]) => { const c = base.camera(s.view); return [dot(sun, c.right), dot(sun, c.up), -dot(sun, c.forward)]; };
export const SMOKE = [
  { id: 'P5', make: (gl, base) => { const p = plume(gl, base, (s) => soft(s, s.quality)); return { draw(s) { if (!s.on?.P6) p.draw(s); }, free: p.free }; } },
  { id: 'P6', make: (gl, base) => plume(gl, base, (s) => bent(s, s.quality)) },
  { id: 'P7', make: (gl, base) => { const p = plume(gl, base, (s) => ({ ...soft(s, s.quality), fuel: 1 })); return { draw(s) { if (!s.on?.P5 && !s.on?.P6) p.draw(s); }, free: p.free }; } },   // P5 and P6 take its colours themselves
  { id: 'P8', make: (gl, base) => full(gl, base, VALLEY, (s, at) => { const far = s.view === 'far'; gl.uniform4f(at('uSheet'), ...(far ? [300, 45, 2600, 9000] : [1.5, 13, 90, 260])); const U = Math.hypot(...s.wind) || 1; gl.uniform2f(at('uDrift'), (0.0028 * s.wind[0]) / U, (0.0028 * s.wind[1]) / U); }) },
  { id: 'P12', whole: true, make: (gl, base) => full(gl, base, COPPER, (s, at) => { const far = s.view === 'far', c = base.camera(s.view), v = [0, 1, 2].map((i) => c.forward[i] - 0.30 * c.right[i] + 0.42 * c.up[i]), l = Math.hypot(...v); gl.uniform3fv(at('uSun'), v.map((x) => x / l)); gl.uniform2f(at('uScale'), far ? 1 / 5200 : 1 / 90, far ? 1 / 5200 : 1 / 170); bind(gl, at, 'uPicture', 2, s.picture); bind(gl, at, 'uClear', 3, base.colour); }) },
  { id: 'P13', whole: true, make: (gl, base) => { const places = anchors(base); return full(gl, base, NIGHT, (s, at) => {
    const A = places(s), far = s.view === 'far', f = new Float32Array(32), q = new Float32Array(32); if (A) for (let i = 0; i < 8; i++) { const u = base.project(s.view, A[i * 4], A[i * 4 + 1], A[i * 4 + 2]); f.set([A[i * 4], A[i * 4 + 1], A[i * 4 + 2], u[2] > 0 ? 1 : 0], i * 4); q.set([u[0], u[1], 0, s.width / s.height], i * 4); }
    gl.uniform4fv(at('uFront[0]'), f); gl.uniform4fv(at('uSpot[0]'), q); gl.uniform3f(at('uSize'), ...(far ? [1 / 190 ** 2, 170, 4.2] : [1 / 5 ** 2, 40, 2.6])); bind(gl, at, 'uPicture', 2, s.picture);
  }); } },
  { id: 'P14', make: (gl, base) => {
    const pic = sheet(gl, 'STORM'), pr = base.program(STORM_VS, STORM_FS), at = pr.at, places = anchors(base);
    return { draw(s) {
      const A = places(s), tex = pic.get(); if (!A || !tex) return; const far = s.view === 'far', c = base.camera(s.view); let x = 0, y = 0, z = 0; for (let i = 0; i < 32; i += 4) { x += A[i] / 8; y += A[i + 1] / 8; z += A[i + 2] / 8; } const u = base.project(s.view, x, y, z), swell = 1 + 0.05 * Math.sin(s.time * 0.105), w = (far ? 1.12 : 1.5) * swell;
      gl.useProgram(pr.p); gl.uniform4f(at('uBox'), Math.min(Math.max(u[0], 0.35), 0.65), far ? u[1] + 0.02 : u[1], w, (w * s.width) / s.height); gl.uniform3fv(at('uLight'), light(base, s, s.night ? [0.3, 0.8, 0.5] : undefined)); gl.uniform1f(at('uTime'), s.time % 3600); gl.uniform1f(at('uNight'), s.night ? 1 : 0); gl.uniform1f(at('uFull'), s.quality > 1 ? 1 : 0); gl.uniform2f(at('uRes'), s.width, s.height); gl.uniform1f(at('uFoot'), far ? 0.5 - (0.5 * c.f * c.forward[1]) / c.up[1] - 0.004 : 0);
      bind(gl, at, 'uCloud', 0, tex); bind(gl, at, 'uDepth', 1, base.depth); bind(gl, at, 'uNoise', 2, base.noise); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
    }, free() { pic.free(); gl.deleteProgram(pr.p); } };
  } },
  { id: 'P18', make: (gl, base) => {
    const wet = full(gl, base, WET, (s, at) => { gl.uniform1f(at('uAge'), s.arrival); gl.uniform1f(at('uShine'), s.on?.P15 ? 0.30 : 0.10);   // bare burnt ground shines, grass does not
      gl.uniform1f(at('uFog'), s.view === 'far' ? 1 / 3600 : 1 / 95); bind(gl, at, 'uArrival', 2, base.arrival); }), steam = plume(gl, base, (s) => ({ ...STEAM[s.view], count: s.quality > 1 ? 36 : 16 })), pr = base.program(RAIN_VS, RAIN_FS), at = pr.at;
    return { draw(s) {
      wet.draw(s); steam.draw(s); gl.useProgram(pr.p); gl.uniform4f(at('uRain'), s.time % 600, 0.10, 3.2 / Math.max(s.width, 180), 0); gl.uniform1f(at('uNight'), s.night ? 1 : 0); gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, s.quality > 1 ? 260 : 110);
    }, free() { wet.free(); steam.free(); gl.deleteProgram(pr.p); } };
  } },
];
