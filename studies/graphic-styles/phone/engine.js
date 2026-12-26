// The small engine of the phone page: shows the finished picture of the land, draws the looks over it in a fixed order, and measures them.
// The interface is in PHONE.md. Nothing here changes a fire: the looks only read when the fire arrives at each place.
export const LOOP = 20, RUN = 18, RATE = 0.6;                    // the front runs for 18 s, then goes back in 2 s, so that nothing jumps
export const ORDER = ['P14', 'P15', 'P16', 'P17', 'P11', 'P4', 'P8', 'P3', 'P2', 'P1', 'P10', 'P5', 'P6', 'P7', 'P9', 'P18', 'P13', 'P12', 'P19', 'P20'];
export const arrivalAt = (time) => { const t = ((time % LOOP) + LOOP) % LOOP, k = Math.max(0, Math.min(1, (t - RUN) / (LOOP - RUN))); return RATE * (t < RUN ? t : RUN * (1 - k * k * (3 - 2 * k))); };

const unzip = async (text) => { const s = atob(text), b = new Uint8Array(s.length); for (let i = 0; i < s.length; i++) b[i] = s.charCodeAt(i); return new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer()); };
const picture = (url) => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error('a picture cannot be read')); i.src = url; });
const sub = (a, b) => a.map((x, i) => x - b[i]), dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], unit = (a) => a.map((x) => x / Math.hypot(...a));

function cameraOf({ eye, at, f }, W, H) {
  const forward = unit(sub(at, eye)), right = unit(cross(forward, [0, 1, 0])), up = cross(right, forward), sx = f * H / W, n = 0.3, k = 40000, m = new Float32Array(16);
  const rows = [[...right.map((x) => x * sx), -sx * dot(right, eye)], [...up.map((x) => x * f), -f * dot(up, eye)], [...forward.map((x) => x * (k + n) / (k - n)), -dot(forward, eye) * (k + n) / (k - n) - 2 * k * n / (k - n)], [...forward, -dot(forward, eye)]];
  rows.forEach((r, i) => r.forEach((x, j) => { m[j * 4 + i] = x; })); return { eye, right, up, forward, f, matrix: m };
}
// 256 x 256, repeats. r: random values, g: four octaves, b: cells (0 on the edge between two), a: four other octaves
function noise256() {
  const N = 256, out = new Uint8Array(N * N * 4); let s = 20261228; const rnd = () => { s = (s + 0x6d2b79f5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  for (const c of [1, 3]) { const sum = new Float32Array(N * N); for (let o = 0; o < 4; o++) { const n = 8 << o, v = new Float32Array(n * n).map(rnd), w = 0.5 ** (o + 1) / 0.9375, I = [], F = []; for (let i = 0; i < N; i++) { const p = i * n / N, f = p % 1; I[i] = p | 0; F[i] = f * f * (3 - 2 * f); }
    for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) { const a = I[x], b = (a + 1) % n, d = I[y] * n, e = ((I[y] + 1) % n) * n, p = v[d + a] + (v[d + b] - v[d + a]) * F[x], q = v[e + a] + (v[e + b] - v[e + a]) * F[x]; sum[y * N + x] += w * (p + (q - p) * F[y]); } } for (let i = 0; i < N * N; i++) out[i * 4 + c] = sum[i] * 255.99; }
  const C = 16, S = N / C, pt = new Float32Array(C * C * 2).map(rnd); for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) { const i = x / S | 0, j = y / S | 0; let a = 9, b = 9; for (let v = j - 1; v <= j + 1; v++) for (let u = i - 1; u <= i + 1; u++) { const q = ((v + C) % C * C + (u + C) % C) * 2, r = Math.hypot(u + pt[q] - x / S, v + pt[q + 1] - y / S); if (r < a) { b = a; a = r; } else if (r < b) b = r; } const k = (y * N + x) * 4; out[k] = rnd() * 255.99; out[k + 2] = Math.min(1, (b - a) * 1.5) * 255.99; }
  return out;
}

