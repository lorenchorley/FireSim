// view: wide
// still: 7.1
// H10 Real smoke, light version: 18 steps, only where the leaning column is, one noise value for the billows and one for their shade. The front is taken as a smooth curve.

float h10Shape(vec3 p, float go) {
  float s = abs(p.z + 14.0), e = max(0.0, s - 15.0), fx = -3.0 + go - 0.04 * e * e, h = p.y - 0.27 * fx;
  if (h < 0.5 || h > 95.0) return 0.0;
  float d = (p.x - fx - smokeLean(h)) / (2.6 + 0.26 * h);
  return exp(-d * d) * (1.0 - smoothstep(15.0 + 0.1 * h, 28.0 + 0.2 * h, s)) * smoothstep(0.5, 6.0, h) * (1.0 - smoothstep(55.0, 95.0, h));
}
float h10Dens(float shape, vec3 p) {
  float n = clamp((n4(p * 0.115 - vec3(0.6667, 0.6667, 0.0) * uTime) - 0.28) / 0.44, 0.0, 1.0);
  return smoothstep(0.0, 0.45, shape * 1.05 - (1.0 - n) * 0.88);
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), sun = sunDir();
  float t = loopT(), go = 4.0 * (t < 10.5 ? t / 10.5 : 1.0 - smoothstep(10.5, 12.0, t));
  if (depth < 200.0) {                                         // shadow on the ground: two looks at the plain shape
    vec3 p = ro + rd * depth;
    c *= mix(vec3(0.30, 0.35, 0.44), vec3(1.0), exp(-1.3 * h10Shape(p + sun * 14.0, go) - 1.6 * h10Shape(p + sun * 32.0, go)));
  }
  vec4 f = keptFire(ro, rd, depth, 44); c = c * (1.0 - f.a) + f.rgb;

  vec3 lo = (vec3(-14.0, -8.0, -56.0) - ro) / rd, hi = (vec3(100.0, 75.0, 28.0) - ro) / rd, mn = min(lo, hi), mx = max(lo, hi);
  float t0 = max(max(mn.x, mn.y), max(mn.z, 0.5)), t1 = min(min(mx.x, mx.y), min(mx.z, min(depth, 130.0)));
  float m = 0.5 * (t0 + t1), h, k;                              // where the ray meets the middle of the leaning column: two corrections
  h = max(ro.y + rd.y * m + 0.8, 0.0); k = rd.x - rd.y * (0.7 + 0.008 * h); k = abs(k) < 0.12 ? 0.12 : k; m -= (ro.x + rd.x * m + 3.0 - go - smokeLean(h)) / k;
  h = clamp(ro.y + rd.y * m + 0.8, 0.0, 70.0); k = rd.x - rd.y * (0.7 + 0.008 * h); k = abs(k) < 0.12 ? 0.12 : k; m -= (ro.x + rd.x * m + 3.0 - go - smokeLean(h)) / k;
  float half_ = 1.35 * (2.6 + 0.26 * h) / abs(k) + 2.0; t0 = max(t0, m - half_ - 6.0); t1 = min(t1, m + half_);
  float dt = max(t1 - t0, 0.0) / 18.0, T = 1.0; vec3 L = vec3(0.0); t = t0 + dt * 0.7 * keptJitter();
  for (int i = 0; i < 18; i++) {
    if (T < 0.03 || t > t1) break;
    vec3 p = ro + rd * t; float shape = h10Shape(p, go);
    float d = shape > 0.03 ? h10Dens(shape, p) : 0.0;
    if (d > 0.01) {
      vec3 q = p + sun * 2.6;
      float shade = 4.5 * h10Dens(h10Shape(q, go), q) + 8.0 * h10Shape(p + sun * 9.0, go), above = p.y - 0.27 * (go - 3.0), soot = exp(-max(above - 3.0, 0.0) / 19.0);
      vec3 light = vec3(1.35, 1.02, 0.69) * (exp(-shade * 0.55) + 0.16 * exp(-shade * 0.10)) + vec3(0.10, 0.125, 0.175) * (0.45 + 0.75 * smoothstep(0.0, 45.0, above)) + vec3(4.2, 1.0, 0.13) * exp(-above / 4.8);
      float a = 1.0 - exp(-d * dt * mix(0.20, 0.34, soot));
      L += T * a * mix(vec3(0.93, 0.92, 0.90), vec3(0.13, 0.11, 0.10), soot) * light; T *= 1.0 - a;
    }
    t += dt;
  }
  c = keptEmbers(c * T + L, ro, rd, depth);
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
