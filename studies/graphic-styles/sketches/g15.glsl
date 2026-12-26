// view: near
// still: 5.6
// G15 Trees that burn: one tree not yet reached, one that burns from below up into its crown, one that is black.
const float H15 = 14.0;
vec2 spot(int i) { return i == 0 ? vec2(-5.2, -9.5) : i == 1 ? vec2(1.2, -4.2) : vec2(6.4, 1.6); }
// 0 green, 1 fire at the foot, 2 crown on fire, 3 black. The middle tree goes through all of it in 12 s.
float state(int i) {
  if (i == 0) return 3.0; if (i == 2) return 0.0;
  float t = loopT(); return 3.0 * smoothstep(0.6, 9.6, t) * (1.0 - smoothstep(11.0, 12.0, t));
}
// Burning gas around the tree, 0 to 1. q: from the foot of the tree.
float treeFire(vec3 q, float s, float seed) {
  float y = q.y / H15; if (y < 0.0 || y > 1.7) return 0.0;
  float top = 1.55 * smoothstep(0.1, 1.7, s) * (1.0 - 0.85 * smoothstep(2.35, 3.0, s)), low = 0.55 * smoothstep(1.6, 2.6, s);
  q.x -= 0.10 * q.y * y;
  float crown = smoothstep(0.35, 0.62, y), R = mix(0.9, 4.2, crown) * (1.0 - 0.75 * smoothstep(0.75, 1.6, y));
  float n = fbm(vec3(q.x * 0.95, q.y * 0.34 - uTime * 2.6, q.z * 0.95) + seed, 4), m = noise(vec3(q.x * 2.4, q.y * 1.2 - uTime * 5.0, q.z * 2.4));
  float d = 1.0 - length(q.xz) / R + 3.6 * (n - 0.60) + 0.7 * (m - 0.5);
  return clamp(d * 1.6, 0.0, 1.0) * (1.0 - smoothstep(top * 0.72, top + 0.02, y + 0.35 * (n - 0.5))) * smoothstep(low - 0.25, low, y + 0.01) * smoothstep(0.02, 0.4, s);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float depth; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, depth);
  gSway = 0.018;
  for (int i = 0; i < 3; i++) {
    vec2 b = spot(i); float s = state(i), fi = float(i), g = ground(b);
    vec2 q = ro.xz - b; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz); if (B * B - A * (dot(q, q) - 30.0) < 0.0) continue;
    gLeaf = 1.0 - 0.95 * smoothstep(1.9, 2.8, s);
    vec2 cell = vec2(200.0 + 3.0 * fi, 77.0);
    vec4 h = traceOneTree(ro, rd, depth, cell, b, H15);
    if (h.x < 0.0) continue;
    vec3 p = ro + rd * h.x, o = p - vec3(b.x, g, b.y), n = vec3(0);
    depth = h.x;
    if (h.y > 0.5) {
      float m = 1e9; for (int j = 0; j < 5; j++) { vec4 k = treeClump(cell, H15, j); vec3 e = (o - k.xyz) / k.w; if (dot(e, e) < m) { m = dot(e, e); n = e; } }
      n = normalize(n + 0.9 * (vec3(noise(p * 3.1), noise(p * 3.1 + 9.0), noise(p * 3.1 + 21.0)) - 0.5));
    } else n = normalize(vec3(o.x, 0.0, o.z) + 0.6 * (vec3(noise(p * 6.0), 0.0, noise(p * 6.0 + 5.0)) - vec3(0.5, 0.0, 0.5)) * 0.4 + 1e-3);
    float grain = noise(p * vec3(7.0, 1.6, 7.0)), sun = max(dot(n, sunDir()) * 0.75 + 0.25, 0.0), black = smoothstep(0.15, 0.6, s * 0.5 - h.w + 0.35);
    vec3 col = h.y > 0.5 ? mix(vec3(0.15, 0.20, 0.08), vec3(0.26, 0.28, 0.12), noise(p * 4.0)) : mix(vec3(0.52, 0.43, 0.34), vec3(0.27, 0.20, 0.15), smoothstep(0.3, 0.7, grain));
    if (h.y > 0.5) col = mix(col, vec3(0.33, 0.17, 0.05), smoothstep(0.8, 1.6, s)); // leaves dry out before they burn
    col = mix(col, vec3(0.028, 0.024, 0.022) * (0.6 + grain), black * (i == 2 ? 0.0 : 1.0));
    vec3 lit = col * (sunLight() * sun + skyLight() * (0.6 + 0.4 * n.y));
    if (i == 1) lit += col * vec3(3.2, 1.1, 0.25) * smoothstep(0.2, 1.2, s) * (1.0 - smoothstep(2.6, 3.0, s));
    float ember = smoothstep(0.56, 0.8, noise(p * vec3(4.0, 2.0, 4.0) + vec3(0, 0.12 * uTime, 0)));
    lit += vec3(2.6, 0.55, 0.06) * ember * (i == 0 ? 0.55 : smoothstep(2.2, 2.8, s));
    c = haze(lit, h.x, rd);
  }
  c = todayFire(c, ro, rd, depth);
  { // the burning tree
    vec2 b = spot(1); float s = state(1), g = ground(b);
    vec2 q = ro.xz - b; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz), D = B * B - A * (dot(q, q) - 30.0);
    if (D > 0.0 && s > 0.02) {
      float a = max((-B - sqrt(D)) / A, 0.0), e = min((-B + sqrt(D)) / A, depth), dt = max(e - a, 0.0) / 36.0, see = 1.0; vec3 glow = vec3(0);
      float t = a + dt * hash1(pixel);
      for (int i = 0; i < 36; i++) {
        vec3 p = ro + rd * t; float f = treeFire(p - vec3(b.x, g, b.y), s, 3.0);
        if (f > 0.0) { vec3 k = mix(vec3(0.75, 0.07, 0.006), vec3(1.5, 0.42, 0.035), smoothstep(0.05, 0.55, f)); k = mix(k, vec3(2.4, 1.25, 0.28), smoothstep(0.6, 1.0, f)); float e = 1.0 - exp(-f * dt * 1.5); glow += see * k * e; see *= 1.0 - e; }
        t += dt;
      }
      c = c * see + glow;
    }
    // Dark smoke from the crown and from the black tree
    for (int k = 0; k < 14; k++) {
      float fk = float(k), life = fract(fk / 14.0 + uTime / 6.0); bool old = k > 9; vec2 f = old ? spot(0) : b; float str = old ? 0.16 : 0.5 * smoothstep(1.0, 2.0, s);
      vec3 o = vec3(f.x + 1.5 + 9.0 * life, ground(f) + H15 * (old ? 0.7 : 1.1) + 11.0 * life, f.y + 1.6 * (hash1(vec2(fk, 1.0)) - 0.5)), to = o - ro;
      float t = dot(to, rd), R = (old ? 0.5 : 1.3) + 2.6 * life; vec3 v = ro + rd * t - o; float r = length(v) / R; if (r > 1.0 || t < 0.0) continue;
      float n = fbm(v * 0.9 + fk * 7.0, 3); c = mix(c, vec3(0.16, 0.13, 0.115) + vec3(0.7, 0.18, 0.03) * (old ? 0.0 : 0.5 * (1.0 - life)) * clamp(-v.y / R, 0.0, 1.0), str * smoothstep(1.0, 0.2, r + 0.9 * (n - 0.5)) * smoothstep(0.0, 0.15, life) * (1.0 - life));
    }
  }
  c = todaySmoke(c, ro, rd, depth); c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
