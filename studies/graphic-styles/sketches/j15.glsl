// scene: land
// view: above
// J15 Green creeks: damp gullies with ferns and dark trees, where the fire gets low, slow, or stops.
float creek(vec2 xz) { // the damp of the land, and side creeks that run down to it
  float n = abs(n4(vec3(xz * 0.0040 + 1.7, 9.0)) - 0.5), m = abs(xz.y - 3330.0 - 110.0 * sin(xz.x * 0.006) - 50.0 * sin(xz.x * 0.017 + 1.0));
  return max(1.0 - smoothstep(35.0, 130.0, m), (1.0 - smoothstep(0.013, 0.055, n)) * (1.0 - smoothstep(430.0, 520.0, landHeight(xz))));
}
float landDamp(vec2 xz) { return creek(xz); }
float landArrival(vec2 xz) {
  if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -400.0;
  float t = loopT(), go = t < 10.5 ? t : 10.5 * (1.0 - smoothstep(10.5, 12.0, t)), w = creek(xz) + 0.35 * (n1(vec3(xz * 0.05, 3.0)) - 0.5);
  float a = 66.0 + go - textureLod(uBurn, xz / 6400.0, 0.0).r + 3.0 * (n1(vec3(xz * 0.022, 1.0)) - 0.5);
  return min(a - 9.0 * w, (0.52 - w) * (3.0 + 40.0 * step(0.5, a) * (0.35 - w) + 0.12 * max(a, 0.0))); // it creeps in at the edge of the damp ground, and stops
}
void mainImage(out vec4 colour, in vec2 pixel) {
  gGlow = 0.35; vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 c = landBase(ro, rd, LAND_SUN, LAND_LIGHT, d);
  if (d < 9000.0) { // ferns and dark wet trees
    vec3 p = ro + rd * d, n = landNormal(p.xz); float w = smoothstep(0.35, 0.8, creek(p.xz)), crown = cells(vec3(p.xz * 0.13, 4.0)), a = landArrival(p.xz);
    vec3 leaf = mix(vec3(0.025, 0.095, 0.030), vec3(0.130, 0.290, 0.055), smoothstep(0.45, 0.75, n1(vec3(p.xz * 0.11, 6.0)))) * (0.3 + 1.4 * crown);
    c = mix(c, landHaze(leaf * (LAND_LIGHT * max(dot(n, LAND_SUN), 0.0) * landShadow(p, LAND_SUN) + vec3(0.18, 0.24, 0.32)), d, rd, LAND_SUN), 0.92 * w * step(a, 0.6) * smoothstep(1.4, 0.8, length(n.xz) / n.y));
    c = mix(c, vec3(0.50, 0.58, 0.66), 0.22 * w * smoothstep(0.48, 0.72, n4(vec3(p.xz * 0.012 - vec2(uTime * 0.05, 0.0), uTime * 0.03)))); // thin mist over the water
  }
  gFlame = 0.75; vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  gPlume = vec3(3150.0, 260.0, 2560.0); f = landSmoke(ro, rd, d, LAND_WIND, 0.62, 32); f *= 0.8; c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(c), 1.0);
}
