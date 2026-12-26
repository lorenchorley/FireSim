// view: near
// G4 Flames with volume: the ray goes through burning gas; the colour comes from its temperature.
float lean(float h) { return 0.16 * h + 0.035 * h * h; }
// Light of hot soot, k = 0 (about 900 K, dull red) to 1 (about 1500 K, yellow white).
vec3 glow(float k) { return vec3(1.75, 0.80, 0.24) * pow(vec3(k), vec3(1.5, 2.7, 4.6)); }

// Returns how much burning gas there is; "heat" is its temperature.
float gas(vec3 p, float s, float h, float H, out float heat) {
  float u = h / H;
  vec3 q = vec3(s, h * 0.42 - uTime * 2.6, p.z);
  float slow = noise(vec3(q.x * 0.3, q.y * 0.55, q.z * 0.34));
  q.xz += (vec2(noise(q * vec3(0.7, 0.8, 0.7) + 17.0), noise(q * vec3(0.7, 0.8, 0.7) + 41.0)) - 0.5) * (0.6 + 2.6 * u);
  // Thin folded sheets: bright where the noise crosses its middle value.
  float a = noise(q * vec3(0.85, 0.75, 0.85)), b = noise(q * vec3(2.1, 1.7, 2.1) + 5.0), d = noise(q * vec3(4.6, 3.4, 4.6) + 9.0);
  float fold = 1.0 - abs(2.0 * (0.56 * a + 0.29 * b + 0.15 * d) - 1.0) * 3.5;
  float wide = mix(1.9, 0.7, clamp(u, 0.0, 1.0));
  float room = 1.0 - (s * s) / (wide * wide) - smoothstep(0.15, 1.15, u + 1.7 * (0.5 - slow)) * 1.7;
  float g = clamp(fold * 1.0 + room * 0.7 - 0.70 + 0.25 * (1.0 - smoothstep(0.0, 0.3, u)), 0.0, 1.0);
  heat = clamp(0.10 + 0.92 * g + 0.34 * (1.0 - u) * (1.0 - u) - 0.12 * u, 0.0, 1.15);
  return g;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = baseScene(ro, rd, depth);
  float far = depth < 0.0 ? 400.0 : min(depth, 400.0);
  float t = 0.5 + 0.3 * hash1(pixel), through = 1.0; vec3 light = vec3(0.0);
  for (int i = 0; i < 64; i++) {
    if (t > far || through < 0.03) break;
    vec3 p = ro + rd * t;
    float h = p.y - ground(p.xz), s = p.x - frontX(p.z) - lean(max(h, 0.0));
    float away = max(abs(s) - 2.0, h - 13.0);
    if (away > 0.0) { t += max(away * 0.7, 0.3); if (h > 30.0 && rd.y > 0.0) break; continue; }
    float dt = 0.24 + 0.0022 * t, heat;
    float g = gas(p, s, max(h, 0.0), max(flameHeight(p.z) * 1.1, 0.05), heat);
    if (g > 0.0) {
      float soot = g * 4.0;
      float stop = exp(-soot * dt);
      light += through * (1.0 - stop) * glow(heat);
      through *= stop;
    }
    t += dt;
  }
  c = c * through + light;
  c = todaySmoke(c, ro, rd, depth);
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
