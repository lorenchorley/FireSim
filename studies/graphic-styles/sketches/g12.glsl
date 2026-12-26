// view: near
// G12 Glowing embers: three kinds (sparks, leaves, bark), each with its size, glow and trail; they darken as they cool.

const int G12_N = 63;

float g12Seg(vec3 ro, vec3 rd, vec3 a, vec3 b, out float t, out float s) {
  vec3 u = b - a, w = a - ro;
  float ud = dot(u, rd), wd = dot(w, rd), den = dot(u, u) - ud * ud;
  s = den > 1e-5 ? clamp((ud * wd - dot(w, u)) / den, 0.0, 1.0) : 0.0;
  vec3 q = a + u * s - ro;
  t = dot(q, rd);
  return length(q - rd * t);
}

vec3 g12Heat(float h) {        // 1 yellow-white, 0.5 orange, 0.2 dull red, 0 black
  return vec3(2.6, 0.0, 0.0) * smoothstep(0.02, 0.55, h)
       + vec3(0.0, 1.45, 0.0) * smoothstep(0.22, 1.0, h)
       + vec3(0.0, 0.0, 0.65) * smoothstep(0.62, 1.1, h);
}

vec3 g12Path(float kind, float seed, float z, float age) {
  vec3 p = vec3(frontX(z), 0.0, z);
  p.y = ground(p.xz) + 3.0 + 4.0 * fract(seed * 5.0);
  vec3 w = windAt(p + vec3(0.0, 5.0, 0.0));
  float rise = kind < 0.5 ? 6.0 : (kind < 1.5 ? 5.2 : 7.0), fall = kind < 0.5 ? 0.5 : (kind < 1.5 ? 0.85 : 1.25);
  rise *= 0.65 + 0.7 * fract(seed * 11.0);
  p += w * age * (kind < 0.5 ? 0.95 : 0.8) + vec3(0.0, rise * age - fall * age * age, 0.0);
  float sway = kind < 0.5 ? 0.5 : (kind < 1.5 ? 1.1 : 0.4);
  p += sway * min(age, 1.0) * vec3(0.5 * sin(age * 3.1 + seed * 60.0), 0.6 * sin(age * 4.3 + seed * 20.0), sin(age * 2.6 + seed * 90.0));
  p.y = max(p.y, ground(p.xz) + 0.12);
  return p;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  c = todayFire(c, ro, rd, depth);
  c = todaySmoke(c, ro, rd, depth);
  if (depth <= 0.0) depth = 1e5;

  for (int i = 0; i < G12_N; i++) {
    float fi = float(i), seed = hash1(vec2(fi, 2.0));
    float m = mod(fi, 7.0), kind = m < 4.0 ? 0.0 : (m < 6.0 ? 1.0 : 2.0);   // 4 sparks, 2 leaves, 1 strip of bark
    float life = kind < 0.5 ? 2.0 : (kind < 1.5 ? 4.0 : 6.0);
    float u = fract(uTime / life + hash1(vec2(fi, 8.0))), age = u * life;
    float z = -14.0 + (hash1(vec2(fi, 5.0)) - 0.5) * 38.0;
    float size = kind < 0.5 ? 0.075 : (kind < 1.5 ? 0.19 : 0.34);
    float trail = kind < 0.5 ? 0.16 : (kind < 1.5 ? 0.10 : 0.30);
    vec3 a = g12Path(kind, seed, z, age), b = g12Path(kind, seed, z, max(age - trail, 0.0));
    float t, s, d = g12Seg(ro, rd, a, b, t, s);
    if (t < 0.5 || t > depth || d > size * 14.0) continue;
    float px = t * 0.6 / uRes.y;                                   // never thinner than a pixel, but then fainter
    float r = max(size, px), thin = size / r;
    float heat = (1.0 - pow(u, 1.4)) * (0.90 + 0.10 * sin(age * 5.0 + seed * 50.0));
    float show = smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(0.92, 1.0, u));
    float headD = length(ro + rd * dot(a - ro, rd) - a);
    float body = 1.0 - smoothstep(r * 0.6, r * 1.3, headD);
    float tail = (1.0 - smoothstep(0.0, r * (1.1 - 0.8 * s), d)) * (1.0 - s) * 0.7;
    float halo = exp(-headD / (r * 2.6)) * 0.75 * heat;
    vec3 hot = g12Heat(heat);
    c = mix(c, vec3(1.7, 0.42, 0.04) * heat, clamp(halo * show * thin, 0.0, 0.8));               // glow in the air, kept orange before a bright sky
    c = mix(c, hot, clamp(tail * show * thin * (0.35 + heat), 0.0, 1.0));
    c = mix(c, vec3(0.025, 0.02, 0.02) + hot * 1.3, body * show * thin);                         // cold, the body is a dark speck
  }
  colour = vec4(toneMap(c), 1.0);
}
