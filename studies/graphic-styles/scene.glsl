// The common scene of the twenty sketches: hillside, trees, fire front, sky, and today's look. See SCENE.md.
// All colours are linear light. today() and the today*() functions return linear light too: finish with toneMap().
// Extra switches that a sketch may set at the start of mainImage:
float gNight = 0.0;           // 0 late afternoon, 1 night
vec2  gTreeLean = vec2(0.02, 0.0); // metres of lean for each metre of height
float gSway = 0.012;          // how much the crowns move
float gFront = 0.0;           // moves the whole front uphill, metres
float gLeaf = 1.0;            // 1 full crowns, 0 bare branches
vec3  gSun = vec3(-0.8132, 0.3456, -0.4676); // direction to the sun, length 1
vec3  gSunTint = vec3(1.0);   // changes the colour and strength of the sunlight

#define PI 3.14159265

// ---------------------------------------------------------------- noise
float hash1(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float hash1(vec3 p) { p = fract(p * 0.1031); p += dot(p, p.zyx + 31.32); return fract((p.x + p.y) * p.z); }
float noise(vec3 p) {
  vec3 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f);
  return mix(mix(mix(hash1(i), hash1(i + vec3(1,0,0)), f.x), mix(hash1(i + vec3(0,1,0)), hash1(i + vec3(1,1,0)), f.x), f.y),
             mix(mix(hash1(i + vec3(0,0,1)), hash1(i + vec3(1,0,1)), f.x), mix(hash1(i + vec3(0,1,1)), hash1(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float noise2(vec2 p) {
  vec2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash1(i), hash1(i + vec2(1,0)), f.x), mix(hash1(i + vec2(0,1)), hash1(i + vec2(1,1)), f.x), f.y);
}
float fbm(vec3 p, int octaves) {
  float a = 0.5, s = 0.0, n = 0.0;
  for (int i = 0; i < 8; i++) { if (i >= octaves) break; s += a * noise(p); n += a; a *= 0.5; p = p * 2.03 + vec3(17.1, 9.2, 5.7); }
  return s / n;
}

// ---------------------------------------------------------------- the hillside
float rockEdge(float z) { return 14.0 + 4.0 * noise2(vec2(z * 0.11, 3.0)) + 0.9 * noise2(vec2(z * 0.7, 8.0)); }
float ground(vec2 p) {
  float x = p.x, y;
  if (x > 50.0) y = 13.5 + 8.0 * (1.0 - exp(-(x - 50.0) / 30.0));
  else if (x < -45.0) y = -12.15 - 8.0 * (1.0 - exp((x + 45.0) / 30.0));
  else y = 0.27 * x;
  y += 2.6 * (noise2(p * 0.055) - 0.5) + 0.35 * (noise2(p * 0.4) - 0.5);
  if (x > 10.0 && x < 60.0) {
    float e = x - rockEdge(p.y);
    y += (1.8 + 1.4 * noise2(vec2(p.y * 0.2, 1.0))) * smoothstep(0.0, 1.0, e) * (1.0 - smoothstep(18.0, 40.0, e));
  }
  return y;
}
vec3 groundNormal(vec2 p) {
  float e = 0.12;
  return normalize(vec3(ground(p - vec2(e, 0)) - ground(p + vec2(e, 0)), 2.0 * e, ground(p - vec2(0, e)) - ground(p + vec2(0, e))));
}
float traceGround(vec3 ro, vec3 rd) {
  float t = 0.05, last = 0.0;
  for (int i = 0; i < 64; i++) {
    vec3 p = ro + rd * t;
    if (rd.y > 0.0 && p.y > 26.0) return -1.0;
    float h = p.y - ground(p.xz);
    if (h < 0.0) {
      float a = last, b = t;
      for (int k = 0; k < 6; k++) { float m = 0.5 * (a + b); vec3 q = ro + rd * m; if (q.y < ground(q.xz)) b = m; else a = m; }
      return b;
    }
    if (h < 0.0012 * t) return t;
    last = t; t += max(0.55 * h, 0.012 * t);
    if (t > 260.0) return -1.0;
  }
  return t > 60.0 ? t : -1.0;
}

// ---------------------------------------------------------------- the fire front
// 12 s: it goes 4 m uphill, then drops back while the flames are low, so that the loop has no jump.
float loopT() { return mod(uTime, 12.0); }
float frontX(float z) {
  float t = loopT(), go = t < 10.5 ? t / 10.5 : 1.0 - smoothstep(10.5, 12.0, t);
  float d = max(0.0, abs(z + 14.0) - 15.0);
  return gFront - 3.0 + 4.0 * go + 2.6 * (noise2(vec2(z * 0.13, 5.0)) - 0.5) + 1.0 * (noise2(vec2(z * 0.5, 2.0)) - 0.5) - 0.04 * d * d;
}
float frontMask(float z) { return 1.0 - smoothstep(20.0, 33.0, abs(z + 14.0)); }       // 1 in the head, 0 where no flame is left
float burnt(vec2 p) { return abs(p.y + 14.0) > 40.0 ? -9.0 : (frontX(p.y) - p.x) / 0.45; }
float flameHeight(float z) {
  float t = loopT(), low = 1.0 - 0.45 * smoothstep(9.8, 11.0, t) * (1.0 - smoothstep(11.6, 12.0, t));
  float n = noise2(vec2(z * 0.33, uTime * 0.9)), f = noise2(vec2(z * 1.3, uTime * 2.6));
  return (3.0 + 4.6 * n + 1.4 * f) * low * frontMask(z);
}
vec3 windAt(vec3 p) {
  float h = max(0.3, p.y - ground(p.xz));
  float s = 6.0 * pow(h / 10.0, 0.18) * (0.8 + 0.4 * noise(vec3(p.xz * 0.05 - vec2(uTime * 0.3, 0.0), uTime * 0.2)));
  return s * normalize(vec3(1.0, 0.24, 0.25 * (noise(vec3(p.xz * 0.04, 7.0 + uTime * 0.1)) - 0.5)));
}
// Middle of the column at a height above the ground: metres uphill of the front.
float smokeLean(float h) { return 0.7 * h + 0.004 * h * h; }
float smokeDensity(vec3 p) {
  if (abs(p.z + 14.0) > 45.0) return 0.0;
  float fx = frontX(p.z), h = p.y - ground(vec2(fx, p.z));
  if (h < 0.0 || h > 95.0) return 0.0;
  float w = 2.2 + 0.24 * h, d = (p.x - fx - smokeLean(h)) / w;
  if (abs(d) > 2.2) return 0.0;
  float spread = 1.0 - smoothstep(16.0 + 0.1 * h, 28.0 + 0.2 * h, abs(p.z + 14.0));
  float shape = exp(-d * d) * spread * smoothstep(0.5, 5.0, h) * (1.0 - smoothstep(55.0, 95.0, h));
  float n = fbm(p * vec3(0.13, 0.12, 0.13) - vec3(0.62, 0.62, 0.0) * uTime, 4);
  return clamp((shape * 1.25 - (1.0 - n) * 0.95 + 0.12) * 1.5, 0.0, 1.0) * smoothstep(0.02, 0.2, shape);
}

// ---------------------------------------------------------------- camera
void camera(in vec2 pixel, out vec3 ro, out vec3 rd) {
  vec3 at; float f;
  if (uView == 0) { ro = vec3(-27.0, 0.0, 40.0); ro.y = ground(ro.xz) + 13.0; at = vec3(4.0, 7.5, -9.0); f = 2.1; }
  else if (uView == 1) { ro = vec3(-14.0, 0.0, 7.0); ro.y = ground(ro.xz) + 2.6; at = vec3(0.5, 3.4, -5.0); f = 1.75; }
  else if (uView == 3) { ro = vec3(5.5, 0.0, 6.0); ro.y = ground(ro.xz) + 1.9; at = vec3(13.0, 0.0, -10.0); at.y = ro.y + 1.6; f = 1.6; }
  else if (uView == 4) { ro = vec3(-46.0, 0.0, 62.0); ro.y = ground(ro.xz) + 5.0; at = vec3(4.0, 24.0, -12.0); f = 1.7; }
  else { ro = vec3(11.5, 0.0, 1.5); ro.y = ground(ro.xz) + 1.3; at = vec3(-2.0, 4.0, -5.0); f = 1.6; }
  float a = uTime * 2.0 * PI / 12.0;
  ro += (uView == 0 ? 0.5 : 0.12) * vec3(sin(a), 0.3 * cos(a), 0.0);
  vec3 w = normalize(at - ro), u = normalize(cross(w, vec3(0, 1, 0))), v = cross(u, w);
  vec2 q = (2.0 * pixel - uRes) / uRes.y;
  rd = normalize(q.x * u + q.y * v + f * w);
}

// ---------------------------------------------------------------- light and sky
vec3 sunDir() { return gSun; }
vec3 sunLight() { return mix(vec3(3.3, 2.25, 1.25) * gSunTint, vec3(0.05, 0.07, 0.12), gNight); }
vec3 skyLight() { return mix(vec3(0.42, 0.52, 0.72), vec3(0.018, 0.026, 0.05), gNight); }
vec3 hazeColour() { return mix(vec3(0.72, 0.60, 0.48), vec3(0.016, 0.022, 0.04), gNight); }
vec3 skyColour(vec3 rd) {
  float y = max(rd.y, 0.0), s = max(dot(rd, sunDir()), 0.0);
  vec3 day = mix(vec3(0.86, 0.68, 0.48), vec3(0.16, 0.31, 0.60), 1.0 - exp(-3.6 * y));
  day += vec3(1.0, 0.55, 0.22) * (0.55 * pow(s, 10.0) + 0.9 * pow(s, 90.0)) + vec3(14.0, 10.0, 5.5) * smoothstep(0.9994, 0.9998, s);
  vec3 night = mix(vec3(0.03, 0.035, 0.06), vec3(0.005, 0.008, 0.02), 1.0 - exp(-3.0 * y));
  if (gNight > 0.0) { vec3 c = floor(rd * 170.0); night += 0.7 * step(0.9975, hash1(c)) * smoothstep(0.05, 0.3, y) * (1.0 - smoothstep(0.2, 0.5, length(fract(rd * 170.0) - 0.5))); }
  return mix(day, night, gNight);
}
vec3 farHills(vec3 rd, vec3 sky) {
  float a = atan(rd.z, rd.x) * 6.0;
  for (int i = 0; i < 3; i++) {
    float k = float(i);
    float h = 0.115 - 0.038 * k + 0.05 * (noise2(vec2(a * (0.7 + 0.3 * k) + 9.0 * k, k)) - 0.4) + 0.008 * noise2(vec2(a * 7.0, k));
    vec3 c = mix(hazeColour() * vec3(0.72, 0.78, 0.92), skyLight() * vec3(0.32, 0.42, 0.36), 0.2 + 0.25 * k);
    sky = mix(sky, c, smoothstep(0.0, 0.004, h - rd.y));
  }
  return sky;
}

// ---------------------------------------------------------------- trees: one place in each square of 10 m
const float CELL = 10.0;
float treeId(vec2 cell) { return (cell.x + 64.0) * 128.0 + cell.y + 64.0; }
vec2 treeCell(float id) { float x = floor(id / 128.0); return vec2(x - 64.0, id - x * 128.0 - 64.0); }
bool treeAt(vec2 cell, out vec2 base, out float height) {
  float h = hash1(cell + 11.3);
  base = (cell + 0.5 + 0.3 * (vec2(hash1(cell + 3.1), hash1(cell + 7.7)) - 0.5)) * CELL;
  height = 8.5 + 4.3 * hash1(cell + 5.9);
  if (abs(cell.x) > 60.0 || abs(cell.y) > 60.0) return false;
  if (base.y > 13.0 || h > (base.x < -12.0 ? 0.42 : 0.66)) return false;
  // Keep the three cameras free, and the view to the fire open.
  if (distance(base, vec2(11.5, 1.5)) < 7.0 || (base.x > -16.0 && base.x < 12.0 && base.y > -9.0)) return false;
  return true;
}
// A tree in its own space: base at the origin. Clump i of the crown (0 to 4): centre and radius.
vec4 treeClump(vec2 cell, float H, int i) {
  float k = float(i), a = k * 2.4 + 6.28 * hash1(cell + 1.7), r = i == 0 ? 0.0 : H * (0.13 + 0.03 * hash1(cell + k));
  float y = H * (i == 0 ? 0.88 : 0.56 + 0.075 * k + 0.05 * hash1(cell - k));
  vec2 lean = gTreeLean * y * (0.5 + 0.5 * y / H) + gSway * y * vec2(sin(uTime * 1.3 + cell.y * 2.0 + k), cos(uTime * 1.1 + cell.x));
  return vec4(cos(a) * r + lean.x, y, sin(a) * r + lean.y, H * (0.125 + 0.03 * hash1(cell + 2.0 * k + 0.5)));
}
float capsule(vec3 ro, vec3 rd, vec3 a, vec3 b, float r) {
  vec3 ba = b - a, oa = ro - a;
  float baba = dot(ba, ba), bard = dot(ba, rd), baoa = dot(ba, oa), rdoa = dot(rd, oa), oaoa = dot(oa, oa);
  float A = baba - bard * bard, B = baba * rdoa - baoa * bard, C = baba * oaoa - baoa * baoa - r * r * baba, h = B * B - A * C;
  if (h < 0.0) return -1.0;
  float t = (-B - sqrt(h)) / A, y = baoa + t * bard;
  return y > 0.0 && y < baba ? t : -1.0;
}
vec4 traceOneTree(vec3 ro, vec3 rd, float far, vec2 cell, vec2 base, float H) {
  vec3 o = ro - vec3(base.x, ground(base) - 0.15, base.y);
  float best = far, kind = -1.0, r = H * 0.017;
  vec3 top = treeClump(cell, H, 0).xyz, fork = vec3(top.x * 0.3, H * 0.42, top.z * 0.3);
  float t = capsule(o, rd, vec3(0), fork, r * 1.25); if (t > 0.0 && t < best) { best = t; kind = 0.0; }
  t = capsule(o, rd, fork, top, r * 0.8); if (t > 0.0 && t < best) { best = t; kind = 0.0; }
  for (int i = 0; i < 5; i++) {
    vec4 c = treeClump(cell, H, i);
    if (i > 0) { t = capsule(o, rd, fork, c.xyz, r * 0.5); if (t > 0.0 && t < best) { best = t; kind = 0.0; } }
    vec3 s = vec3(1.0, 1.45, 1.0) / c.w, q = (o - c.xyz) * s, d = rd * s;
    float A = dot(d, d), B = dot(q, d), D = B * B - A * (dot(q, q) - 1.0);
    if (D < 0.0) continue;
    D = sqrt(D);
    float a = max((-B - D) / A, 0.0), b = (-B + D) / A;
    if (b < 0.0 || a > best) continue;
    for (int j = 0; j < 6; j++) {
      float u = mix(a, b, (float(j) + 0.3) / 6.0);
      vec3 p = o + rd * u, e = q + d * u;
      float leaf = 1.05 - dot(e, e) + 1.5 * (noise(p * 1.5 + base.x) - 0.62) + 0.9 * (noise(p * 5.0) - 0.5);
      if (leaf > 0.25 + 1.6 * (1.0 - gLeaf)) { if (u < best) { best = u; kind = 1.0; } break; }
    }
  }
  if (kind < 0.0) return vec4(-1.0);
  return vec4(best, kind, treeId(cell), clamp((o.y + rd.y * best) / H, 0.0, 1.0));
}
vec4 traceTrees(vec3 ro, vec3 rd, float far) {
  vec2 c = floor(ro.xz / CELL), s = sign(rd.xz + 1e-6), inv = 1.0 / max(abs(rd.xz), vec2(1e-5));
  vec2 next = vec2(s.x > 0.0 ? (c.x + 1.0) * CELL - ro.x : ro.x - c.x * CELL, s.y > 0.0 ? (c.y + 1.0) * CELL - ro.z : ro.z - c.y * CELL) * inv;
  float t = 0.0;
  for (int i = 0; i < 26; i++) {
    vec2 base; float H;
    if (treeAt(c, base, H)) {
      vec2 q = ro.xz - base; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz), R = 0.36 * H;
      if (B * B - A * (dot(q, q) - R * R) > 0.0) { vec4 h = traceOneTree(ro, rd, far, c, base, H); if (h.x > 0.0) return h; }
    }
    if (next.x < next.y) { t = next.x; next.x += CELL * inv.x; c.x += s.x; } else { t = next.y; next.y += CELL * inv.y; c.y += s.y; }
    if (t > far || t > 230.0) break;
  }
  return vec4(-1.0);
}
// Sunlight that comes past the crowns, 0 to 1, soft.
float treeShadow(vec3 p) {
  vec3 d = sunDir(); float light = 1.0;
  vec2 c = floor(p.xz / CELL), s = sign(d.xz), inv = 1.0 / abs(d.xz);
  vec2 next = vec2(s.x > 0.0 ? (c.x + 1.0) * CELL - p.x : p.x - c.x * CELL, s.y > 0.0 ? (c.y + 1.0) * CELL - p.z : p.z - c.y * CELL) * inv;
  for (int i = 0; i < 6; i++) {
    vec2 base; float H;
    if (treeAt(c, base, H)) {
      vec3 o = p - vec3(base.x, ground(base) + 0.74 * H, base.y); o.xz -= gTreeLean * H * 0.6;
      vec3 q = o / vec3(1.0, 0.95, 1.0); float b = -dot(q, d);
      if (b > 0.0) { float r = length(q + d * b) / (0.29 * H); r += 0.55 * (noise(vec3(p.xz * 0.9, base.x)) - 0.5); light *= 1.0 - 0.75 * (1.0 - smoothstep(0.45, 1.05, r)); }
      float tr = length((p.xz - base) - d.xz * dot(p.xz - base, d.xz) / dot(d.xz, d.xz));
      if (dot(p.xz - base, d.xz) < 0.0) light *= 1.0 - 0.6 * (1.0 - smoothstep(0.1, 0.3, tr));
    }
    if (next.x < next.y) { next.x += CELL * inv.x; c.x += s.x; } else { next.y += CELL * inv.y; c.y += s.y; }
  }
  return light;
}

// ---------------------------------------------------------------- today's look
vec3 shadeGround(vec3 p) {
  vec3 n = groundNormal(p.xz);
  float a = noise2(p.xz * 0.35), b = noise2(p.xz * 2.3), c = noise2(p.xz * vec2(11.0, 7.0));
  vec3 col = mix(vec3(0.42, 0.32, 0.15), vec3(0.24, 0.24, 0.10), smoothstep(0.35, 0.75, a * 0.7 + b * 0.3));
  col *= 0.72 + 0.5 * c * b + 0.18 * a;
  float rock = smoothstep(0.86, 0.72, n.y);
  col = mix(col, vec3(0.36, 0.29, 0.23) * (0.6 + 0.7 * noise(p * vec3(0.9, 3.5, 0.9))), rock);
  float t = burnt(p.xz) + 1.6 * (b - 0.5);
  float char_ = smoothstep(0.0, 2.2, t);
  col = mix(col, vec3(0.045, 0.040, 0.038) + 0.07 * smoothstep(0.55, 0.9, a) * c, char_ * (1.0 - 0.6 * rock));
  float sun = max(dot(n, sunDir()), 0.0) * treeShadow(p + vec3(0, 0.05, 0));
  vec3 light = col * (sunLight() * sun + skyLight() * (0.55 + 0.45 * n.y));
  light += vec3(1.5, 0.35, 0.04) * smoothstep(0.45, 0.8, c * 0.5 + b * 0.6) * smoothstep(0.2, 1.0, t) * (1.0 - smoothstep(2.0, 9.0, t)) * (1.0 - rock);
  return light;
}
vec3 treeNormal(vec3 p, vec4 hit) {
  vec2 cell = treeCell(hit.z), base; float H; treeAt(cell, base, H);
  vec3 o = p - vec3(base.x, ground(base), base.y);
  if (hit.y < 0.5) return normalize(vec3(o.x - gTreeLean.x * o.y * 0.5, 0.0, o.z) + 1e-4);
  vec3 m = vec3(0.0); float near = 1e9;
  for (int i = 0; i < 5; i++) { vec4 c = treeClump(cell, H, i); vec3 d = (o - c.xyz) / c.w; float l = dot(d, d); if (l < near) { near = l; m = d * vec3(1.0, 1.4, 1.0); } }
  return normalize(m + 0.9 * (vec3(noise(p * 3.1), noise(p * 3.1 + 9.0), noise(p * 3.1 + 21.0)) - 0.5));
}
vec3 shadeTree(vec3 p, vec4 hit) {
  vec2 cell = treeCell(hit.z), base; float H; treeAt(cell, base, H);
  vec3 n = treeNormal(p, hit); float r = hash1(cell + 4.0), t = burnt(base);
  vec3 col; float wrap;
  if (hit.y > 0.5) { col = mix(vec3(0.13, 0.17, 0.07), vec3(0.21, 0.22, 0.10), r) * (0.65 + 0.8 * noise(p * 4.0)); wrap = 0.35; col = mix(col, vec3(0.055, 0.042, 0.034), smoothstep(1.0, 9.0, t)); }
  else { col = mix(vec3(0.50, 0.42, 0.34), vec3(0.30, 0.23, 0.18), smoothstep(0.35, 0.7, noise(p * vec3(3.0, 0.9, 3.0)))); wrap = 0.1; col = mix(col, vec3(0.03), smoothstep(0.0, 4.0, t) * (1.0 - 0.6 * smoothstep(0.2, 0.7, hit.w))); }
  float sun = clamp((dot(n, sunDir()) + wrap) / (1.0 + wrap), 0.0, 1.0);
  return col * (sunLight() * sun + skyLight() * (0.6 + 0.4 * n.y));
}
vec3 haze(vec3 c, float d, vec3 rd) { return mix(c, hazeColour() * (1.0 + 0.6 * (1.0 - gNight) * pow(max(dot(rd, sunDir()), 0.0), 6.0)), 1.0 - exp(-d * d * 0.000028 - d * 0.0012)); }
vec3 baseScene(vec3 ro, vec3 rd, out float depth) {
  float t = traceGround(ro, rd); depth = t > 0.0 ? t : 1000.0;
  vec4 h = traceTrees(ro, rd, t > 0.0 ? t : 230.0);
  if (h.x > 0.0) { depth = h.x; return haze(shadeTree(ro + rd * h.x, h), h.x, rd); }
  if (t > 0.0) return haze(shadeGround(ro + rd * t), t, rd);
  return farHills(rd, skyColour(rd));
}

// Flames of today: pictures that turn to the camera, one for each place on the front, blended as "screen".
vec3 todayFire(vec3 c, vec3 ro, vec3 rd, float depth) {
  vec3 add = vec3(0.0);
  vec3 f = normalize(vec3(rd.x, 0.0, rd.z));
  for (int i = 0; i < 56; i++) {
    float k = float(i), z = -46.0 + 1.15 * k + 0.6 * hash1(vec2(k, 1.0)), r = hash1(vec2(k, 2.0));
    float x = frontX(z) - 1.6 * hash1(vec2(k, 3.0));
    vec3 b = vec3(x, 0.0, z); vec3 to = b - ro; to.y = 0.0; float d = length(to);
    vec3 w = to / d; float dn = dot(rd, w); if (dn < 0.2) continue;
    float t = d / dn; if (t > depth + 1.0) continue;
    float h = flameHeight(z) * (0.75 + 0.5 * r); if (h < 0.3) continue;
    h *= 0.8 + 0.3 * sin(uTime * (5.0 + 3.0 * r) + 60.0 * r) * sin(uTime * 3.1 + 17.0 * r);
    vec3 p = ro + rd * t; float y = (p.y - ground(vec2(x, z)) + 0.1) / h; if (y < 0.0 || y > 1.0) continue;
    vec3 side = vec3(-w.z, 0.0, w.x);
    float u = (dot(p - b, side) - side.x * 0.42 * y * y * h) / max(0.62 * h, 1.7); if (abs(u) > 0.62) continue;
    if (hash1(vec2(k, 12.0)) > 0.8) continue;
    float n = noise2(vec2(u * 3.2 + r * 17.0, y * 3.0 - uTime * 2.6 + r * 5.0)), m = noise2(vec2(u * 7.0 - r * 9.0, y * 6.0 - uTime * 4.1));
    float hw = 0.5 * (1.0 - pow(y, 1.4)) * (0.75 + 0.5 * n), a = abs(u + (m - 0.5) * 0.18 * y);
    float body = (1.0 - smoothstep(hw * 0.6, hw, a)) * smoothstep(0.0, 0.06, y) * (1.0 - smoothstep(0.62 + 0.3 * n, 1.0, y));
    float core = (1.0 - smoothstep(0.0, hw * 0.6, a)) * (1.0 - smoothstep(0.05, 0.45, y));
    vec3 q = mix(vec3(0.85, 0.17, 0.012), vec3(1.0, 0.34, 0.03), smoothstep(0.15, 0.7, body) * (1.0 - 0.5 * y));
    q = mix(q, vec3(1.0, 0.7, 0.22), core * 0.85) * body * (0.35 + 0.65 * body) * 0.85;
    add = q + add * (1.0 - q);
  }
  // The flame covers what is behind it, so that a pale sky does not turn it pink.
  float a = clamp(max(add.r, max(add.g, add.b)), 0.0, 1.0); if (a < 0.004) return c;
  return mix(c, add / a * mix(vec3(1.25, 0.85, 0.5), vec3(2.1, 1.35, 0.75), a * a), pow(a, 0.8) * 0.95);
}
// Smoke of today: soft round pictures.
vec3 todaySmoke(vec3 c, vec3 ro, vec3 rd, float depth) {
  for (int i = 0; i < 60; i++) {
    float k = float(i), life = fract(k * 0.618 + uTime / 12.0), z = -40.0 + 0.85 * k + 1.5 * hash1(vec2(k, 4.0));
    float h = 1.0 + 62.0 * life, R = 2.4 + 0.17 * h, r = hash1(vec2(k, 5.0));
    float fx = frontX(z); vec3 b = vec3(fx + smokeLean(h) + (r - 0.5) * R * 1.4, ground(vec2(fx, z)) + h, z + (hash1(vec2(k, 6.0)) - 0.5) * R);
    vec3 to = b - ro; float t = dot(to, rd); if (t < 0.5) continue;
    vec3 v = ro + rd * t - b; float q = length(v) / R; if (q > 1.0) continue;
    float up = v.y / R, side = dot(v, normalize(cross(rd, vec3(0, 1, 0)))) / R;
    float n = 0.6 * noise2(vec2(side, up) * 1.7 + r * 31.0 + uTime * 0.05) + 0.4 * noise2(vec2(side, up) * 3.6 - r * 17.0);
    float a = smoothstep(1.0, 0.25, q + (n - 0.5) * 0.55) * 0.6 * smoothstep(0.0, 0.08, life) * (1.0 - smoothstep(0.65, 1.0, life)) * frontMask(z);
    a *= smoothstep(0.0, R * 0.7, depth - t + 0.5 * R) * smoothstep(0.5, 6.0, t);
    float lit = 0.45 + 0.55 * clamp(up * 0.7 + 0.5 + (n - 0.5) * 0.5, 0.0, 1.0);
    vec3 s = vec3(0.30, 0.285, 0.27) * (sunLight() * 0.42 * lit + skyLight() * (0.7 + 0.3 * lit));
    s += vec3(1.0, 0.36, 0.1) * (0.10 + 0.25 * gNight) * pow(1.0 - life, 4.0) * clamp(0.5 - 0.5 * up, 0.0, 1.0);
    c = mix(c, s, a);
  }
  return c;
}
// Embers of today: small points with a short trail.
vec3 todayEmbers(vec3 c, vec3 ro, vec3 rd, float depth) {
  float px = 1.0 / uRes.y;
  for (int i = 0; i < 44; i++) {
    float k = float(i), r = hash1(vec2(k, 7.0)), life = fract(r * 7.0 + uTime / (4.0 + 3.0 * hash1(vec2(k, 8.0))));
    float z = -36.0 + 44.0 * hash1(vec2(k, 9.0)), x0 = frontX(z), s = life * 30.0;
    float h = 2.0 + (9.0 + 14.0 * r) * sin(PI * min(1.0, life * 0.95 + 0.05)) + 0.8 * sin(uTime * 2.0 + k);
    vec3 p = vec3(x0 + s, 0.0, z + 2.0 * sin(k + uTime * 0.7)); p.y = ground(vec2(x0, z)) + 0.27 * s + h - 1.5 * life;
    vec3 to = p - ro; float t = dot(to, rd); if (t < 0.4 || t > depth) continue;
    float w = max(0.04, 1.15 * px * t);
    vec3 dir = normalize(vec3(1.0, 0.27 + 1.2 * cos(PI * life), 0.0)); vec3 v = ro + rd * t - p;
    float a = clamp(dot(v, -dir), 0.0, 1.5), d = length(v + dir * a);
    float heat = 1.0 - life, g = exp(-dot(v, v) / (w * w)) + 0.25 * exp(-d * d / (0.2 * w * w)) * (1.0 - a / 1.5);
    c += mix(vec3(0.9, 0.08, 0.01), vec3(2.5, 1.0, 0.2), heat) * g * smoothstep(0.0, 0.1, life) * (1.0 - smoothstep(0.85, 1.0, life));
  }
  return c;
}
vec3 today(vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, d);
  c = todayFire(c, ro, rd, d);
  c = todaySmoke(c, ro, rd, d);
  return todayEmbers(c, ro, rd, d);
}
vec3 toneMap(vec3 x) {
  x *= 0.85; x = (x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14);
  return pow(clamp(x, 0.0, 1.0), vec3(1.0 / 2.2));
}
