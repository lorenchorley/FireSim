// scene: land
// view: far
// J6 Copper light: the smoke of a fire far upwind stands between the sun and the land. The day turns copper, shadows are soft, the sun is small and red.

// The sky is a slow sheet of smoke: these three functions take the place of the ones in land.glsl.
vec3 landSky(vec3 rd, vec3 sun) {
  float y = max(rd.y, 0.0), s = max(dot(rd, sun), 0.0); vec2 q = rd.xz / (y + 0.16);
  float n = n4(vec3(q * vec2(0.42, 0.75) + vec2(0.0833 * uTime, 0.0), 1.5)), m = n4(vec3(q * vec2(1.1, 2.1) + vec2(0.1667 * uTime, 0.0), 4.5)), band = smoothstep(0.34, 0.68, 0.7 * n + 0.3 * m);
  vec3 c = mix(vec3(0.66, 0.235, 0.058), vec3(0.235, 0.078, 0.026), 1.0 - exp(-3.2 * y)) * mix(1.0, mix(0.52, 1.18, band), smoothstep(0.0, 0.16, y));
  c += vec3(1.0, 0.33, 0.06) * (0.20 * pow(s, 8.0) + 0.28 * pow(s, 90.0)) * mix(0.75, 1.15, band);
  return mix(c, vec3(1.9, 0.085, 0.012), smoothstep(0.99958, 0.99972, s) * mix(0.80, 1.0, band));
}
vec3 landHaze(vec3 c, float d, vec3 rd, vec3 sun) {
  float s = max(dot(normalize(rd.xz), normalize(sun.xz)), 0.0); return mix(c, vec3(0.60, 0.215, 0.055) * (0.72 + 0.34 * pow(s, 4.0)), 1.0 - exp(-d / 5200.0));
}
vec3 landLit(vec3 col, vec3 p, vec3 n, vec3 sun, vec3 sunColour) {
  float g = dot(col, vec3(0.35, 0.5, 0.15)), drift = mix(0.55, 1.25, smoothstep(0.36, 0.64, n4(vec3(p.xz * 0.0011 + vec2(0.0833 * uTime, 0.0), 6.5))));   // soft patches of thicker and thinner smoke
  return mix(vec3(g), col, 0.55) * (sunColour * max(0.30 + 0.70 * dot(n, sun), 0.0) * mix(0.35, 1.0, landShadow(p + 4.0 * n, sun)) * drift + vec3(0.42, 0.165, 0.062) * (0.45 + 0.55 * n.y));
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; landCamera(pixel, ro, rd); vec3 sun = normalize(vec3(-0.75, 0.225, -0.67));
  vec3 c = landBase(ro, rd, sun, vec3(2.0, 0.66, 0.17), d);
  vec4 f = landFire(ro, rd, d); c = c * (1.0 - f.a) + f.rgb;
  f = landSmoke(ro, rd, d, LAND_WIND, 1.0, 36); float g = dot(f.rgb, vec3(0.3, 0.5, 0.2)); c = c * (1.0 - f.a) + mix(vec3(0.30, 0.108, 0.038) * f.a, g * vec3(0.62, 0.225, 0.075), 0.62);
  vec2 v = (2.0 * pixel - uRes) / uRes.y; colour = vec4(toneMap(c * (1.0 - 0.10 * dot(v, v) * 0.5)), 1.0);
}
