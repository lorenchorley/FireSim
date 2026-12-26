// view: wide
// still: 7.1
// H6 Smoke that shows the fuel: three plumes in one column. Black over the hottest part, grey from grass, white steam from damp leaves.

// x: black, y: grey, z: white. How much of each there could be at p, before the billows.
vec3 h6Plumes(vec3 p, float go) {
  float e = max(0.0, abs(p.z + 14.0) - 15.0), fx = -3.0 + go - 0.04 * e * e, h = p.y - 0.27 * fx;
  if (h < 0.3 || h > 95.0) return vec3(0.0);
  float d = (p.x - fx - smokeLean(h)) / (2.4 + 0.24 * h);
  vec3 z = (vec3(p.z) - vec3(-31.0, -13.0, 3.0)) / (vec3(8.5, 7.0, 6.5) + vec3(0.13, 0.09, 0.07) * h);
  vec3 top = 1.0 - smoothstep(vec3(60.0, 34.0, 15.0), vec3(95.0, 62.0, 34.0), vec3(h));       // steam dissolves first
  return exp(-d * d - z * z) * top * smoothstep(0.3, 5.0, h);
}
float h6Dens(vec3 q, vec3 p) {
  float n = clamp((n4(p * 0.115 - vec3(0.6667, 0.6667, 0.0) * uTime) - 0.28) / 0.44, 0.0, 1.0);
  return smoothstep(0.0, 0.38, max(q.x, max(q.y, q.z)) * 1.08 - (1.0 - n) * 0.95);
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), sun = sunDir();
  vec4 f = keptFire(ro, rd, depth, 44); c = c * (1.0 - f.a) + f.rgb;
  float t = loopT(), go = 4.0 * (t < 10.5 ? t / 10.5 : 1.0 - smoothstep(10.5, 12.0, t));

  vec3 lo = (vec3(-14.0, -8.0, -60.0) - ro) / rd, hi = (vec3(100.0, 75.0, 28.0) - ro) / rd, mn = min(lo, hi), mx = max(lo, hi);
  float t0 = max(max(mn.x, mn.y), max(mn.z, 0.5)), t1 = min(min(mx.x, mx.y), min(mx.z, min(depth, 140.0))), dt = max(t1 - t0, 0.0) / 44.0, T = 1.0;
  vec3 L = vec3(0.0); t = t0 + dt * hash1(pixel);
  float glow = 1.0 + 0.8 * pow(max(dot(rd, sun), 0.0), 6.0);
  for (int i = 0; i < 44; i++) {
    if (t > t1 || T < 0.02) break;
    vec3 p = ro + rd * t, q = h6Plumes(p, go);
    float d = q.x + q.y + q.z > 0.02 ? h6Dens(q, p) : 0.0;
    if (d > 0.01) {
      vec3 s1 = p + sun * 2.5, s2 = p + sun * 9.0, q2 = h6Plumes(s2, go);
      float shade = 6.0 * h6Dens(h6Plumes(s1, go), s1) + 7.0 * max(q2.x, max(q2.y, q2.z));
      vec3 w = q * q * q; w /= w.x + w.y + w.z + 1e-5;
      vec3 albedo = w.x * vec3(0.085, 0.066, 0.055) + w.y * vec3(0.50, 0.50, 0.52) + w.z * vec3(0.97, 0.97, 0.96);
      float h = p.y - 0.27 * p.x, steam = 1.0 + 0.25 * w.z;
      vec3 light = vec3(1.55, 1.20, 0.84) * glow * steam * (exp(-shade * 0.50) + 0.14 * exp(-shade * 0.1)) + vec3(0.125, 0.15, 0.20) * steam;
      light += vec3(5.0, 1.1, 0.13) * exp(-max(p.y - 0.27 * (go - 3.0), 0.0) / 4.5) * (0.4 + 3.0 * w.x);
      float a = 1.0 - exp(-d * dt * dot(w, vec3(0.55, 0.30, 0.24)));
      L += T * a * albedo * light; T *= 1.0 - a;
    }
    t += dt;
  }
  c = keptEmbers(c * T + L, ro, rd, depth);
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
