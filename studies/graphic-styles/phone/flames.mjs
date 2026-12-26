// Draws the sheet of flames of the phone looks and writes it as text: phone/flames.js. Run it only when the flames change.
//   PLAYWRIGHT_FROM=/path/package.json node phone/flames.mjs
// The sheet: 512 x 512, 8 moments across and 4 down, 32 in all, that repeat without a jump. Red: how hot (0 dark red, 1 yellow
// white). Green: how much it covers. The shape is that of sketch H5 (folded sheets of hot gas), cut out as one flame.
import { writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { makeNoise, noiseTexture } from '../noise.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const { chromium } = createRequire(process.env.PLAYWRIGHT_FROM ? pathToFileURL(process.env.PLAYWRIGHT_FROM) : import.meta.url)('@playwright/test');
const FS = `#version 300 es
precision highp float; precision highp sampler3D;
uniform sampler3D uNoise; out vec4 o;
float n4(vec3 p) { return textureLod(uNoise, p / 8.0, 0.0).g; }
float k;                                             // the moment, 0 to 1
// Noise that climbs by "way" in one turn and is the same again at the end: two copies, one fades in while the other fades out.
float climb(vec3 p, float way) { float a = n4(p - vec3(0.0, way * k, 0.0)), b = n4(p - vec3(0.0, way * (k - 1.0), 0.0)); return 0.5 + (mix(a, b, k) - 0.5) / sqrt(k * k + (1.0 - k) * (1.0 - k)); }
void main() {
  vec2 cell = vec2(8.0, 4.0), q = gl_FragCoord.xy / 512.0 * cell, id = floor(q), f = fract(q); k = (id.x + 8.0 * id.y) / 32.0;
  float X = f.x * 2.0 - 1.0, u = f.y * 1.06, T = 1.0, H = 0.0; const int N = 18;
  for (int i = 0; i < N; i++) {
    float z = (float(i) + 0.5) / float(N) * 2.0 - 1.0;
    float slow = climb(vec3(X * 0.8 + 1.3, u * 0.5, z * 0.5 + 2.0), 1.0), wx = climb(vec3(X * 0.9 + 5.0, u * 1.0, z * 0.9), 2.0) - 0.5;
    float x = X + wx * (0.15 + 1.2 * u), wide = mix(0.86, 0.50, clamp(u, 0.0, 1.0));
    float g = 1.0 - abs(1.3 * climb(vec3(x * 1.9 + 3.0, u * 0.62, z * 1.5), 2.0) + 0.7 * climb(vec3(x * 4.3 + 1.0, u * 1.5, z * 3.1 + 4.0), 4.0) - 1.0) * 4.2;   // narrow sheets, much taller than wide
    float room = 1.0 - x * x / (wide * wide) - z * z * 0.7 - 1.9 * smoothstep(0.10, 1.05, u + 1.9 * (0.5 - slow));
    g = clamp(g + room * 0.75 - 0.52 + 0.22 * (1.0 - smoothstep(0.0, 0.25, u)), 0.0, 1.0) * (1.0 - smoothstep(0.72, 0.96, abs(X))) * (1.0 - smoothstep(0.86, 0.98, f.y))
      * smoothstep(0.0, 0.22, f.y - 0.01 - 0.10 * X * X - 0.16 * max(wx + 0.15, 0.0));      // the foot is round and ragged: no straight edge on the ground
    float heat = clamp(0.08 + 0.92 * g + 0.36 * (1.0 - u) * (1.0 - u) - 0.16 * u, 0.0, 1.0), a = 1.0 - exp(-g * 7.0 / float(N) * 2.0);
    H += T * a * heat; T *= 1.0 - a;
  }
  float cover = 1.0 - T; o = vec4(cover > 0.004 ? H / cover : 0.25, cover, 0.0, 1.0);
}`;
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage(); await page.setContent('<canvas id=c width=512 height=512></canvas>');
await page.addScriptTag({ content: `${makeNoise}\n${noiseTexture}\nwindow.noiseTexture = noiseTexture;` });
const url = await page.evaluate((fs) => {
  const c = document.getElementById('c'), gl = c.getContext('webgl2', { preserveDrawingBuffer: true, alpha: false }), p = gl.createProgram();
  for (const [t, x] of [[gl.VERTEX_SHADER, '#version 300 es\nvoid main(){gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0,1);}'], [gl.FRAGMENT_SHADER, fs]]) { const s = gl.createShader(t); gl.shaderSource(s, x); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s)); gl.attachShader(p, s); }
  gl.linkProgram(p); gl.useProgram(p); window.noiseTexture(gl); gl.viewport(0, 0, 512, 512); gl.drawArrays(gl.TRIANGLES, 0, 3); return c.toDataURL('image/png');
}, FS);
await browser.close();
writeFileSync(join(here, 'flames.js'), `// Made by flames.mjs; do not change by hand. 8 x 4 moments of a flame; red: heat, green: cover. The first moment is at the bottom left.\nexport const FLAMES = '${url}';\n`);
if (process.argv[2]) writeFileSync(process.argv[2], Buffer.from(url.split(',')[1], 'base64'));
console.log('flames.js', Math.round(url.length / 1024), 'KB');