// canvas: hidden, one for the whole page. data: BASE of phone/base.js. looks: the lists FIRE, SMOKE, LAND put together.
// joined: { ids, make(gl, base, ids) -> as a look }: looks that can be drawn in one go when several of them are on (phone/land.js).
export async function makeEngine(canvas, data, looks, joined) {
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, stencil: false, powerPreference: 'high-performance' }); if (!gl) throw new Error('This browser has no WebGL 2.');
  const W = data.width, H = data.height, timer = gl.getExtension('EXT_disjoint_timer_query_webgl2'), F = gl.FRAGMENT_SHADER;
  const texture = (w, h, inner, format, type, d, filter, wrap = gl.CLAMP_TO_EDGE) => { const t = gl.createTexture(); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, t); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1); if (d instanceof HTMLImageElement) { gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, inner, format, type, d); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false); } else gl.texImage2D(gl.TEXTURE_2D, 0, inner, w, h, 0, format, type, d); for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, filter], [gl.TEXTURE_MAG_FILTER, filter], [gl.TEXTURE_WRAP_S, wrap], [gl.TEXTURE_WRAP_T, wrap]]) gl.texParameteri(gl.TEXTURE_2D, k, v); return t; };
  const words = (b) => { const n = W * H, o = new Uint16Array(n); for (let i = 0; i < n; i++) o[i] = ((b[i] | (b[n + i] << 8)) + (i % W ? o[i - 1] : 0)) & 65535; return o; };
  const views = {};
  for (const [name, v] of Object.entries(data.views)) {
    const [day, night, d, k, a] = await Promise.all([picture(v.day), picture(v.night), unzip(v.depth), unzip(v.kind), unzip(v.arrival)]), n = W * H, kind = new Uint8Array(n * 4); for (let i = 0; i < n; i++) for (let c = 0; c < 4; c++) kind[i * 4 + c] = k[c * n + i];
    const depth = Float32Array.from(words(d), (x) => Math.min(60000, 2 ** (x / 4096) - 1)), age = Float32Array.from(words(a), (x) => x / 64 - 750);
    views[name] = { day: texture(W, H, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, day, gl.LINEAR), night: texture(W, H, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, night, gl.LINEAR), depth: texture(W, H, gl.R16F, gl.RED, gl.FLOAT, depth, gl.NEAREST), arrival: texture(W, H, gl.R16F, gl.RED, gl.FLOAT, age, gl.LINEAR), kind: texture(W, H, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, kind, gl.NEAREST), camera: cameraOf(v, W, H), places: new Float32Array(v.places.flat()), trees: new Float32Array(v.trees.flat()) };
  }
  const base = {
    width: W, height: H, noise: texture(256, 256, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, noise256(), gl.LINEAR, gl.REPEAT), colour: null, day: null, depth: null, kind: null, arrival: null,
    camera: (view) => views[view].camera, flames: (view) => views[view].places, trees: (view) => views[view].trees,
    project(view, x, y, z) { const m = views[view].camera.matrix, w = m[3] * x + m[7] * y + m[11] * z + m[15]; return [0.5 + 0.5 * (m[0] * x + m[4] * y + m[8] * z + m[12]) / w, 0.5 + 0.5 * (m[1] * x + m[5] * y + m[9] * z + m[13]) / w, w]; },
    front(view, arrival = 0) { // about 40 places where the front is now
      const p = views[view].places, hit = [], top = view === 'far' ? 60 : 9; for (let i = 0; i < p.length; i += 8) { const a = p[i + 3] + arrival; if (a > -0.2 && a < 1.4) hit.push(i); }
      const n = Math.min(40, hit.length), o = new Float32Array(n * 4); for (let k = 0; k < n; k++) { const i = hit[Math.floor(k * hit.length / n)]; o.set([p[i], p[i + 1], p[i + 2], Math.min(1, p[i + 4] / top)], k * 4); } return o;
    },
    program(vertex, fragment) {
      const p = gl.createProgram(), all = [[gl.VERTEX_SHADER, vertex], [F, fragment]].map(([t, x]) => { const s = gl.createShader(t); gl.shaderSource(s, `#version 300 es\nprecision highp float;precision highp int;precision highp sampler2D;\n#line 1\n${x}`); gl.compileShader(s); gl.attachShader(p, s); return s; }); gl.linkProgram(p);
      if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(all.map((s) => gl.getShaderInfoLog(s)).join('\n') + gl.getProgramInfoLog(p)); all.forEach((s) => gl.deleteShader(s));
      const seen = {}; return { p, at: (name) => (name in seen ? seen[name] : (seen[name] = gl.getUniformLocation(p, name))) };
    },
    // For looks that fill the picture: a triangle over everything, with "in vec2 uv" from 0 to 1.
    FULL: 'out vec2 uv;void main(){uv=vec2(gl_VertexID==1?2.:0.,gl_VertexID==2?2.:0.);gl_Position=vec4(uv*2.-1.,0,1);}',
    bind(unit, tex, where) { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, tex); if (where !== undefined) gl.uniform1i(where, unit); },
  };
  const show = base.program(base.FULL, 'in vec2 uv;out vec4 o;uniform sampler2D uFrom;void main(){o=vec4(texture(uFrom,uv).rgb,1);}'), targets = [], none = gl.createVertexArray();
  const target = (i, w, h) => { let t = targets[i]; if (!t || t.w !== w || t.h !== h) { if (t) { gl.deleteTexture(t.tex); gl.deleteFramebuffer(t.fbo); } t = targets[i] = { w, h, tex: texture(w, h, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, null, gl.LINEAR), fbo: gl.createFramebuffer() }; gl.bindFramebuffer(gl.FRAMEBUFFER, t.fbo); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.tex, 0); } return t; };
  const copy = (tex) => { gl.disable(gl.BLEND); gl.useProgram(show.p); base.bind(0, tex, show.at('uFrom')); gl.bindVertexArray(none); gl.drawArrays(gl.TRIANGLES, 0, 3); };
  const ready = {}, broken = {}, byId = Object.fromEntries(looks.map((l) => [l.id, l]));
  const look = (id) => { if (!ready[id] && !broken[id]) try { ready[id] = byId[id].make(gl, base); } catch (e) { broken[id] = String(e.message || e); console.error(id, broken[id]); } return ready[id]; };
  const join = (ids) => { const k = ids.join('+'); if (!ready[k] && !broken[k]) try { ready[k] = joined.make(gl, base, ids); } catch (e) { broken[k] = String(e.message || e); console.error(k, broken[k]); } return ready[k]; };
  // What is drawn, in order: [looks of one step, the thing that draws]
  const steps = (on) => { const ids = (on.P19 ? ['P19', 'P20'] : ORDER).filter((id) => on[id] && byId[id]), land = joined ? ids.filter((id) => joined.ids.includes(id)) : [], out = []; for (const id of ids) { if (land.length > 1 && land.includes(id)) { if (id === land[0]) out.push([land, join(land)]); } else out.push([[id], look(id)]); } return out.filter((s) => s[1]); };
  const clean = (t) => { gl.bindFramebuffer(gl.FRAMEBUFFER, t.fbo); gl.viewport(0, 0, t.w, t.h); gl.enable(gl.BLEND); gl.blendEquation(gl.FUNC_ADD); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.disable(gl.DEPTH_TEST); gl.disable(gl.CULL_FACE); gl.disable(gl.SCISSOR_TEST); gl.bindVertexArray(none); };
  // scene: { view, night, time, on: { P1: 2, ... }, scale: 1 for 360 x 640, wind, shift: seconds to add to the time of the fire }
  function prepare(scene) {
    const w = Math.round(W * (scene.scale ?? 1)), h = Math.round(H * (scene.scale ?? 1)), v = views[scene.view], night = scene.night ? 1 : 0; Object.assign(base, { colour: night ? v.night : v.day, day: v.day, depth: v.depth, kind: v.kind, arrival: v.arrival });
    return { time: scene.time, width: w, height: h, view: scene.view, night, wind: scene.wind ?? (scene.view === 'far' ? [5, -2] : [5, 0]), arrival: arrivalAt(scene.time) + (scene.shift ?? 0), scale: scene.scale ?? 1, on: scene.on, quality: 2, picture: null };
  }
  function run(list, state, from) { // from: the target that holds the land; returns the target that holds the picture
    let now = from; for (const [ids, l] of list) { state.quality = Math.max(...ids.map((id) => state.on[id])); state.picture = null; if (byId[ids[0]].whole) { state.picture = now.tex; now = target(now === targets[0] ? 1 : 0, state.width, state.height); } clean(now); if (state.picture) gl.disable(gl.BLEND); l.draw(state); } gl.bindVertexArray(none); return now;
  }
  const engine = {
    gl, base, broken, hasTimer: !!timer, name: (() => { const e = gl.getExtension('WEBGL_debug_renderer_info'); return gl.getParameter(e ? e.UNMASKED_RENDERER_WEBGL : gl.RENDERER); })(),
    ready: () => look('P1')?.ready,                                 // the sheet of flames is read (the sheets of smoke: smokeReady of phone/smoke.js)
    draw(scene) { // the whole picture into the canvas, which has the size of the picture or the given one
      const state = prepare(scene), t = target(0, state.width, state.height), w = scene.outWidth ?? state.width, h = scene.outHeight ?? state.height, list = steps(scene.on); if (canvas.width !== w) canvas.width = w; if (canvas.height !== h) canvas.height = h;
      gl.bindFramebuffer(gl.FRAMEBUFFER, t.fbo); gl.viewport(0, 0, t.w, t.h); copy(base.colour); const end = run(list, state, t); gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.viewport(0, 0, w, h); copy(end.tex);
    },
    // Milliseconds of the graphics card for the looks alone, without the land: the mean of several pictures spread over the loop, without the slowest one.
    async measure(scene, pictures = 9) {
      const list = steps(scene.on), got = [], b = new Uint8Array(4), wait = () => new Promise((r) => setTimeout(r, 4)); if (!list.length) return { ms: 0, by: 'nothing drawn' };
      const once = (i) => { const state = prepare({ ...scene, time: scene.time + i * LOOP / 9 }), t = target(0, state.width, state.height); gl.bindFramebuffer(gl.FRAMEBUFFER, t.fbo); gl.viewport(0, 0, t.w, t.h); copy(base.colour); return () => run(list, state, t); };
      const flush = () => { gl.bindFramebuffer(gl.FRAMEBUFFER, targets[0].fbo); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, b); };
      for (const i of [0, 4]) once(i)(); flush();                                                                                    // warm up
      if (timer) {
        for (let i = 0; i < pictures; i++) { const go = once(i), q = gl.createQuery(); gl.beginQuery(timer.TIME_ELAPSED_EXT, q); go(); gl.endQuery(timer.TIME_ELAPSED_EXT); gl.flush(); const end = performance.now() + 1500; while (!gl.getQueryParameter(q, gl.QUERY_RESULT_AVAILABLE) && performance.now() < end) await wait(); if (gl.getQueryParameter(q, gl.QUERY_RESULT_AVAILABLE) && !gl.getParameter(timer.GPU_DISJOINT_EXT)) got.push(gl.getQueryParameter(q, gl.QUERY_RESULT) / 1e6); gl.deleteQuery(q); }
        if (got.length >= 3 && got.some((x) => x > 0)) { got.sort((x, y) => x - y); got.pop(); return { ms: got.reduce((a, x) => a + x, 0) / got.length, by: 'timer' }; } got.length = 0;
      }
      // No timer: the same picture many times, then wait until all are done; the land alone is measured the same way and taken off.
      const many = async (n, withLooks) => { const t0 = performance.now(); for (let i = 0; i < n; i++) { const go = once(i % 9); if (withLooks) go(); } flush(); const t = performance.now() - t0; await wait(); return t; };
      let n = 4; while (n < 256 && (await many(n, true)) < 60) n *= 2; for (let i = 0; i < 3; i++) got.push(((await many(n, true)) - (await many(n, false))) / n); got.sort((x, y) => x - y); return { ms: Math.max(0, got[1]), by: 'waiting' };
    },
  };
  return engine;
}
