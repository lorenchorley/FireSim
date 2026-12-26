// view: near
// G11 Cartoon sparks: large flat stars with a tail and a dark outline, easy to follow.

const int G11_N = 26;

float g11Seg(vec3 ro, vec3 rd, vec3 a, vec3 b, out float t, out float s) {   // eye ray to segment
  vec3 u = b - a, w = a - ro;
  float ud = dot(u, rd), wd = dot(w, rd), den = dot(u, u) - ud * ud;
  s = den > 1e-5 ? clamp((ud * wd - dot(w, u)) / den, 0.0, 1.0) : 0.0;
  vec3 q = a + u * s - ro;
  t = dot(q, rd);
  return length(q - rd * t);
}

vec3 g11Path(float seed, float z, float age) {
  vec3 p = vec3(frontX(z), 0.0, z);
  p.y = ground(p.xz) + 4.0;
  vec3 w = windAt(p + vec3(0.0, 5.0, 0.0));
  float up = 6.5 + 4.0 * fract(seed * 13.0);
  p += w * age * 0.85 + vec3(0.0, up * age - 1.9 * age * age, 0.0);
  p.z += 1.6 * sin(age * 2.2 + seed * 30.0) * min(age, 1.0);
  p.y = max(p.y, ground(p.xz) + 0.4);
  return p;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  c = todayFire(c, ro, rd, depth);
  c = todaySmoke(c, ro, rd, depth);
  if (depth <= 0.0) depth = 1e5;
  vec3 side = normalize(cross(rd, vec3(0.0, 1.0, 0.0))), up = cross(side, rd);

  float best = depth; vec3 paint = c;
  for (int i = 0; i < G11_N; i++) {
    float fi = float(i), seed = hash1(vec2(fi, 2.0));
    float life = mod(fi, 2.0) < 0.5 ? 3.0 : 4.0;               // both divide 12 s
    float u = fract(uTime / life + hash1(vec2(fi, 8.0)));
    float age = u * life;
    float z = -14.0 + (hash1(vec2(fi, 5.0)) - 0.5) * 38.0;
    vec3 a = g11Path(seed, z, age), b = g11Path(seed, z, max(age - 0.42, 0.0));
    float size = (0.52 + 0.36 * fract(seed * 7.0)) * smoothstep(0.0, 0.08, u) * (1.0 - smoothstep(0.80, 1.0, u));
    float t, s;
    float d = g11Seg(ro, rd, a, b, t, s);
    if (t < 0.5 || t > best || d > size * 2.2) continue;
    float line = max(size * 0.17, t * max(0.0022, 0.8 / uRes.y));
    // the star
    vec3 q = ro + rd * dot(a - ro, rd) - a;
    float x = dot(q, side), y = dot(q, up), r = length(q);
    float ang = atan(y, x) + uTime * 2.0944 * (seed > 0.5 ? 1.0 : -1.0);
    float star = size * (0.72 + 0.38 * cos(5.0 * ang));
    float tail = size * 0.52 * (1.0 - s);
    if (r < star)              { paint = r < star * 0.55 ? vec3(1.6, 1.35, 0.50) : vec3(1.5, 0.72, 0.06); best = t; }
    else if (d < tail && s > 0.0) { paint = s < 0.45 ? vec3(1.4, 0.50, 0.04) : vec3(1.0, 0.13, 0.03); best = t; }
    else if (r < star + line || (d < tail + line && s < 0.97)) { paint = vec3(0.07, 0.02, 0.02); best = t; }
  }
  colour = vec4(toneMap(paint), 1.0);
}
