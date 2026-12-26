// view: near
// H4 Flames behind dark smoke: smoke and fire in one march. Smoke takes away blue and green first, so the fire turns deep red.
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d), T = vec3(1), L = vec3(0), sun = sunLight() * 0.5, sky = skyLight();
  float t = 1.0 + 0.4 * hash1(pixel), far = min(d, 120.0);
  for (int i = 0; i < 48; i++) {
    if (t > far || T.r < 0.03) break;
    vec3 p = ro + rd * t; float h = max(p.y - ground(p.xz), 0.0), x = p.x - frontX(p.z), wide = 3.6 + 0.34 * h, m = (x - 0.42 * h + 0.6) / wide;
    float away = (abs(m) - 1.0) * wide, dt = 0.30 + 0.011 * t;
    if (away > 0.0 || h > 45.0) { if (h > 45.0 && rd.y > 0.0) break; t += max(away * 0.7, 0.4); continue; }
    float mask = frontMask(p.z), s = x - keptLean(h), H = max(flameHeight(p.z) * 1.15, 0.05), heat = 0.0, g = 0.0;
    if (abs(s) < 2.0 && h < 12.0) g = keptGas(s, h, p.z, H, heat);
    // Billows that roll up and over the front; low down they leave gaps.
    vec3 q = vec3(p.x - 1.7 * uTime, p.y - 2.3 * uTime, p.z) * 0.13; float n = n4(q), fine = n4(q * 2.7 + 1.7);
    float shape = 1.0 - m * m, e = smoothstep(0.46, 0.66, n * 0.8 + fine * 0.2 + 0.16 * shape - 0.17 * exp(-h * 0.5) + 0.10 * smoothstep(3.0, 14.0, h)) * smoothstep(0.0, 0.35, shape) * mask;
    float up = n4(q + vec3(-0.12, 0.16, -0.10));      // towards the light: a cheap bright side
    vec3 smoke = vec3(0.085, 0.072, 0.062) * (sun * clamp(0.35 + 5.0 * (n - up), 0.05, 1.3) + sky * (0.5 + 0.03 * h));
    smoke += vec3(1.25, 0.13, 0.006) * exp(-abs(s) * 0.55 - h * 0.24) * (0.10 + 1.7 * fine * fine) * mask;
    vec3 a = 1.0 - exp(-(e * 1.25 * vec3(1.0, 1.5, 2.2) + g * 3.4) * dt); float part = g * 3.4 / (g * 3.4 + e * 1.25 + 1e-3);
    L += T * a * mix(smoke, keptHeat(heat * 0.92), part); T *= 1.0 - a; t += dt;
  }
  c = c * T + L;
  colour = vec4(toneMap(keptEmbers(c, ro, rd, d) * 1.05), 1.0);
}
