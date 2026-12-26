// Makes the finished pictures of the land for the phone page and writes them as text: phone/base.js. Run it only when the land changes.
//   PLAYWRIGHT_FROM=/path/package.json node phone/base.mjs [folder for the pictures]          (its Chromium draws in software)
// Two views, 360 x 640, upright, without any fire: "far" is the land of the third page, "near" the hillside of the second.
// Each has a day and a night picture, the distance, the kind of ground, the time the fire arrives, and the places that burn.
import { mkdirSync, writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { HEAD } from '../compose.mjs';
import { TAIL2, shake } from '../compose-2.mjs';
import { landTextures, makeLand } from '../land.mjs';
import { makeNoise, noiseTexture } from '../noise.mjs';

const here = dirname(fileURLToPath(import.meta.url)), up = join(here, '..'), W = 360, H = 640, test = process.argv[2];
const { chromium } = createRequire(process.env.PLAYWRIGHT_FROM ? pathToFileURL(process.env.PLAYWRIGHT_FROM) : import.meta.url)('@playwright/test');

// eye, the point it looks at, and how narrow it looks. Half the height of the picture is 1 / f of the distance.
const CAMERA = { far: { eye: [3860, 760, 4250], at: [2960, 420, 2650], f: 1.25 }, near: { eye: [-15, 0, 7.5], up: 2.4, at: [0.5, 4.6, -6.5], f: 1.12 } };
const v3 = (a) => `vec3(${a.map((x) => x.toFixed(4)).join(',')})`;
const CAM = (c, name) => `void ${name}(in vec2 pixel, out vec3 ro, out vec3 rd) { ro = ${v3(c.eye)}; ${name === 'landCamera' ? 'gEye = ro;' : ''} vec3 w = normalize(${v3(c.at)} - ro), u = normalize(cross(w, vec3(0, 1, 0))), v = cross(u, w); vec2 q = (2.0 * pixel - uRes) / uRes.y; rd = normalize(q.x * u + q.y * v + ${c.f.toFixed(3)} * w); }
vec3 ahead() { return normalize(${v3(c.at)} - ${v3(c.eye)}); }
uniform int uPass; uniform float uDark; uniform vec4 uGrid;
`;
// Pass 0: the picture. 1: metres straight ahead, kind, cover, one number for each tree. 2: age of the fire at the start, its strength.
// 3 and 4: the places. 5 and 6: the trees. kind: 0 sky, 1 grass, 2 rock, 3 trunk, 4 leaves
const PLACE = 'vec2 c = floor(p), j = vec2(hash1(c + 0.7), hash1(c + 5.3)), xz = uGrid.xy + (c + 0.1 + 0.8 * j) * uGrid.zw;';
const NEAR = (c) => `${CAM(c, 'camera')}
float since(vec2 xz) { return abs(xz.y + 14.0) > 40.0 ? -800.0 : burnt(xz) + 12.0; }
float power(float z) { return (3.0 + 4.6 * noise2(vec2(z * 0.33, 3.0)) + 1.4 * noise2(vec2(z * 1.3, 7.0))) * frontMask(z); }
void mainImage(out vec4 o, in vec2 p) {
  if (uPass > 4) { vec2 b, c = floor(p) - 20.0; float H; o = vec4(0); if (treeAt(c, b, H)) o = uPass == 5 ? vec4(b.x, ground(b), b.y, H) : vec4(since(b), hash1(c + 0.5), 0, 0); return; }
  if (uPass > 2) { ${PLACE} if (uPass == 3) { o = vec4(j, ground(xz), since(xz)); return; }
    float crown = 0.0; vec2 cell = floor(xz / CELL); for (int i = 0; i < 9; i++) { vec2 b; float H; if (treeAt(cell + vec2(i % 3 - 1, i / 3 - 1), b, H)) crown = max(crown, 1.0 - smoothstep(1.2, 2.6, distance(b, xz))); } o = vec4(power(xz.y), crown, 0, 0); return; }
  vec3 ro, rd; float d; camera(p, ro, rd);
  if (uPass == 0) { gGlow = 0.0; gFront = -400.0; gNight = uDark; o = vec4(toneMap(keptBase(ro, rd, d)), 1.0); return; }
  float t = keptTrace(ro, rd); vec3 n; vec4 h = keptTrees(ro, rd, t > 0.0 ? t : 230.0, n); d = h.x > 0.0 ? h.x : t; if (d < 0.0) { o = uPass == 1 ? vec4(60000, 0, 0, 0) : vec4(-800, 0, 0, 0); return; }
  vec3 q = ro + rd * d; vec2 at = q.xz, cell; float H, id = hash1(floor(q.xz * 0.5)); if (h.x > 0.0) { cell = treeCell(h.z); treeAt(cell, at, H); id = hash1(cell + 0.5); }
  if (uPass == 1) o = vec4(d * dot(rd, ahead()), h.x > 0.0 ? 3.0 + step(0.5, h.y) : 1.0 + step(0.5, smoothstep(0.87, 0.70, groundNormal(q.xz).y)), h.x > 0.0 ? h.w : 0.0, id);
  else o = vec4(since(at), power(q.z) / 9.0, 0, 0);
}`;
const FAR = (c) => `float landArrival(vec2 xz) { return -400.0; }
${CAM(c, 'landCamera')}
float comes(vec2 xz) { if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -800.0; vec3 q = vec3(xz * 0.022, 1.0); return 45.0 - textureLod(uBurn, xz / 6400.0, 0.0).r + 2.4 * (n1(q) - 0.5) + 1.2 * (n1(q * 3.1) - 0.5); }
float power(vec2 xz) { vec4 b = textureLod(uBurn, xz / 6400.0, 0.0), g = textureLod(uLand, xz / 6400.0, 0.0); float s = b.g * (1.0 - 0.8 * b.a); return (10.0 + 46.0 * min(s, 0.8) + 14.0 * g.a) * (1.0 - 0.6 * smoothstep(0.50, 0.57, g.r)) * (1.0 - 0.92 * smoothstep(0.1, 0.5, b.a)) * (1.0 - smoothstep(0.7, 1.4, length(g.gb))) * (1.0 - smoothstep(0.8, 0.97, b.g)); }
void mainImage(out vec4 o, in vec2 p) {
  if (uPass > 2) { ${PLACE} gEye = vec3(xz.x, 0, xz.y); o = uPass == 3 ? vec4(j, landHeight(xz), comes(xz)) : vec4(power(xz), landForest(xz), 0, 0); return; }
  vec3 ro, rd; float d; landCamera(p, ro, rd);
  if (uPass == 0) { gGlow = 0.0; gNight = uDark; o = vec4(toneMap(landBase(ro, rd, LAND_SUN, mix(LAND_LIGHT, vec3(0.04, 0.055, 0.10), gNight), d)), 1.0); return; }
  d = landTrace(ro, rd); if (d < 0.0) { o = uPass == 1 ? vec4(60000, 0, 0, 0) : vec4(-800, 0, 0, 0); return; }
  vec3 q = ro + rd * d; vec4 l = landRead(q.xz); float rock = smoothstep(0.75, 1.3, length(l.gb));
  if (uPass == 1) o = vec4(d * dot(rd, ahead()), rock > 0.5 ? 2.0 : l.a > 0.32 ? 4.0 : 1.0, l.a, cells(vec3(q.xz * 0.105, 2.0)));
  else o = vec4(comes(q.xz), power(q.xz) / 60.0, 0, 0);
}`;

const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage(); await page.setContent('<canvas id=c></canvas>');
await page.addScriptTag({ content: `${makeNoise}\n${noiseTexture}\nwindow.noiseTexture = noiseTexture;\n${makeLand}\n${landTextures}\nwindow.landTextures = landTextures;` });
await page.evaluate(() => {
  const cv = document.getElementById('c'), gl = cv.getContext('webgl2', { preserveDrawingBuffer: true }), made = {}; gl.getExtension('EXT_color_buffer_float'); noiseTexture(gl); landTextures(gl);
  const sh = (t, x) => { const o = gl.createShader(t); gl.shaderSource(o, x); gl.compileShader(o); if (!gl.getShaderParameter(o, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(o)); return o; };
  const use = (fs, w, h, set) => {
    let p = made[fs]; if (!p) { p = made[fs] = gl.createProgram(); gl.attachShader(p, sh(gl.VERTEX_SHADER, '#version 300 es\nvoid main(){gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0,1);}')); gl.attachShader(p, sh(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p)); }
    gl.useProgram(p); const at = (n) => gl.getUniformLocation(p, n); gl.uniform1i(at('uLand'), 1); gl.uniform1i(at('uBurn'), 2); gl.uniform2f(at('uRes'), w, h); gl.uniform1f(at('uTime'), 0); gl.uniform1i(at('uPass'), set.pass ?? 0); gl.uniform1f(at('uDark'), set.dark ?? 0); if (set.grid) gl.uniform4fv(at('uGrid'), set.grid); gl.viewport(0, 0, w, h);
  };
  // Drawn at twice the size in strips, then made half as large: smooth edges
  window.picture = (fs, w, h, dark) => { cv.width = 2 * w; cv.height = 2 * h; use(fs, 2 * w, 2 * h, { dark }); gl.enable(gl.SCISSOR_TEST); for (let y = 0; y < 2 * h; y += 64) { gl.scissor(0, y, 2 * w, 64); gl.drawArrays(gl.TRIANGLES, 0, 3); gl.finish(); } gl.disable(gl.SCISSOR_TEST); const c = document.createElement('canvas'); c.width = w; c.height = h; const x = c.getContext('2d'); x.imageSmoothingQuality = 'high'; x.drawImage(cv, 0, 0, w, h); return c.toDataURL('image/jpeg', 0.86); };
  window.numbers = (fs, w, h, set) => { const t = gl.createTexture(); gl.activeTexture(gl.TEXTURE5); gl.bindTexture(gl.TEXTURE_2D, t); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA32F, w, h); const b = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, b); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t, 0); use(fs, w, h, set); gl.drawArrays(gl.TRIANGLES, 0, 3); const o = new Float32Array(w * h * 4); gl.readPixels(0, 0, w, h, gl.RGBA, gl.FLOAT, o); gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.deleteTexture(t); gl.deleteFramebuffer(b); const e = gl.getError(); if (e) throw new Error(`error of the graphics ${e}`); return Array.from(o); };
});
const full = (src) => HEAD + shake(up, src, ['land.glsl']) + TAIL2.replace('vec4(c.rgb,1.0)', 'c'), numbers = (src, w, h, set) => page.evaluate(([s, w, h, set]) => window.numbers(s, w, h, set), [full(src), w, h, set]);
const eye = CAMERA.near.eye; eye[1] = CAMERA.near.up + (await numbers(`void mainImage(out vec4 o, in vec2 p) { o = vec4(ground(vec2(${eye[0].toFixed(3)}, ${eye[2].toFixed(3)}))); }`, 1, 1, {}))[0];

