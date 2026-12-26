// scene: land
// view: above
// still: 11
// J19 Heat lens: a round window in the real picture shows the heat. It looks through the smoke and finds hot spots.
vec2 lens() { float a = uTime * PI / 6.0; return vec2(0.34 + 0.40 * cos(a), 0.02 + 0.17 * sin(2.0 * a)); }
vec3 heatColour(float h) { vec3 c = vec3(0.90, 0.96, 1.0) * pow(h, 1.25); c = mix(c, vec3(1.0, 0.83, 0.32), smoothstep(0.55, 0.68, h)); c = mix(c, vec3(1.0, 0.50, 0.10), smoothstep(0.66, 0.78, h)); return mix(c, vec3(1.0, 0.97, 0.90), smoothstep(0.80, 0.96, h)); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec2 e = (2.0 * pixel - uRes) / uRes.y - lens(); float r = length(e) / 0.44, px = 2.0 / (0.44 * uRes.y); vec3 ro, rd, c; float d; landCamera(pixel, ro, rd);
  c = landBase(ro, rd, LAND_SUN, LAND_LIGHT, d); vec4 f = landFire(ro, rd, d), s = landSmoke(ro, rd, d, LAND_WIND, 1.0, 40);
  c = c * (1.0 - f.a) + f.rgb; c = toneMap(c * (1.0 - s.a) + s.rgb);
  if (r < 1.0) {
    float h = 0.04;
    if (d < 9000.0) {
      vec3 p = ro + rd * d, n = landNormal(p.xz); float a = landArrival(p.xz), l = n1(vec3(p.xz * 0.10, 2.0)), g = n4(vec3(p.xz * 0.03, 4.0)), spot = 0.0;
      h = 0.17 + 0.10 * max(dot(n, LAND_SUN), 0.0) + 0.10 * (cells(vec3(p.xz * 0.105, 2.0)) - 0.4) - 0.05 * landDamp(p.xz) + 0.08 * smoothstep(0.8, 1.3, length(n.xz) / n.y);
      if (a > 0.0) h = 0.30 + 0.40 * exp(-a / 6.0) + 0.16 * (g - 0.5) + 0.32 * smoothstep(0.66, 0.86, l) * exp(-a / 26.0);
      for (int i = 0; i < 9; i++) { float k = float(i); vec2 q = p.xz - (i < 5 ? vec2(2500.0 + 480.0 * hash1(vec2(k, 1.0)), 2900.0 + 560.0 * hash1(vec2(k, 2.0))) : vec2(3180.0 + 330.0 * hash1(vec2(k, 3.0)), 2760.0 + 420.0 * hash1(vec2(k, 4.0)))); spot = max(spot, exp(-dot(q, q) / 190.0) * (0.85 + 0.15 * sin(uTime * 0.9 + k))); }
      h = mix(h, 1.0, spot); h = mix(h, 0.16, 1.0 - exp(-d / 9000.0));
    }
    h = mix(h, 0.66 + 0.36 * f.r, f.a); h = mix(h, 0.34, 0.12 * s.a) + 0.02 * (hash1(vec3(floor(pixel / 2.0), floor(uTime * 9.0))) - 0.5);
    c = mix(c, heatColour(clamp(h, 0.0, 1.0)), smoothstep(1.0, 1.0 - 2.0 * px, r));
    vec2 q = abs(e); if (max(q.x, q.y) < 0.045 && max(q.x, q.y) > 0.015 && min(q.x, q.y) < 0.0028) c = vec3(0.35, 1.0, 0.55);
  }
  c *= 1.0 - 0.45 * exp(-pow((r - 1.02) / 0.05, 2.0)) * step(1.0, r); c = mix(c, vec3(0.93, 0.95, 0.96), 1.0 - smoothstep(0.010, 0.010 + 2.0 * px, abs(r - 1.0)));
  colour = vec4(c, 1.0);
}
