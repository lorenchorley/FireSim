// scene: land
// view: far
// before: 0.95
// J3 The range at night: chains of fire over dark ridges, seen from a lookout many kilometres away, and their red light under smoke and cloud.
float fires(vec2 xz) { return smoothstep(0.44, 0.58, n4(vec3(xz * 0.00075, 6.0))) * smoothstep(900.0, 1700.0, length(xz - gEye.xz)); }                           // where the country burns
float landSpeed(vec2 xz) { return 0.30; }
float landArrival(vec2 xz) {                         // lines of equal time that follow the shape of the land
  if (fires(xz) < 0.20 + 0.5 * n1(vec3(xz * 0.0065, 2.0))) return -40.0;
  float t = loopT(), go = t < 10.5 ? t : 10.5 * (1.0 - smoothstep(10.5, 12.0, t));
  return mod(0.10 * go + 70.0 * n4(vec3(xz * 0.00060, 3.0)) + landHeight(xz) * 0.028 + 0.8 * n1(vec3(xz * 0.022, 1.0)), 13.0) - 0.2;
}
void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.95; gFlame = 1.25; vec3 ro, rd, red = vec3(1.0, 0.20, 0.025); float d; landCamera(pixel, ro, rd);
  vec3 c = landBase(ro, rd, LAND_SUN, vec3(0.05, 0.065, 0.11), d);
  if (d < 14000.0) c += red * 0.035 * fires((ro + rd * d).xz) * exp(-d / 9000.0);
  else if (rd.y > 0.012) {                           // cloud with red light from below
    vec3 q = ro + rd * (1500.0 / rd.y); float n = smoothstep(0.40, 0.68, n4(vec3(q.xz * 0.00030 + uTime * 0.004, 1.0))), far = exp(-length(q.xz - ro.xz) / 15000.0);
    c = mix(c, vec3(0.012, 0.014, 0.022) + red * (0.03 + 0.42 * smoothstep(0.30, 0.62, n4(vec3(q.xz * 0.00075, 6.0)))) * (0.4 + 0.9 * n), n * 0.85 * smoothstep(0.012, 0.06, rd.y) * (0.3 + 0.7 * far));
  }
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb * 1.25;
  // Smoke over the burning country: dark, red underneath.
  float t0 = 500.0, t1 = min(d, 13000.0), T = 1.0, u = keptJitter(); vec3 L = vec3(0);
  for (int i = 0; i < 30; i++) {
    float k = (float(i) + u) / 30.0, t = mix(t0, t1, k * k), dt = (t1 - t0) * 2.0 * k / 30.0; vec3 p = ro + rd * t; float h = p.y - 480.0; if (h < -250.0 || h > 1100.0) continue;
    vec2 foot = p.xz - vec2(0.9, -0.36) * max(h, 0.0); float g = fires(foot), n = n4(vec3(foot * 0.0016, h * 0.0022 - uTime * 0.035)), m = g * smoothstep(0.40, 0.66, n + 0.05) * (1.0 - smoothstep(500.0, 1100.0, h)) * smoothstep(-250.0, 0.0, h), a = 1.0 - exp(-m * dt * 0.0008);
    L += T * a * (vec3(0.010, 0.011, 0.015) + red * 0.60 * exp(-max(h + 60.0, 0.0) / 230.0) * (0.5 + 1.2 * n)); T *= 1.0 - a;
  }
  c = c * T + L;
  colour = vec4(toneMap(c), 1.0);
}
