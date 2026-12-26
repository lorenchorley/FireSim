// view: ground
// still: 7.5
// H9 Day turned to night: the column closes over the place where you stand; only a red edge of light is left on the horizon.

void mainImage(out vec4 colour, in vec2 pixel) {
  float t = loopT(), k = smoothstep(0.0, 5.0, t) * (1.0 - smoothstep(9.6, 12.0, t));      // slow: day, night, day
  gNight = 0.96 * k; gSunTint = mix(vec3(1.0), vec3(0.5, 0.10, 0.03), k);
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth);
  vec3 P = ro + rd * depth, red = vec3(1.0, 0.17, 0.025);
  float mu = max(dot(rd, gSun), 0.0);
  if (depth > 900.0) {
    // A ceiling of smoke, 26 m above the eye. It comes from the front and rolls away over the head.
    float up = max(rd.y, 0.035), d = 26.0 / up; vec2 q = (ro.xz + rd.xz * d) * 0.022;
    float n = n4(vec3(q.x - 0.1667 * uTime, q.y, 0.0833 * uTime)), m = n4(vec3(q * 2.3 - vec2(0.3333 * uTime, 0.0), 3.0));
    float seen = smoothstep(0.01, 0.075, rd.y); n = mix(0.5, n, seen); m = mix(0.5, m, seen);
    float roll = clamp((0.65 * n + 0.35 * m - 0.30) / 0.40, 0.0, 1.0);
    float glow = exp(-abs(ro.x + rd.x * d + 1.0) / 20.0);
    vec3 roof = mix(vec3(0.010, 0.008, 0.008), vec3(0.075, 0.052, 0.042), roll) + red * vec3(1.0, 1.3, 1.0) * 0.20 * glow * roll;
    vec3 edge = red * (0.55 + 1.3 * pow(mu, 4.0)) * exp(-rd.y * 9.0) + vec3(1.5, 0.36, 0.045) * exp(-max(rd.y - 0.05, 0.0) * 26.0) * (0.25 + 0.75 * pow(mu, 3.0));
    float low = smoothstep(0.075, 0.24, rd.y + 0.13 * (n - 0.5));
    vec3 dark = mix(edge * (0.55 + 0.6 * m), roof, low);
    float ridge = 1.0 - smoothstep(0.0, 0.004, rd.y - 0.045 - 0.055 * n1(vec3(atan(rd.z, rd.x) * 7.0, 3.0, 0.5)));
    dark = mix(dark, vec3(0.028, 0.012, 0.010), ridge);
    float cover = smoothstep(0.0, 0.35, k * 1.5 - 0.35 * roll - 0.25 * (1.0 - low) - 0.10);
    c = mix(c, dark, cover);
  } else {
    float n = max(groundNormal(P.xz).y, 0.3);
    c *= mix(vec3(1.0), vec3(0.60, 0.36, 0.28), k);
    c += k * vec3(0.16, 0.13, 0.08) * (0.6 * keptLight(P, vec3(0.0, n, 0.0)) + red * 0.06);
    c = mix(c, red * 0.055, k * (1.0 - exp(-depth * 0.007)));                              // red haze far away
  }
  vec4 f = keptFire(ro, rd, depth, 28); c = c * (1.0 - f.a) + f.rgb;
  vec4 s = keptSmoke(ro, rd, depth, 18); s.a *= 1.0 - 0.75 * k; s.rgb *= (1.0 - 0.75 * k) * mix(vec3(1.0), vec3(0.22, 0.13, 0.10), k); c = c * (1.0 - s.a) + s.rgb;
  c = keptEmbers(c, ro, rd, depth);
  gNight = 0.0;                                                              // less glare: it has to stay dark
  colour = vec4(toneMap(keptCamera(c, pixel) * (1.0 - 0.22 * k)), 1.0);
}
