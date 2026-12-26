// scene: land
// view: far
// J16 Cliff country at sunset: walls that glow orange, blue ridges that fade into the distance, smoke that lies in the valley.
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = normalize(vec3(-0.80, 0.135, 0.56)), light = vec3(5.6, 1.85, 0.42);
  vec3 c = landBase(ro, rd, sun, light, d), air = vec3(0.17, 0.15, 0.26);
  if (d > 9000.0) { // clouds in thin rows, lit from below
    float k = 900.0 / max(rd.y, 0.03); vec2 q = (ro.xz + rd.xz * k) * vec2(0.00030, 0.00085) + uTime * 0.004; float n = smoothstep(0.50, 0.74, 0.65 * n4(vec3(q * 4.0, 1.0)) + 0.35 * n4(vec3(q * 15.0, 2.0)));
    c = mix(c, mix(vec3(1.10, 0.42, 0.20), vec3(0.62, 0.34, 0.40), smoothstep(0.05, 0.4, rd.y)), 0.75 * n * smoothstep(0.03, 0.12, rd.y));
    for (int i = 0; i < 4; i++) { float k = float(i), a = rd.x / rd.z * 3.0, h = 0.030 - 0.0095 * k + 0.012 * (n4(vec3(a * (1.2 + 0.5 * k) + 5.0 * k, k * 3.0, 1.0)) - 0.5); c = mix(c, mix(vec3(0.44, 0.36, 0.52), vec3(0.17, 0.20, 0.36), k / 3.0), smoothstep(0.0, 0.0025, h - rd.y)); }
    c *= vec3(0.95, 0.80, 0.80);
  } else c = mix(c * vec3(0.85, 0.72, 0.72), vec3(0.16, 0.18, 0.36), 0.55 * (1.0 - exp(-max(d - 1200.0, 0.0) / 5200.0)));
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  float t = 900.0, dt = (min(d, 6500.0) - t) / 26.0, T = 1.0; vec3 L = vec3(0); t += dt * keptJitter(); // smoke that lies in the valley, flat on top
  if (dt > 0.0) for (int i = 0; i < 26; i++) {
    vec3 p = ro + rd * t; float top = 300.0 + 55.0 * n4(vec3(p.xz * 0.0016 - vec2(uTime * 0.006, 0.0), 2.0)) + 40.0 * n4(vec3(p.xz * 0.006 - vec2(uTime * 0.012, 0.0), 5.0)), k = 1.0 - exp(-smoothstep(top + 25.0, top - 60.0, p.y) * dt * 0.0016);
    L += T * k * mix(air, vec3(0.85, 0.36, 0.17), 0.50 * smoothstep(top - 110.0, top + 10.0, p.y)); T *= 1.0 - k; t += dt;
  }
  c = c * T + L; gPlume = vec3(2900.0, 230.0, 3020.0); vec4 s = landSmoke(ro, rd, d, vec3(7.0, 0.0, -3.0), 0.55, 30); s.rgb *= vec3(0.90, 0.46, 0.32); c = c * (1.0 - s.a) + s.rgb;
  c += vec3(0.30, 0.11, 0.03) * pow(max(dot(rd, normalize(vec3(-0.9, 0.05, -0.45))), 0.0), 6.0);
  colour = vec4(toneMap(c * 0.85), 1.0);
}
