// The noise texture of the second page: 64 x 64 x 64, four channels, always the same. The page gets this text as it is.
//   r: random values, for one octave (n1)   g: four octaves (n4)   b: cells, 0 on the edge between two   a: a second r
export function makeNoise() {
  const N = 64, out = new Uint8Array(N * N * N * 4), at = (x, y, z) => ((z & 63) * N + (y & 63)) * N + (x & 63);
  let s = 20261226; const rnd = () => { s = (s + 0x6d2b79f5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  const sum = new Float32Array(N * N * N);
  for (let o = 0; o < 4; o++) {                       // octaves of 8, 16, 32 and 64 squares, all repeat
    const n = 8 << o, k = N / n, m = n - 1, v = new Float32Array(n * n * n).map(rnd), w = 0.5 ** (o + 1) / 0.9375;
    const I = new Int32Array(N), F = new Float32Array(N); for (let i = 0; i < N; i++) { const p = (i + 0.5) / k, f = p - Math.floor(p); I[i] = Math.floor(p); F[i] = f * f * (3 - 2 * f); }
    const g = (x, y, z) => v[((z & m) * n + (y & m)) * n + (x & m)];
    for (let z = 0; z < N; z++) for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) {
      const i = I[x], j = I[y], l = I[z], a = F[x], b = F[y], c = F[z];
      const p = (g(i, j, l) * (1 - a) + g(i + 1, j, l) * a) * (1 - b) + (g(i, j + 1, l) * (1 - a) + g(i + 1, j + 1, l) * a) * b;
      const q = (g(i, j, l + 1) * (1 - a) + g(i + 1, j, l + 1) * a) * (1 - b) + (g(i, j + 1, l + 1) * (1 - a) + g(i + 1, j + 1, l + 1) * a) * b;
      sum[at(x, y, z)] += w * (p * (1 - c) + q * c);
    }
  }
  const C = 8, pt = new Float32Array(C * C * C * 3).map(rnd);   // one point in each of 8 x 8 x 8 squares
  for (let z = 0; z < N; z++) for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) {
    const px = (x + 0.5) / 8, py = (y + 0.5) / 8, pz = (z + 0.5) / 8, i = Math.floor(px), j = Math.floor(py), l = Math.floor(pz); let a = 9, b = 9;
    for (let c = l - 1; c <= l + 1; c++) for (let d = j - 1; d <= j + 1; d++) for (let e = i - 1; e <= i + 1; e++) {
      const q = (((c & 7) * C + (d & 7)) * C + (e & 7)) * 3, r = Math.hypot(e + pt[q] - px, d + pt[q + 1] - py, c + pt[q + 2] - pz);
      if (r < a) { b = a; a = r; } else if (r < b) b = r;
    }
    const k = at(x, y, z) * 4; out[k] = rnd() * 255.99; out[k + 1] = sum[k / 4] * 255.99; out[k + 2] = Math.min(1, (b - a) * 1.6) * 255.99; out[k + 3] = rnd() * 255.99;
  }
  return out;
}
export function noiseTexture(gl) {
  const t = gl.createTexture(); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_3D, t);
  gl.texImage3D(gl.TEXTURE_3D, 0, gl.RGBA8, 64, 64, 64, 0, gl.RGBA, gl.UNSIGNED_BYTE, makeNoise());
  for (const w of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T, gl.TEXTURE_WRAP_R]) gl.texParameteri(gl.TEXTURE_3D, w, gl.REPEAT);
  gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  return t;
}
