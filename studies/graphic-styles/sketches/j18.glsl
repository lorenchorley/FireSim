// scene: land
// view: above
// J18 From the helicopter: a slow flight along the front, 330 m above the trees, looking down through gaps in the smoke. After 6 s it flies back.

void landCamera(in vec2 pixel, out vec3 ro, out vec3 rd) {
  float a = uTime * PI / 6.0, s = -cos(a); vec3 mid = vec3(2960.0, 0.0, 3490.0) + s * vec3(250.0, 0.0, -95.0);
  ro = mid + vec3(150.0, 500.0 + 14.0 * sin(a * 2.0), 330.0); vec3 at = mid + vec3(-25.0 + 45.0 * sin(a), 175.0, -70.0); gEye = ro;
  vec3 w = normalize(at - ro), u = normalize(cross(w, vec3(0.05 * sin(a), 1.0, 0.0))), v = cross(u, w); vec2 q = (2.0 * pixel - uRes) / uRes.y; rd = normalize(q.x * u + q.y * v + 1.45 * w);
}
// Smoke in torn banks that lean with the wind, between 215 and 415 m.
float j18Smoke(vec3 p) {
  float h = p.y - 215.0; vec3 q = vec3(p.x - 26.0 * uTime - 1.5 * h, p.y * 1.1 - 8.0 * uTime, p.z + 10.0 * uTime + 0.6 * h);
  float n = 0.70 * n4(q * 0.0046) + 0.30 * n4(q * 0.0160 + 2.0);
  return smoothstep(0.52, 0.72, n) * smoothstep(0.0, 50.0, h) * (1.0 - smoothstep(110.0, 200.0, h));
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = LAND_SUN, c = landBase(ro, rd, sun, LAND_LIGHT, d), P = ro + rd * d;
  if (d < 60000.0) c *= 1.0 - 0.55 * j18Smoke(P + sun * max(310.0 - P.y, 0.0) / sun.y);                   // shadows of the banks on the forest
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  float down = min(rd.y, -0.03), t = max((415.0 - ro.y) / down, 30.0), t1 = min(min((215.0 - ro.y) / down, d), 3200.0), dt = max(t1 - t, 0.0) / 34.0, T = 1.0; vec3 L = vec3(0.0); t += dt * keptJitter();
  for (int i = 0; i < 34; i++) {
    if (t > t1 || T < 0.02) break;
    vec3 p = ro + rd * t; float s = j18Smoke(p);
    if (s > 0.01) {
      float shade = 1.5 * j18Smoke(p + sun * 45.0) + 1.0 * j18Smoke(p + sun * 110.0), low = clamp((p.y - 215.0) / 200.0, 0.0, 1.0), k = (1.0 - exp(-s * dt * 0.017)) * smoothstep(30.0, 200.0, t), a = landArrival(p.xz), glow = exp(-abs(a - 0.6) * 0.5) * (1.0 - low);
      vec3 l = mix(vec3(0.34, 0.29, 0.25), vec3(0.70, 0.65, 0.59), 0.2 + 0.8 * low) * (LAND_LIGHT * (0.10 + 0.52 * exp(-0.95 * shade)) + vec3(0.13, 0.17, 0.25)) + vec3(1.2, 0.34, 0.05) * glow;
      L += T * k * landHaze(l, t, rd, sun); T *= 1.0 - k;
    }
    t += dt;
  }
  colour = vec4(toneMap(c * T + L), 1.0);
}
