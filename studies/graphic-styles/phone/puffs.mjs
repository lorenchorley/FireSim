// Draws the two prepared pictures of the phone's smoke and writes them as text, always the same: phone/puffs.js. Run it only when they change.
//   PLAYWRIGHT_FROM=/path/package.json node phone/puffs.mjs       PUFFS: 4 x 4 puffs, 512 x 512; STORM: one cloud, 384 x 384
// The colours are not colours. For light from any direction d in the picture: light = b + 2 (r - 0.5) d.x + 2 (g - 0.5) d.y, so a puff can turn and stays lit from the sun.
//   r: light from the right less light from the left   g: from above less from below   b: mean light   a: cover
// Rows from above: 1 and 2 round billows, 3 torn, 4 thin wisps.
import { writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { dirname, join } from 'node:path';
import { deflateSync, crc32 } from 'node:zlib';
import { makeNoise, noiseTexture } from '../noise.mjs';

const FS = (density, cells) => `#version 300 es
precision highp float; precision highp sampler3D; uniform sampler3D uNoise; uniform float uSize; out vec4 o; vec4 S;
float n4(vec3 p) { return textureLod(uNoise, p / 8.0, 0.0).g; }
float cells(vec3 p) { return textureLod(uNoise, p / 8.0, 0.0).b; }
${density}
float lit(vec3 p, vec3 d) { float s = 0.0; for (int i = 0; i < 7; i++) s += dens(p + d * (0.035 + 0.085 * float(i))) * 0.085; return exp(-s * S.w); }
void main() {
  vec2 q = gl_FragCoord.xy / uSize * ${cells}.0, c = floor(q); q = (fract(q) * 2.0 - 1.0) * 1.04; float k = c.x + (${cells}.0 - 1.0 - c.y) * ${cells}.0; setup(k);
  float T = 1.0, w = 0.0; vec3 L = vec3(0.0);
  for (int i = 0; i < 56; i++) {
    vec3 p = vec3(q, 1.0 - (float(i) + 0.5) / 28.0); float d = dens(p); if (d < 0.004) continue;
    float a = (1.0 - exp(-d * S.z / 28.0)) * T; T -= a; w += a;
    float r = lit(p, vec3(1, 0, 0)), l = lit(p, vec3(-1, 0, 0)), u = lit(p, vec3(0, 1, 0)), n = lit(p, vec3(0, -1, 0)), f = lit(p, vec3(0, 0, 1)), b = lit(p, vec3(0, 0, -1));
    L += a * vec3(0.5 * (r - l), 0.5 * (u - n), (r + l + u + n + f + b) / 6.0);
  }
  L = w > 0.002 ? L / w : vec3(0.0, 0.0, 0.55); float a = 1.0 - T; L.xy *= smoothstep(0.0, 0.05, a); L.z = mix(0.55, L.z, smoothstep(0.0, 0.05, a));
  o = vec4(0.5 + 0.5 * clamp(L.xy * 1.6, -1.0, 1.0), clamp(L.z * 1.15, 0.0, 1.0), a);
}`;
const PUFF = `void setup(float k) { S = vec4(k * 1.37 + 0.6, floor(k / 4.0), 7.0, 4.2); if (S.y > 1.5) S.zw = vec2(4.6, 3.2); if (S.y > 2.5) S.zw = vec2(3.2, 2.4); }
float dens(vec3 p) {
  float edge = 1.0 - smoothstep(0.74, 0.99, length(p.xy)); if (edge <= 0.0) return 0.0;
  vec3 o = vec3(S.x * 2.3, S.x * 4.1, S.x * 1.7), q = p + 0.55 * (vec3(n4(p * 1.1 + o), n4(p * 1.1 + o.yzx + 3.0), n4(p * 1.1 + o.zxy + 6.0)) - 0.5);
  float r = length(q * (S.y > 2.5 ? vec3(0.95, 1.30, 1.0) : vec3(1.0))), n = 0.6 * n4(p * 1.5 + o.zxy) + 0.4 * n4(p * 3.9 + o.yzx), hill = 0.62 * cells(q * 1.45 + o) + 0.38 * cells(q * 3.3 + o.zxy);
  float wild = S.y < 1.5 ? 0.45 : S.y < 2.5 ? 0.85 : 1.15, body = 0.90 - r + (S.y < 1.5 ? 0.42 : 0.26) * (hill - 0.55) + wild * 2.1 * (n - 0.5) * (0.35 + 0.65 * r);
  return smoothstep(0.0, S.y < 1.5 ? 0.30 : 0.55, body) * edge;
}`;
// A cloud over a fire: a trunk from below, heads that swell above it, a dark foot and a veil that spreads to one side at the top.
const STORM = `void setup(float k) { S = vec4(0.0, 0.0, 30.0, 7.0); }
float ball(vec3 p, vec3 c, float r) { return r - length((p - c) * vec3(1.0, 1.10, 1.0)); }
float mx(float a, float b) { float h = clamp(0.5 + 0.5 * (a - b) / 0.16, 0.0, 1.0); return mix(b, a, h) + 0.16 * h * (1.0 - h); }
float dens(vec3 p) {
  vec3 q = p + 0.42 * (vec3(n4(p * 1.0 + 1.0), n4(p * 1.0 + 4.0), n4(p * 1.0 + 7.0)) - 0.5) + 0.12 * (vec3(n4(p * 3.0 + 2.0), n4(p * 3.0 + 5.0), n4(p * 3.0 + 8.0)) - 0.5);
  float b = ball(q, vec3(-0.06, 0.40, 0.0), 0.36); b = mx(b, ball(q, vec3(-0.36, 0.12, 0.05), 0.30)); b = mx(b, ball(q, vec3(0.30, 0.18, 0.0), 0.34)); b = mx(b, ball(q, vec3(0.02, 0.02, 0.14), 0.36));
  b = mx(b, ball(q, vec3(-0.55, -0.10, -0.05), 0.20)); b = mx(b, ball(q, vec3(0.57, -0.04, -0.1), 0.21)); b = mx(b, 0.20 + 0.10 * smoothstep(-0.1, -0.9, q.y) - length(vec2(q.x + 0.02 - 0.14 * q.y, q.z)) - 2.0 * max(q.y, 0.0));
  float hill = 0.50 * cells(q * 1.9 + 2.7) + 0.32 * cells(q * 4.1 + 5.1) + 0.18 * cells(q * 8.3 + 1.3), n = n4(p * 5.0 + 1.3);
  float d = smoothstep(0.0, 0.07, b + 0.24 * (hill - 0.52) + 0.16 * (n - 0.5)), v = 1.0 - length((p - vec3(0.30, 0.66, -0.1)) * vec3(1.45, 6.5, 1.6)) + 1.1 * (n4(p * vec3(1.6, 3.4, 1.6) + 4.0) - 0.5);
  return max(d * smoothstep(-0.99, -0.45, p.y + 0.5 * (n - 0.5)), smoothstep(0.0, 0.8, v) * 0.10) * (1.0 - smoothstep(0.86, 0.99, max(abs(p.x), p.y)));
}`;

const png = (w, h, px) => { // rows from above; colour is not multiplied by cover
  const chunk = (t, d) => { const b = Buffer.concat([Buffer.from(t), d]), o = Buffer.alloc(b.length + 8); o.writeUInt32BE(d.length); b.copy(o, 4); o.writeUInt32BE(crc32(b) >>> 0, b.length + 4); return o; };
  const raw = Buffer.alloc((w * 4 + 1) * h); for (let y = 0; y < h; y++) { const at = y * (w * 4 + 1); raw[at] = 1; for (let x = 0; x < w * 4; x++) { const i = (h - 1 - y) * w * 4 + x; raw[at + 1 + x] = px[i] - (x < 4 ? 0 : px[i - 4]); } }
  const head = Buffer.alloc(13); head.writeUInt32BE(w); head.writeUInt32BE(h, 4); head.set([8, 6, 0, 0, 0], 8); return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
};
const here = dirname(fileURLToPath(import.meta.url)), { chromium } = createRequire(process.env.PLAYWRIGHT_FROM ? pathToFileURL(process.env.PLAYWRIGHT_FROM) : import.meta.url)('@playwright/test');
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] }), page = await browser.newPage();
await page.setContent('<canvas id=c></canvas>'); await page.addScriptTag({ content: `${makeNoise}\n${noiseTexture}\nwindow.noiseTexture = noiseTexture;` });
let text = '// Made by puffs.mjs; do not change by hand. What the four channels mean is written there.\n';
for (const [name, size, fs] of [['puffs', 512, FS(PUFF, 4)], ['storm', 384, FS(STORM, 1)]]) {
  const r = await page.evaluate(([size, fs]) => {
    const cv = document.createElement('canvas'); cv.width = cv.height = size; const gl = cv.getContext('webgl2', { alpha: true, premultipliedAlpha: false, antialias: false, preserveDrawingBuffer: true });
    const p = gl.createProgram(); for (const [t, s] of [[gl.VERTEX_SHADER, '#version 300 es\nvoid main(){gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0,1);}'], [gl.FRAGMENT_SHADER, fs]]) { const o = gl.createShader(t); gl.shaderSource(o, s); gl.compileShader(o); if (!gl.getShaderParameter(o, gl.COMPILE_STATUS)) return { err: gl.getShaderInfoLog(o) }; gl.attachShader(p, o); }
    gl.linkProgram(p); gl.useProgram(p); window.noiseTexture(gl); gl.uniform1f(gl.getUniformLocation(p, 'uSize'), size); gl.viewport(0, 0, size, size); gl.enable(gl.SCISSOR_TEST);
    const b = new Uint8Array(size * size * 4), one = new Uint8Array(4); for (let y = 0; y < size; y += 32) { gl.scissor(0, y, size, 32); gl.drawArrays(gl.TRIANGLES, 0, 3); gl.readPixels(0, y, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, one); }
    gl.readPixels(0, 0, size, size, gl.RGBA, gl.UNSIGNED_BYTE, b); let s = ''; for (let i = 0; i < b.length; i += 8192) s += String.fromCharCode(...b.subarray(i, i + 8192)); return { px: btoa(s) };
  }, [size, fs]);
  if (r.err) { console.log(name, 'FAILED', r.err); process.exitCode = 1; continue; }
  const px = Buffer.from(r.px, 'base64'); for (let i = 0; i < px.length; i += 4) if (px[i + 3] === 0) { px[i] = px[i + 1] = 128; px[i + 2] = 160; }
  const f = png(size, size, px); text += `export const ${name.toUpperCase()} = 'data:image/png;base64,${f.toString('base64')}';\n`; if (process.argv[2]) writeFileSync(join(process.argv[2], `${name}.png`), f); console.log(name, Math.round(f.length / 1024), 'KB');
}
await browser.close(); if (!process.exitCode) writeFileSync(join(here, 'puffs.js'), text);
