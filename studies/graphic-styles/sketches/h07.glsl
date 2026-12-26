// view: wide
// H7 Smoke in the valley: in the evening the smoke sinks, flows down the slope and lies in the valley like a lake, round the ridges.

void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.42; gSun = normalize(vec3(-0.80, 0.13, -0.50)); gSunTint = vec3(1.15, 0.62, 0.36);
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), sun = gSun;
  float mu = max(dot(rd, sun), 0.0);
  vec3 warm = vec3(1.25, 0.56, 0.30), cool = vec3(0.17, 0.20, 0.31);
  vec3 lakeFar = mix(cool * 1.5, warm * 0.62, 0.35 + 0.5 * pow(mu, 2.0));
  if (depth > 900.0) {                                          // sky and five ridges that stand in the smoke
    float y = max(rd.y, 0.0), a = atan(rd.z, rd.x) * 6.0;
    c = mix(vec3(1.05, 0.50, 0.27), vec3(0.13, 0.19, 0.37), 1.0 - exp(-5.0 * y)) + vec3(1.2, 0.45, 0.13) * 0.6 * pow(mu, 8.0);
    for (int i = 0; i < 5; i++) {
      float k = float(i), n = n1(vec3(a * (1.0 + 0.45 * k) + 9.0 * k, 4.0 * k, 0.5)), m = n4(vec3(a * 0.5 + uTime * 0.012 * (k + 1.0), k * 1.7, uTime * 0.02));
      float h = 0.100 - 0.029 * k + 0.060 * (n - 0.45) + 0.007 * n1(vec3(a * 7.0, k, 2.5));
      vec3 ridge = mix(vec3(0.52, 0.33, 0.29), vec3(0.055, 0.075, 0.10), 0.22 + 0.19 * k);
      float mist = 1.0 - smoothstep(-0.032, -0.004, rd.y - h + 0.030 * m);
      c = mix(c, mix(ridge, lakeFar * (0.75 + 0.5 * m), mist), smoothstep(0.0, 0.003, h - rd.y));
    }
  }
  vec4 f = keptFire(ro, rd, depth, 44); c = c * (1.0 - f.a) + f.rgb;
  vec4 s = keptSmoke(ro, rd, depth, 20); s.rgb *= vec3(0.62, 0.50, 0.50); c = c * (1.0 - 0.6 * s.a) + 0.6 * s.rgb;

  // The lake and the thin stream that feeds it.
  float far = min(depth, 170.0), dt = far / 44.0, t = dt * hash1(pixel), T = 1.0; vec3 L = vec3(0.0);
  for (int i = 0; i < 44; i++) {
    if (T < 0.02) break;
    vec3 p = ro + rd * t;
    float hill = p.x < -45.0 ? -12.15 - 8.0 * (1.0 - exp((p.x + 45.0) / 30.0)) : 0.27 * p.x;
    float n = n4(vec3(p.x * 0.050 + uTime * 0.035, p.y * 0.10, p.z * 0.050 + uTime * 0.018));
    float top = -2.9 + 9.0 * (n - 0.5) - 0.02 * max(p.z - 20.0, 0.0), under = top - p.y, over = p.y - hill;
    float lake = smoothstep(-0.6, 2.2, under);
    float stream = (1.0 - smoothstep(0.8, 3.6 + 3.0 * (n - 0.5), over)) * (1.0 - smoothstep(-9.0, 0.0, p.x)) * (1.0 - smoothstep(4.0, 16.0, p.z)) * smoothstep(0.40, 0.62, n4(vec3(p.x * 0.05 + uTime * 0.09, 3.0, p.z * 0.11)));
    float d = max(lake * 0.20, stream * 0.16);
    if (d > 0.002) {
      float lit = exp(-max(under, 0.0) * 0.38);
      vec3 l = cool * (0.55 + 0.5 * lit) + warm * lit * (0.30 + 0.75 * smoothstep(0.42, 0.66, n) + 0.6 * pow(mu, 4.0));
      l += vec3(0.8, 0.19, 0.03) * exp(-abs(p.x + 1.0) / 4.0);
      float a = 1.0 - exp(-d * dt); L += T * a * l * 0.72; T *= 1.0 - a;
    }
    t += dt;
  }
  c = c * T + L;
  c = keptEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
