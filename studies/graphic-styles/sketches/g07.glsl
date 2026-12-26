// view: wide
// G7 Cartoon smoke: round clouds in three flat tones with a drawn outline.

const int G7_N = 60;          // clouds in the air at one time: 6 columns of 10
const float G7_LIFE = 12.0;   // seconds from the front to the last puff (the scene repeats after 12 s)
vec4 g7Puff(int i) {          // centre and radius
  float col = float(i % 6), row = float(i / 6);
  float seed = hash1(vec2(col, row) + 3.7);
  float u = fract(uTime / G7_LIFE + (row + 0.6 * hash1(vec2(col, 9.0))) / 10.0);
  float z = -14.0 + (col - 2.5) * 6.6 + (seed - 0.5) * 6.0, h = 3.0 + 56.0 * u, x = frontX(z);
  vec3 p = vec3(x + smokeLean(h), ground(vec2(x, z)) + h, z);
  p.y += 0.5 * sin(uTime * 6.2832 / 3.0 + seed * 40.0);
  float r = mix(2.0, 8.0, sqrt(u)) * (0.75 + 0.5 * seed);
  r *= smoothstep(0.0, 0.07, u) * (1.0 - smoothstep(0.72, 1.0, u));   // grows, then shrinks away
  r *= 1.0 + 0.05 * sin(uTime * 6.2832 / 1.5 + seed * 20.0);          // a slow bounce
  return vec4(p, r);
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  c = todayFire(c, ro, rd, depth);
  if (depth <= 0.0) depth = 1e5;

  float best = depth;
  int kind = 0;               // 1 outline, 2 body
  vec3 n = vec3(0.0); float young = 0.0;
  for (int i = 0; i < G7_N; i++) {
    vec4 s = g7Puff(i);
    if (s.w < 0.05) continue;
    vec3 oc = s.xyz - ro;
    float tc = dot(oc, rd);
    float b = length(oc - rd * tc);
    float w = min(tc * max(0.0032, 1.0 / uRes.y), s.w * 0.25);
    if (tc < 0.0 || b > s.w + w) continue;
    if (b > s.w) {
      if (tc < best) { best = tc; kind = 1; }
    } else {
      float t = tc - sqrt(s.w * s.w - b * b);
      if (t < best) { best = t; kind = 2; n = (ro + rd * t - s.xyz) / s.w; young = 1.0 - smoothstep(2.5, 6.0, s.w); }
    }
  }
  if (kind == 1) c = vec3(0.035, 0.035, 0.06);
  if (kind == 2) {
    float l = dot(n, normalize(sunDir() + vec3(0.0, 0.45, 0.0) - 0.75 * rd));   // partly from the eye: the tones become crescents
    vec3 light = mix(vec3(0.95, 0.88, 0.76), vec3(0.34, 0.30, 0.30), young);
    vec3 mid   = mix(vec3(0.40, 0.40, 0.46), vec3(0.14, 0.13, 0.15), young);
    vec3 dark  = mix(vec3(0.15, 0.155, 0.23), vec3(0.055, 0.05, 0.075), young);
    c = l > 0.60 ? light : (l > 0.12 ? mid : dark);
    if (young > 0.45 && n.y < -0.42) c = vec3(0.90, 0.22, 0.03);   // the fire below, one flat tone
  }
  c = todayEmbers(c, ro, rd, best);
  colour = vec4(toneMap(c), 1.0);
}
