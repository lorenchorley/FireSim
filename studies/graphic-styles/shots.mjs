// Pictures of the sketches for checking by eye, and the still pictures of the page. Needs @playwright/test (PLAYWRIGHT_FROM: a package.json that has it); its Chromium draws in software.
//   node shots.mjs                 all sketches at two moments, 320 x 180, in shots/
//   node shots.mjs g04 g09         only these ("today-wide", "today-near", "today-ground" are today's look)
//   node shots.mjs --stills        one picture for each, as jpeg, in stills/ (build.mjs puts them in the page)
//   W=640 TIMES=11.96,12.04 node shots.mjs   another size, other moments
//   node shots.mjs 2 h01 ...       the same for the second page (h01 to h20, "before-near" and so on); 2 --stills, 2 --page too
//   node shots.mjs 3 j01 ...       the same for the third page (j01 to j20, "before-far", "before-above", "before-gully")
//   node shots.mjs --page          pictures of graphic-styles.html
import { writeFileSync, mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { dirname, join } from 'node:path';
import { VIEWS, everything, full } from './compose.mjs';
import { everything2, full2 } from './compose-2.mjs';
import { VIEWS3, everything3 } from './compose-3.mjs';
import { landTextures, makeLand } from './land.mjs';
import { makeNoise, noiseTexture } from './noise.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const { chromium } = createRequire(process.env.PLAYWRIGHT_FROM ? pathToFileURL(process.env.PLAYWRIGHT_FROM) : import.meta.url)('@playwright/test');
const args = process.argv.slice(2), stills = args.includes('--stills'), third = args.includes('3'), second = third || args.includes('2'), names = args.filter((a) => !a.startsWith('--') && a !== '2' && a !== '3');
const W = Number(process.env.W || 320), H = Math.round((W * 9) / 16);
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });

if (args.includes('--page')) {
  await (await import('./shots-page.mjs')).shoot(browser, here, third ? 3 : second ? 2 : 1);
} else {
  const { scene, list } = second ? { scene: '', list: third ? everything3(here) : everything2(here) } : everything(here);
  const page = await browser.newPage();
  await page.setContent('<canvas id=c></canvas>');
  await page.addScriptTag({ content: `${makeNoise}\n${noiseTexture}\nwindow.noiseTexture = noiseTexture;\n${makeLand}\n${landTextures}\nwindow.landTextures = landTextures;` });
  let bad = 0;
  for (const s of list) {
    if (names.length && !names.includes(s.id)) continue;
    const view = VIEWS3[s.view];
    const fs = second ? full2(s.src) : full(scene, s.src);
    const times = process.env.TIMES ? process.env.TIMES.split(',').map(Number) : stills ? [s.at ?? 5] : [2.3, 7.1];
    const r = await page.evaluate(([fs, view, times, W, H, type, second, third]) => {
      const cv = document.getElementById('c'); cv.width = W; cv.height = H;
      const gl = cv.getContext('webgl2', { preserveDrawingBuffer: true }); if (!gl) return { err: 'no WebGL 2' };
      const sh = (t, x) => { const o = gl.createShader(t); gl.shaderSource(o, x); gl.compileShader(o); return o; };
      const p = gl.createProgram(), f = sh(gl.FRAGMENT_SHADER, fs);
      if (!gl.getShaderParameter(f, gl.COMPILE_STATUS)) return { err: gl.getShaderInfoLog(f) };
      gl.attachShader(p, sh(gl.VERTEX_SHADER, '#version 300 es\nvoid main(){gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0,1);}')); gl.attachShader(p, f); gl.linkProgram(p);
      if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return { err: gl.getProgramInfoLog(p) };
      gl.useProgram(p); if (second && !window.noise) { window.noise = noiseTexture(gl); if (third) landTextures(gl); } if (third) { gl.uniform1i(gl.getUniformLocation(p, 'uLand'), 1); gl.uniform1i(gl.getUniformLocation(p, 'uBurn'), 2); } gl.viewport(0, 0, W, H);
      gl.uniform2f(gl.getUniformLocation(p, 'uRes'), W, H); gl.uniform1i(gl.getUniformLocation(p, 'uView'), view);
      const out = [], ms = [], b = new Uint8Array(4);
      for (const t of times) { const a = performance.now(); gl.uniform1f(gl.getUniformLocation(p, 'uTime'), t); gl.drawArrays(gl.TRIANGLES, 0, 3); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, b); ms.push(Math.round(performance.now() - a)); out.push(cv.toDataURL(type, 0.82)); }
      gl.deleteProgram(p); return { out, ms, err: gl.getError() || null };
    }, [fs, view, times, W, H, stills ? 'image/jpeg' : 'image/png', second, third]);
    if (r.err) { bad++; console.log(`${s.id} FAILED\n${r.err}`); continue; }
    const dir = join(here, stills ? 'stills' : 'shots'); mkdirSync(dir, { recursive: true });
    r.out.forEach((u, i) => writeFileSync(join(dir, stills ? `${s.id}.jpg` : `${s.id}-${i + 1}.png`), Buffer.from(u.split(',')[1], 'base64')));
    console.log(s.id, 'ok', r.ms.join(' '), 'ms (software)');
  }
  if (bad) process.exitCode = 1;
}
await browser.close();
