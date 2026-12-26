// scene: land
// view: above
// J12 What the fire left: black where it burnt hardest, brown crowns where it was milder, green where it never came.
float landArrival(vec2 xz) { // long ago; the fire went round some places, and creeks and lee sides stayed green
  if (max(abs(xz.x - 3200.0), abs(xz.y - 3200.0)) > 3150.0) return -400.0;
  vec4 b = textureLod(uBurn, xz / 6400.0, 0.0); float n = n4(vec3(xz * 0.0075, 2.0)) + 0.10 * (n1(vec3(xz * 0.045, 4.0)) - 0.5);
  return min(104.0 - b.r + 10.0 * (n - 0.5), min((0.60 - n) * 300.0, (0.42 - b.b) * 90.0));
}
float landSpeed(vec2 xz) { return clamp(1.5 * textureLod(uBurn, xz / 6400.0, 2.0).g - 0.22 + 1.5 * (n4(vec3(xz * 0.0052, 6.0)) - 0.5) + 0.35 * (n1(vec3(xz * 0.03, 8.0)) - 0.5), 0.0, 1.0); }
void mainImage(out vec4 colour, in vec2 pixel) {
  gGlow = 0.0; vec3 ro, rd, n; float d; landCamera(pixel, ro, rd); vec3 c = landBase(ro, rd, LAND_SUN, LAND_LIGHT, d);
  if (d < 9000.0) { // brown crowns that the heat killed but the flames never reached
    vec3 p = ro + rd * d; float a = landArrival(p.xz), hard = landSpeed(p.xz), f = landForest(p.xz), crown = cells(vec3(p.xz * 0.105, 2.0));
    vec3 sun = LAND_LIGHT * max(dot(landNormal(p.xz), LAND_SUN), 0.0) * landShadow(p, LAND_SUN) + vec3(0.13, 0.17, 0.25);
    vec3 brown = mix(vec3(0.30, 0.145, 0.050), vec3(0.20, 0.13, 0.055), n1(vec3(p.xz * 0.09, 3.0))) * (0.25 + 1.3 * crown) * sun;
    c = mix(c, landHaze(brown, d, rd, LAND_SUN), 0.9 * smoothstep(0.0, 6.0, a) * (1.0 - smoothstep(0.22, 0.42, hard)) * smoothstep(0.25, 0.5, f));
  }
  for (int i = 0; i < 7; i++) { // last threads of smoke
    float k = float(i), s = hash1(vec2(k, 3.0)); vec2 b = vec2(2350.0 + 1250.0 * hash1(vec2(k, 1.0)), 2550.0 + 1050.0 * hash1(vec2(k, 2.0))); vec3 e = vec3(b.x, landHeight(b), b.y) - ro; float t = length(e.xz) / length(rd.xz); if (t > d + 30.0) continue;
    vec3 v = rd * t - e; float h = v.y, x = dot(v.xz, normalize(vec2(-e.z, e.x))) - 0.22 * h - 22.0 * (n1(vec3(h * 0.016 - uTime * 0.35, k, 1.0)) - 0.5) * h * 0.02, w = 7.0 + 0.13 * h; if (h < 0.0) continue;
    c = mix(c, vec3(0.80, 0.82, 0.86), 0.55 * exp(-x * x / (w * w)) * (1.0 - smoothstep(60.0, 230.0 + 120.0 * s, h)) * (0.4 + n1(vec3(x * 0.07, h * 0.045 - uTime * 0.8, k))) * smoothstep(0.0, 20.0, h));
  }
  colour = vec4(toneMap(c), 1.0);
}
