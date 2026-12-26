// view: wide
// G14 Toy landscape: hills cut into flat triangles, trees like wooden toys, few colours.
const float TRI = 3.6;
// The hillside as triangles: height, and the flat side that the point is on.
float toyGround(vec2 p, out vec3 n, out vec2 mid) {
  vec2 g = p / TRI, c = floor(g), f = g - c;
  float a = ground(c * TRI), b = ground((c + 1.0) * TRI);
  if (f.x > f.y) {
    float d = ground((c + vec2(1, 0)) * TRI); n = vec3(a - d, TRI, d - b); mid = (c + vec2(0.67, 0.33)) * TRI;
    return a + (d - a) * f.x + (b - d) * f.y;
  }
  float d = ground((c + vec2(0, 1)) * TRI); n = vec3(d - b, TRI, a - d); mid = (c + vec2(0.33, 0.67)) * TRI;
  return a + (d - a) * f.y + (b - d) * f.x;
}
// Block with cut corners: distance, and its flat side in n.
float gem(vec3 ro, vec3 rd, vec3 r, out vec3 n) {
  ro /= r; vec3 d = rd / r; float a = -1e9, b = 1e9; vec3 m = vec3(0);
  for (int i = 0; i < 13; i++) {
    vec3 q = i == 0 ? vec3(1,0,0) : i == 1 ? vec3(0,1,0) : i == 2 ? vec3(0,0,1)
      : i < 7 ? vec3(1.0, i < 5 ? 1.0 : -1.0, (i & 1) == 1 ? 1.0 : -1.0) * 0.577
      : i < 9 ? vec3(0.8, i == 7 ? 0.6 : -0.6, 0.0) : i < 11 ? vec3(0.0, i == 9 ? 0.6 : -0.6, 0.8) : vec3(0.707, 0.0, i == 11 ? 0.707 : -0.707);
    float s = dot(q, d), o = dot(q, ro), inv = 1.0 / (abs(s) < 1e-5 ? 1e-5 : s), t0 = (-0.88 - o) * inv, t1 = (0.88 - o) * inv; vec3 k = s > 0.0 ? -q : q;
    if (t0 > t1) { float x = t0; t0 = t1; t1 = x; }
    if (t0 > a) { a = t0; m = k; }
    b = min(b, t1);
  }
  n = normalize(m / r); return a < b && a > 0.0 ? a : -1.0;
}
vec3 flatLight(vec3 col, vec3 n, float shade) {
  float l = dot(normalize(n), sunDir()) * shade;
  return col * (l > 0.55 ? vec3(2.0, 1.75, 1.35) : l > 0.22 ? vec3(1.45, 1.3, 1.1) : l > 0.02 ? vec3(0.95, 0.95, 1.0) : vec3(0.55, 0.62, 0.8));
}
vec3 toyScene(vec3 ro, vec3 rd, out float depth) {
  depth = 1000.0; vec3 n, col = vec3(0); vec2 mid;
  float t = 1.0, last = 0.0;
  for (int i = 0; i < 64; i++) {
    vec3 p = ro + rd * t; if (t > 230.0 || (rd.y > 0.0 && p.y > 26.0)) { t = -1.0; break; }
    float h = p.y - toyGround(p.xz, n, mid);
    if (h < 0.0) { for (int k = 0; k < 6; k++) { float m = 0.5 * (last + t); vec3 q = ro + rd * m; if (q.y < toyGround(q.xz, n, mid)) t = m; else last = m; } break; }
    if (h < 0.001 * t) break;
    last = t; t += max(0.55 * h, 0.014 * t);
  }
  if (t > 0.0) {
    vec3 p = ro + rd * t; toyGround(p.xz, n, mid); depth = t;
    float r = hash1(mid * 0.37), b = burnt(mid);
    vec3 grass = r < 0.33 ? vec3(0.42, 0.46, 0.10) : r < 0.66 ? vec3(0.50, 0.50, 0.13) : vec3(0.36, 0.42, 0.09);
    if (normalize(n).y < 0.86) grass = mix(vec3(0.50, 0.33, 0.22), vec3(0.42, 0.27, 0.19), r);
    if (b > 0.0) grass = b < 3.5 ? vec3(0.62, 0.16, 0.03) : vec3(0.075, 0.062, 0.07) * (0.8 + 0.7 * r);
    col = flatLight(grass, n, treeShadow(p + vec3(0, 0.1, 0)) > 0.55 ? 1.0 : 0.3);
  }
  float sway = 0.12 * sin(uTime * 1.6);
  vec2 c = floor(ro.xz / CELL), s = sign(rd.xz), inv = 1.0 / abs(rd.xz);
  vec2 next = vec2(s.x > 0.0 ? (c.x + 1.0) * CELL - ro.x : ro.x - c.x * CELL, s.y > 0.0 ? (c.y + 1.0) * CELL - ro.z : ro.z - c.y * CELL) * inv;
  for (int i = 0; i < 24; i++) {
    vec2 base; float H;
    if (treeAt(c, base, H)) {
      vec2 q = ro.xz - base; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz);
      if (B * B - A * (dot(q, q) - 12.0) > 0.0) {
        vec3 dum; vec2 dm; vec3 o = ro - vec3(base.x, toyGround(base, dum, dm), base.y); float best = depth; vec3 k, kc; bool hit = false;
        float b = burnt(base), u = gem(o - vec3(0, H * 0.25, 0), rd, vec3(0.36, H * 0.3, 0.36), k);
        if (u > 0.0 && u < best) { best = u; hit = true; kc = b > 2.0 ? vec3(0.07, 0.05, 0.05) : vec3(0.36, 0.19, 0.09); n = k; }
        float hue = hash1(c + 2.0); vec3 leaf = hue < 0.5 ? vec3(0.10, 0.30, 0.10) : hue < 0.8 ? vec3(0.17, 0.36, 0.09) : vec3(0.42, 0.30, 0.06);
        if (b > 5.0) leaf = vec3(0.10, 0.075, 0.075); else if (b > 0.5) leaf = vec3(0.50, 0.19, 0.04);
        for (int j = 0; j < 2; j++) {
          float f = float(j), w = H * (0.25 - 0.08 * f);
          u = gem(o - vec3(sway * (1.0 + f), H * (0.60 + 0.24 * f), 0), rd, vec3(w, H * (0.19 - 0.03 * f), w), k);
          if (u > 0.0 && u < best) { best = u; hit = true; kc = leaf; n = k; }
        }
        if (hit) { depth = best; col = flatLight(kc, n, 1.0); break; }
      }
    }
    float w = min(next.x, next.y); if (w > depth || w > 200.0) break;
    if (next.x < next.y) { next.x += CELL * inv.x; c.x += s.x; } else { next.y += CELL * inv.y; c.y += s.y; }
  }
  if (depth > 900.0) {   // sky in four bands, two flat ridges
    float y = rd.y + 0.02 * rd.x; col = y > 0.34 ? vec3(0.17, 0.42, 0.72) : y > 0.2 ? vec3(0.27, 0.53, 0.78) : y > 0.08 ? vec3(0.45, 0.66, 0.80) : vec3(0.80, 0.72, 0.56);
    float a = atan(rd.z, rd.x) * 7.0;
    for (int i = 0; i < 2; i++) { float k = float(i), e = a * (1.0 + k) + 3.0 * k, h = mix(hash1(vec2(floor(e), k)), hash1(vec2(floor(e) + 1.0, k)), fract(e)); if (rd.y < 0.02 + 0.09 * h - 0.05 * k) col = i == 0 ? vec3(0.30, 0.45, 0.55) : vec3(0.20, 0.36, 0.33); }
  } else col = mix(col, vec3(0.62, 0.66, 0.62), 1.0 - exp(-depth * depth * 0.00002));
  return col;
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = toyScene(ro, rd, d);
  c = todayFire(c, ro, rd, d); c = todaySmoke(c, ro, rd, d); c = todayEmbers(c, ro, rd, d);
  colour = vec4(toneMap(c), 1.0);
}
