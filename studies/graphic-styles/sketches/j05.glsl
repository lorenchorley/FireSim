// scene: land
// view: far
// J5 The long plume: strong wind bends the column flat; it runs over ridge after ridge to the horizon and draws its shadow on the land.
const vec2 J5_W = vec2(0.25, -0.9682);                         // the wind blows to the right and away

float j5Mid(float a) { return 290.0 + 560.0 * (1.0 - exp(-max(a, 0.0) / 600.0)) + 0.035 * a; }   // height of the middle, a metres downwind
float j5Shape(vec3 p) {
  vec2 q = p.xz - gPlume.xz; float a = dot(q, J5_W), s = dot(q, vec2(-J5_W.y, J5_W.x)), slope = 0.93 * exp(-max(a, 0.0) / 600.0), k = max(a, 0.0);
  s -= 90.0 * sin(a * 0.0011 + 1.0) * smoothstep(600.0, 3000.0, a);
  float v = (p.y - j5Mid(a)) / ((120.0 + 0.115 * min(k, 6000.0)) * sqrt(1.0 + slope * slope)), w = s / (150.0 + 0.19 * k);
  return exp(-v * v - w * w) * smoothstep(-170.0, 20.0, a) * exp(-k / 11000.0);
}
float j5Dens(vec3 p, float shape) {
  vec2 q = p.xz - gPlume.xz; float a = dot(q, J5_W), s = dot(q, vec2(-J5_W.y, J5_W.x)), g = 1.0 / (1.0 + max(a, 0.0) / 4500.0);
  vec3 r = vec3(a * 0.0030, p.y * 0.0052, s * 0.0046) * mix(1.0, g, 0.85); r.x -= 0.3333 * uTime;
  float n = mix(0.70, 0.94, 1.0 - g * g) * n4(r) + mix(0.30, 0.06, 1.0 - g * g) * n4(r * 3.1 + 2.0);
  return smoothstep(0.0, 0.46, shape * 1.08 - (1.0 - clamp((n - 0.30) / 0.40, 0.0, 1.0)) * 0.80);
}

void mainImage(out vec4 colour, in vec2 pixel) {
  gFlame = 1.3; gPlume = vec3(2950.0, 170.0, 2960.0);
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = LAND_SUN, c = landBase(ro, rd, sun, LAND_LIGHT, d);
  if (d < 60000.0) {                                           // shadow: where the way to the sun crosses the middle of the plume
    vec3 p = ro + rd * d; float a = dot(p.xz - gPlume.xz, J5_W); vec3 q = p + sun * ((j5Mid(a) - p.y) / sun.y); q += sun * ((j5Mid(dot(q.xz - gPlume.xz, J5_W)) - q.y) / sun.y);
    c *= mix(vec3(1.0), vec3(0.34, 0.40, 0.50), smoothstep(0.10, 0.75, j5Shape(q)) * exp(-d / 16000.0));
  }
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;

  // The way through the plume: between its two sides, which open like a wedge.
  vec2 o = ro.xz - gPlume.xz, S = vec2(-J5_W.y, J5_W.x); float a0 = dot(o, J5_W), a1 = dot(rd.xz, J5_W), s0 = dot(o, S), s1 = dot(rd.xz, S), t0 = 1.0, t1 = min(d, 13000.0);
  float w0 = 360.0 + 0.34 * a0, w1 = 0.34 * a1, k0 = s0 - w0, k1 = s1 - w1, m0 = -s0 - w0, m1 = -s1 - w1;               // k0 + k1 t < 0 and m0 + m1 t < 0
  if (abs(k1) > 1e-5) { if (k1 > 0.0) t1 = min(t1, -k0 / k1); else t0 = max(t0, -k0 / k1); }
  if (abs(m1) > 1e-5) { if (m1 > 0.0) t1 = min(t1, -m0 / m1); else t0 = max(t0, -m0 / m1); }
  float y0 = (170.0 - ro.y) / rd.y, y1 = (1900.0 - ro.y) / rd.y; t0 = max(t0, min(y0, y1)); t1 = min(t1, max(y0, y1));
  float T = 1.0, j = keptJitter(); vec3 L = vec3(0.0); float t = t0;
  if (t1 > t0) for (int i = 0; i < 46; i++) {
    float u = (float(i) + 1.0) / 46.0, e = t0 + (t1 - t0) * u * mix(u, 1.0, 0.35), dt = e - t; vec3 p = ro + rd * (t + dt * (0.35 + 0.3 * j)); t = e; if (T < 0.02) break;
    float shape = j5Shape(p); if (shape < 0.03) continue;
    float n = j5Dens(p, shape); if (n < 0.01) continue;
    vec3 q = p + sun * 85.0; float h = p.y - 170.0, shade = 2.4 * j5Dens(q, j5Shape(q)) + 4.2 * j5Shape(p + sun * 260.0), soot = exp(-max(dot(p.xz - gPlume.xz, J5_W), 0.0) / 2600.0), k = 1.0 - exp(-n * dt * 0.0085);
    vec3 l = LAND_LIGHT * (0.72 * exp(-0.55 * shade) + 0.10 * exp(-0.12 * shade)) + vec3(0.20, 0.26, 0.38) * 0.7 + vec3(2.6, 0.62, 0.09) * exp(-max(h, 0.0) / 75.0);
    L += T * k * landHaze(mix(vec3(0.80, 0.75, 0.69), vec3(0.34, 0.27, 0.22), soot) * l, t * 0.45, rd, sun); T *= 1.0 - k;
  }
  c = c * T + L;
  colour = vec4(toneMap(c), 1.0);
}
