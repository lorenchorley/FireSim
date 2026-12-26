// The land of the third page as two textures, always the same. The page gets this text as it is.
//   uLand 1024 x 1024: height in metres / 1000, slope of the ground to x and to z, forest (0 rock or grass, 1 dense)
//   uBurn  256 x  256: when the fire comes (seconds), how fast it runs there (0 to 1), damp (0 to 1), 1 on cliffs
// The land is 6400 m wide and repeats. x goes to the right, -z is the far side of the valley.
export function makeLand() {
  const S = 6400, N = 1024, M = 256, mix = (a, b, k) => a + (b - a) * k, cl = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)), ss = (a, b, v) => { const k = cl((v - a) / (b - a)); return k * k * (3 - 2 * k); };
  let s = 20261227; const rnd = () => { s = (s + 0x6d2b79f5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  const table = new Float32Array(65536).map(rnd);
  const vn = (u, v, n, k) => { const x = u * n, y = v * n, i = Math.floor(x), j = Math.floor(y); let a = x - i, b = y - j; a *= a * (3 - 2 * a); b *= b * (3 - 2 * b); const g = (p, q) => table[(((q % n) + n) % n * 257 + ((p % n) + n) % n * 31 + k * 7919 + (((p % n) + n) % n) * (((q % n) + n) % n)) & 65535]; return mix(mix(g(i, j), g(i + 1, j), a), mix(g(i, j + 1), g(i + 1, j + 1), a), b); };
  const fbm = (u, v, n, o, k) => { let r = 0, w = 0.5, t = 0; for (let i = 0; i < o; i++) { r += w * vn(u, v, n, k + i); t += w; w /= 2; n *= 2; } return r / t; };
  const h = new Float32Array(N * N), forest = new Float32Array(N * N), damp = new Float32Array(N * N), cliff = new Float32Array(N * N), P = 2 * Math.PI;
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const u = i / N, v = j / N, x = u * S, z = v * S; let d = z - (3400 + 330 * Math.sin(P * u) + 170 * Math.sin(2 * P * u + 1)); d -= S * Math.round(d / S);
    const r = Math.abs(d), big = fbm(u, v, 6, 4, 1), fine = fbm(u, v, 40, 4, 11);
    let e = r - 1250 - 2300 * (big - 0.5) - 260 * (fine - 0.5);                                   // metres behind the edge of the cliff, below 0 in the valley
    const gx = x - (3260 + 110 * Math.sin(r / 250) + 45 * Math.sin(r / 91)), wide = (46 + 0.10 * Math.max(0, 2300 - r)) * (0.75 + 0.5 * fine), g = d < 0 ? Math.exp(-(gx * gx) / (wide * wide)) * (1 - ss(2150, 2450, r)) * ss(500, 1000, r) : 0;
    const e0 = e; e -= 1700 * g;
    const k = cl(1 + e / 1000), ridge = 1 - Math.abs(2 * fbm(u, v, 22, 3, 21) - 1);
    let low = 150 + 270 * k ** 1.4 - 130 * (ridge - 0.55) * ss(0, 0.45, k) * (1 - 0.6 * ss(0.8, 1, k)) + 26 * (fine - 0.5);
    const top = 600 + 150 * (fbm(u, v, 9, 4, 31) - 0.5) + 0.05 * cl(e0, 0, 1500);
    if (g > 0.01) low = Math.max(low, Math.min(top - 25, (150 + 470 * cl((r - 950) / 1350) ** 1.2 + 90 * (1 - g) + 60 * (fine - 0.5)) * ss(-250, 100, e0)));
    const step = 0.62 * ss(0, 14, e) + 0.38 * ss(34, 50, e + 30 * (vn(u, v, 50, 5) - 0.5));   // two walls with a ledge
    const q = j * N + i; h[q] = mix(low, Math.max(top, low + 40), step); cliff[q] = step > 0.02 && e < 58 ? 1 : 0;
    damp[q] = cl(Math.max(Math.exp(-((r / 80) ** 2)), g > 0.35 ? g : 0, ss(0.93, 0.99, ridge) * ss(0.05, 0.3, k) * (1 - step) * 0.7));
    const open = ss(0.56, 0.66, fbm(u, v, 14, 3, 41)) * (step < 0.5 ? 1 - ss(0.15, 0.5, k) : 0.75);
    forest[q] = cliff[q] ? 0.12 : cl((1 - open) * (step > 0.5 ? 0.55 + 0.45 * ss(60, 300, e) : 1) + 0.6 * damp[q]);
  }
  const land = new Float32Array(N * N * 4), at = (a, i, j) => a[(j & (N - 1)) * N + (i & (N - 1))], m = S / N;
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const q = j * N + i; land[q * 4] = h[q] / 1000; land[q * 4 + 1] = (at(h, i + 1, j) - at(h, i - 1, j)) / (2 * m); land[q * 4 + 2] = (at(h, i, j + 1) - at(h, i, j - 1)) / (2 * m); land[q * 4 + 3] = forest[q];
  }
  // The fire: from one place in the valley, faster uphill and with the wind, slow in damp gullies, hardly over cliffs
  const T = new Float32Array(M * M).fill(1e9), V = new Float32Array(M * M), f = N / M, c = S / M, heap = [], put = (t, q) => { let i = heap.length; heap.push([t, q]); while (i) { const p = (i - 1) >> 1; if (heap[p][0] <= heap[i][0]) break; [heap[p], heap[i]] = [heap[i], heap[p]]; i = p; } };
  const pop = () => { const a = heap[0], b = heap.pop(); if (heap.length) { heap[0] = b; let i = 0; for (;;) { let k = 2 * i + 1; if (k >= heap.length) break; if (k + 1 < heap.length && heap[k + 1][0] < heap[k][0]) k++; if (heap[i][0] <= heap[k][0]) break; [heap[i], heap[k]] = [heap[k], heap[i]]; i = k; } } return a; };
  const speed = new Float32Array(M * M), H = new Float32Array(M * M), D = new Float32Array(M * M), C = new Float32Array(M * M);
  for (let j = 0; j < M; j++) for (let i = 0; i < M; i++) { let a = 0, b = 0, w = 0; for (let y = 0; y < f; y++) for (let x = 0; x < f; x++) { const q = (j * f + y) * N + i * f + x; a += h[q]; b += damp[q]; w += cliff[q]; } const n = f * f, q = j * M + i; H[q] = a / n; D[q] = b / n; C[q] = w / n; speed[q] = (0.35 + 1.5 * fbm(i / M, j / M, 26, 3, 51) ** 1.6) * (1 - 0.72 * cl(b / n)) * (1 - 0.88 * cl(w / n * 1.5)); }
  const first = Math.round(3560 / c) * M + Math.round(2380 / c); T[first] = 0; put(0, first);
  while (heap.length) {
    const [t, q] = pop(); if (t > T[q]) continue; const x = q % M, y = (q / M) | 0;
    for (let b = -2; b <= 2; b++) for (let a = -2; a <= 2; a++) {
      if ((!a && !b) || (Math.abs(a) !== 1 && Math.abs(b) !== 1)) continue; const X = x + a, Y = y + b; if (X < 1 || Y < 1 || X >= M - 1 || Y >= M - 1) continue;
      const l = Math.hypot(a, b), p = Y * M + X, up = cl((H[p] - H[q]) / (l * c), -0.6, 0.8), w = (a * 0.80 - b * 0.60) / l;     // the wind blows to the right and up the far side
      const n = t + l / (Math.min(speed[p], speed[q] * 1.6) * Math.exp(2.0 * up) * (0.32 + 1.25 * Math.max(0, w) ** 2)); if (n < T[p]) { T[p] = n; put(n, p); }
    }
  }
  const burn = new Float32Array(M * M * 4);
  for (let j = 1; j < M - 1; j++) for (let i = 1; i < M - 1; i++) { const q = j * M + i; V[q] = 1 / Math.max(0.05, Math.hypot(T[q + 1] - T[q - 1], T[q + M] - T[q - M]) / 2); }
  for (let q = 0; q < M * M; q++) burn.set([Math.min(T[q], 400), cl(V[q] / 2.4), D[q], C[q]], q * 4);
  return { land, burn, N, M };
}
export function landTextures(gl) {
  const { land, burn, N, M } = makeLand();
  for (const [unit, size, data] of [[1, N, land], [2, M, burn]]) {
    gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    for (let n = size, d = data, l = 0; ; n >>= 1, l++) {
      gl.texImage2D(gl.TEXTURE_2D, l, gl.RGBA16F, n, n, 0, gl.RGBA, gl.FLOAT, d); if (n === 1) break;
      const o = new Float32Array(n * n), k = n >> 1; for (let y = 0; y < k; y++) for (let x = 0; x < k; x++) for (let c = 0; c < 4; c++) { const a = (y * 2 * n + x * 2) * 4 + c; o[(y * k + x) * 4 + c] = (d[a] + d[a + 4] + d[a + n * 4] + d[a + n * 4 + 4]) / 4; } d = o;
    }
    for (const w of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, w, gl.REPEAT);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  }
  gl.activeTexture(gl.TEXTURE0);
}