const pack = (a) => gzipSync(Buffer.from(a.buffer, a.byteOffset, a.byteLength), { level: 9 }).toString('base64');
// 16 bits: the difference to the neighbour on the left, all low bytes first, then the high bytes. That packs well.
const pack16 = (a) => { const n = a.length, o = new Uint8Array(2 * n); for (let i = 0; i < n; i++) { const d = (a[i] - (i % W ? a[i - 1] : 0)) & 65535; o[i] = d & 255; o[n + i] = d >> 8; } return pack(o); };
const round = (a) => a.map((x) => Math.round(x * 100) / 100), out = { width: W, height: H, views: {} };
for (const [name, src, grid, nx, nz] of [['far', FAR(CAMERA.far), [1600, 1000, 20, 20], 140, 160], ['near', NEAR(CAMERA.near), [-14, -52, 0.8, 1.0], 40, 68]]) {
  const t0 = Date.now(), c = CAMERA[name], n = W * H, v = { eye: c.eye, at: c.at, f: c.f };
  for (const [k, dark] of [['day', 0], ['night', 1]]) { v[k] = await page.evaluate(([fs, w, h, d]) => window.picture(fs, w, h, d), [full(src), W, H, dark]); if (test) { mkdirSync(test, { recursive: true }); writeFileSync(join(test, `${name}-${k}.jpg`), Buffer.from(v[k].split(',')[1], 'base64')); } }
  const a = await numbers(src, W, H, { pass: 1 }), b = await numbers(src, W, H, { pass: 2 }), depth = new Uint16Array(n), kind = new Uint8Array(n * 4), age = new Uint16Array(n), b8 = (x) => Math.max(0, Math.min(255, Math.round(x * 255)));
  for (let i = 0; i < n; i++) { depth[i] = Math.min(65535, Math.round(Math.log2(1 + a[i * 4]) * 4096)); kind[i] = Math.round(a[i * 4 + 1]) * 60; kind[n + i] = b8(a[i * 4 + 2]); kind[2 * n + i] = b8(a[i * 4 + 3]); kind[3 * n + i] = b8(b[i * 4 + 1]); age[i] = Math.max(0, Math.min(65535, Math.round((b[i * 4] + 750) * 64))); }
  v.depth = pack16(depth); v.kind = pack(kind); v.arrival = pack16(age); // depth: log2(1 + metres) * 4096. age: (seconds + 750) * 64
  // The places that burn in the loop: x y z, age at the start, height of the flame, how much it stands in a tree, two random numbers
  const p = await numbers(src, nx, nz, { pass: 3, grid }), q = await numbers(src, nx, nz, { pass: 4, grid }), w = c.at.map((x, i) => x - c.eye[i]), away = (r) => (r[0] - c.eye[0]) * w[0] + (r[2] - c.eye[2]) * w[2];
  v.places = []; for (let j = 0; j < nz; j++) for (let i = 0; i < nx; i++) { const k = (j * nx + i) * 4, r = [grid[0] + (i + 0.1 + 0.8 * p[k]) * grid[2], p[k + 2], grid[1] + (j + 0.1 + 0.8 * p[k + 1]) * grid[3], p[k + 3], q[k], q[k + 1], p[k], p[k + 1]]; if (r[3] < 5 && r[3] > -12 && r[4] > (name === 'far' ? 5 : 0.8) && away(r) > 0) v.places.push(round(r)); }
  v.places.sort((a, b) => away(b) - away(a)); v.trees = [];
  if (name === 'near') { const s = await numbers(src, 40, 40, { pass: 5 }), u = await numbers(src, 40, 40, { pass: 6 }); for (let k = 0; k < s.length; k += 4) if (s[k + 3] > 0) v.trees.push(round([s[k], s[k + 1], s[k + 2], s[k + 3], u[k], u[k + 1]])); }
  out.views[name] = v; console.log(name, `${Date.now() - t0} ms, places ${v.places.length}, trees ${v.trees.length}`, Object.entries(v).filter(([, x]) => typeof x === 'string').map(([k, x]) => `${k} ${Math.round(x.length / 1024)} KB`).join(', '));
}
await browser.close();
const text = JSON.stringify(out); writeFileSync(join(here, 'base.js'), `// Made by base.mjs; do not change by hand.\nexport const BASE = ${text};\n`); console.log('base.js', Math.round(text.length / 1024), 'KB');
