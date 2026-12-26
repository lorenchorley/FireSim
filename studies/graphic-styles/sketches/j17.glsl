// scene: land
// view: above
// still: 7.6
// J17 The wind change: a line of dust and cloud crosses the valley (1 to 6 s). Behind it the smoke swings round, and the long side of the fire becomes its front.
const vec2 J17_W = vec2(-0.25, -0.968);                         // the new wind: from the eye to the far side

float j17Back() { return 1.0 - smoothstep(10.4, 12.0, loopT()); }
float j17Line() { return -5080.0 + 330.0 * loopT(); }                                                      // where the line is, in metres along the new wind
float j17Past(vec2 xz) { return max(j17Line() - dot(xz, J17_W) + 90.0 * (n1(vec3(xz * 0.0035, 2.0)) - 0.5), 0.0) / 330.0 * j17Back(); }   // seconds since the line passed
float j17Old(vec2 xz) {
  if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -400.0;
  vec3 q = vec3(xz * 0.022, 1.0); return 46.0 + 0.45 * min(loopT(), 5.0) * j17Back() - textureLod(uBurn, xz / 6400.0, 0.0).r + 2.4 * (n1(q) - 0.5) + 1.2 * (n1(q * 3.1) - 0.5);
}
float landArrival(vec2 xz) { return max(j17Old(xz), j17Old(xz - J17_W * 52.0 * min(j17Past(xz), 6.0))); }  // the burnt ground grows with the new wind
vec4 landFire(vec3 ro, vec3 rd, float depth) {                                                             // as in land.glsl; high at the new front, low on the other sides
  float far = min(depth, 9000.0), dt = 11.0, t = max(far - 15.5 * dt + dt * (keptJitter() - 0.5), 1.0), T = 1.0; vec3 L = vec3(0);
  for (int i = 0; i < 16; i++) {
    vec3 p = ro + rd * t; vec4 g = landRead(p.xz); float h = p.y - g.r * 1000.0, a = landArrival(p.xz);
    if (a > -0.2 && a < 1.6 && h < 110.0) {
      float past = smoothstep(0.2, 1.6, j17Past(p.xz)), head = smoothstep(-0.5, 2.5, j17Old(p.xz - J17_W * (52.0 * min(j17Past(p.xz), 6.0) + 60.0)) - a), right = smoothstep(-0.5, 2.5, j17Old(p.xz - vec2(56.0, -22.0)) - a);
      float H = (12.0 + 14.0 * g.a) * mix(0.45 + 1.8 * right, 0.35 + 3.0 * head, past) * (0.5 + 1.1 * n1(vec3(p.xz * 0.045, uTime * 1.3))), u = max(h, 0.0) / H, n = n4(vec3(p.xz * 0.055, h * 0.045 - uTime * 1.5));
      float k = clamp((1.25 - u + 1.9 * (n - 0.5)) * smoothstep(-0.2, 0.15, a) * (1.0 - smoothstep(0.5, 1.6, a)) * 1.5, 0.0, 1.0), c = 1.0 - exp(-k * 1.4); L += T * c * landFlameColour(clamp(k * (1.15 - 0.55 * u), 0.0, 1.0)); T *= 1.0 - c;
    }
    t += dt;
  }
  return vec4(L, 1.0 - T);
}
// The column turns from below: its foot feels the new wind first, its top last.
float landPlume(vec3 p, vec3 wind, float spread) {
  float h = max(p.y - gPlume.y, 0.0), k = smoothstep(0.0, 1.0, clamp((loopT() - 4.4 - h / 420.0) / 2.6, 0.0, 1.0)) * j17Back(), turn = mix(-0.38, -1.80, k), U = mix(5.4, 4.6, k), off = U * h * (0.10 + 0.00012 * h), R = 120.0 + 0.20 * (h + 0.6 * off), bend = U * (0.10 + 0.00024 * h);
  vec2 w = vec2(cos(turn), sin(turn)), q = p.xz - gPlume.xz, d = vec2((dot(q, w) - off) / sqrt(1.0 + bend * bend), 0.75 * dot(q, vec2(-w.y, w.x))) / R; return exp(-dot(d, d)) * smoothstep(-40.0, 90.0, p.y - gPlume.y) * (1.0 - smoothstep(900.0, 1500.0, h));
}

void mainImage(out vec4 colour, in vec2 pixel) {
  float now = loopT(), swing = smoothstep(4.6, 8.0, now) * j17Back(); gPlume = mix(vec3(3020.0, 200.0, 3060.0), vec3(2760.0, 260.0, 2680.0), swing);
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = LAND_SUN, c = landBase(ro, rd, sun, LAND_LIGHT, d), P = ro + rd * d, tan_ = vec3(0.62, 0.46, 0.29);
  float past = d < 60000.0 ? j17Past(P.xz) : 0.0, cool = smoothstep(0.0, 1.5, past);
  c = mix(c, c * vec3(0.66, 0.72, 0.82) + tan_ * 0.055, cool);                                             // duller, dusty light behind the line
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  f = landSmoke(ro, rd, d, LAND_WIND, 1.0, 40); c = c * (1.0 - f.a) + f.rgb;

  // The line itself: eight upright curtains of dust, one behind the other, with a roll of cloud on top.
  float along = dot(rd.xz, J17_W), s0 = dot(ro.xz, J17_W); vec2 side = vec2(-J17_W.y, J17_W.x);
  for (int i = 7; i >= 0; i--) {
    float k = float(i), s = j17Line() - 38.0 * (7.0 - k) + 30.0 * sin(k * 2.0), t = (s - s0) / along; if (along < 0.05 || t < 60.0 || t > d) continue;
    vec3 p = ro + rd * t; float x = dot(p.xz, side), g = p.y - textureLod(uLand, p.xz / 6400.0, 5.5).r * 1000.0, n = 0.65 * n4(vec3(x * 0.0040, p.y * 0.0060 - 0.1667 * uTime, k * 0.22)) + 0.35 * n4(vec3(x * 0.0125, p.y * 0.0165 - 0.3333 * uTime, k * 0.5 + 3.0));
    float bow = 0.72 + 0.28 * k / 7.0, high = (170.0 + 330.0 * (n1(vec3(x * 0.0030, 5.0, 0.5)) * 0.5 + 0.5)) * bow, u = g / high, a = smoothstep(0.0, 0.30, 1.0 - u + 2.0 * (n - 0.52)) * smoothstep(-60.0, 25.0, g) * 0.24;
    a *= smoothstep(0.6, 1.6, now) * j17Back() * smoothstep(60.0, 420.0, t);
    vec3 l = mix(tan_ * 0.62, vec3(0.95, 0.86, 0.74), smoothstep(0.35, 1.0, u)) * (0.48 + 1.05 * smoothstep(0.38, 0.64, n)); c = mix(c, landHaze(l, t, rd, sun), a);
  }
  colour = vec4(toneMap(c), 1.0);
}
