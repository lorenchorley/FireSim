// view: wide
// G9 Smoke with volume: light is followed through the smoke, and the smoke shades the ground.

// The column of smokeDensity() with its own billows, so that the way to the sun can use fewer octaves.
float g9Density(vec3 p, int oct) {
  float fx = frontX(p.z), h = p.y - ground(vec2(fx, p.z)), side = abs(p.z + 14.0);
  if (h < 0.5 || h > 95.0 || side > 45.0) return 0.0;
  float d = (p.x - fx - smokeLean(h)) / (2.6 + 0.26 * h);
  if (abs(d) > 2.0) return 0.0;
  float shape = exp(-d * d) * (1.0 - smoothstep(15.0 + 0.1 * h, 28.0 + 0.2 * h, side)) * smoothstep(0.5, 6.0, h) * (1.0 - smoothstep(55.0, 95.0, h));
  if (shape < 0.03) return 0.0;
  float n = fbm(p * 0.115 - vec3(0.50, 0.58, 0.0) * uTime, oct);
  n = clamp((n - 0.28) / 0.44, 0.0, 1.0);                                       // strong billows
  return smoothstep(0.0, 0.40, shape * 1.05 - (1.0 - n) * 0.88);
}

float g9ToSun(vec3 p) {     // how much smoke stands between p and the sun
  vec3 s = sunDir(); float sum = 0.0, t = 0.6, dt = 1.5;
  for (int i = 0; i < 6; i++) {
    sum += g9Density(p + s * (t + dt * 0.5), 2) * dt;
    t += dt; dt *= 1.6;
  }
  return sum;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth;
  vec3 c = baseScene(ro, rd, depth);
  bool sky = depth <= 0.0 || depth > 900.0;
  if (sky) depth = 1e5;
  vec3 sun = sunDir();
  float jit = hash1(pixel + 0.5);

  if (!sky) {                             // the shadow of the smoke
    float tau = g9ToSun(ro + rd * depth + vec3(0.0, 1.0, 0.0));
    c *= mix(vec3(0.26, 0.31, 0.40), vec3(1.0), exp(-tau * 0.14));
  }
  c = todayFire(c, ro, rd, depth);

  // Only the part of the ray inside a box around the column.
  vec3 lo = (vec3(-14.0, -8.0, -56.0) - ro) / rd, hi = (vec3(100.0, 75.0, 28.0) - ro) / rd, mn = min(lo, hi), mx = max(lo, hi);
  float t0 = max(max(mn.x, mn.y), max(mn.z, 0.5)), t1 = min(min(mx.x, mx.y), min(mx.z, min(depth, 130.0)));
  float dt = (t1 - t0) / 56.0, t = t0 + dt * jit, T = 1.0;
  vec3 L = vec3(0.0);
  float mu = dot(rd, sun);
  float phase = 0.55 + 0.9 * pow(max(mu, 0.0), 6.0) + 0.25 * max(-mu, 0.0);
  if (dt > 0.0) for (int i = 0; i < 56; i++) {
    vec3 p = ro + rd * t;
    float d = g9Density(p, 4);
    if (d > 0.01) {
      float above = p.y - ground(p.xz);
      float back = p.x - frontX(p.z);
      float soot = exp(-max(above - 3.0, 0.0) / 19.0);           // dark near the fire, white far from it
      float shade = g9ToSun(p);
      vec3 albedo = mix(vec3(0.93, 0.92, 0.90), vec3(0.13, 0.11, 0.10), soot);
      vec3 light = vec3(2.3, 1.72, 1.15) * phase * (exp(-shade * 0.55) + 0.16 * exp(-shade * 0.12));
      light += vec3(0.10, 0.125, 0.175) * (0.45 + 0.75 * smoothstep(0.0, 45.0, above));
      light += vec3(4.2, 1.0, 0.13) * exp(-above / 4.8 - abs(back) / 8.0);   // the fire inside its smoke
      float a = 1.0 - exp(-d * dt * mix(0.30, 0.42, soot));
      L += T * a * albedo * light;
      T *= 1.0 - a;
      if (T < 0.015) break;
    }
    t += dt;
  }
  c = c * T + L;
  c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
