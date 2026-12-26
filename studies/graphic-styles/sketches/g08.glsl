// view: wide
// G8 Soft smoke column: many soft puffs, each with a bright and a dark side.

const int G8_N = 64;          // 8 columns of 8
const float G8_LIFE = 12.0;

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  c = todayFire(c, ro, rd, depth);
  if (depth <= 0.0) depth = 1e5;

  vec3 sun = sunDir();
  vec3 sum = vec3(0.0); float wsum = 0.0, clear = 1.0;
  for (int i = 0; i < G8_N; i++) {
    float col = float(i % 8), row = float(i / 8);
    float seed = hash1(vec2(col, row) + 1.3);
    float u = fract(uTime / G8_LIFE + (row + hash1(vec2(col, 4.0))) / 8.0);
    float age = u * G8_LIFE;
    float z = -14.0 + (col - 3.5) * 5.2 + (seed - 0.5) * 6.0, h = 1.5 + 60.0 * u, x = frontX(z);
    vec3 p = vec3(x + smokeLean(h) + (hash1(vec2(row, col)) - 0.5) * 0.25 * h, ground(vec2(x, z)) + h, z);
    float r = (3.2 + 0.24 * h) * (0.8 + 0.5 * seed);

    vec3 oc = p - ro;
    float tc = dot(oc, rd);
    vec3 off = rd * tc - oc;                       // from the centre to the nearest point of the ray
    float b2 = dot(off, off) / (r * r);
    if (tc < 0.0 || b2 > 1.0) continue;
    float a = 1.0 - b2;
    float bulge = sqrt(a);
    float turn = uTime * 0.12;
    float f = fbm(off / r * 2.3 + vec3(seed * 50.0, -turn, seed * 17.0), 3);
    a = smoothstep(0.0, 0.75, a + (f - 0.5) * 1.5);
    a *= smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(0.45, 1.0, u)) * smoothstep(0.0, 0.3, 1.0 - b2) * 0.70;
    a *= clamp((depth - tc) / r + 0.5, 0.0, 1.0);   // no hard edge where a puff meets the ground
    if (a < 0.003) continue;

    vec3 n = normalize(off / r - rd * bulge + (f - 0.5) * vec3(0.9, 1.3, 0.9));
    float l = smoothstep(-0.55, 0.9, dot(n, sun));
    float soot = 1.0 - smoothstep(0.02, 0.55, u);
    vec3 lit  = mix(vec3(1.05, 0.88, 0.68), vec3(0.40, 0.31, 0.24), soot);
    vec3 dark = mix(vec3(0.15, 0.165, 0.215), vec3(0.04, 0.036, 0.04), soot);
    vec3 s = mix(dark, lit, l);
    s += vec3(1.0, 0.30, 0.05) * 0.8 * exp(-age * 1.1) * clamp(0.6 - n.y, 0.0, 1.0);   // the fire lights it from below
    float w = a * exp((60.0 - tc) * 0.10);                       // the nearer puff counts more
    sum += s * w; wsum += w;
    clear *= 1.0 - a;
  }
  if (wsum > 0.0) c = mix(sum / wsum, c, clear);
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
