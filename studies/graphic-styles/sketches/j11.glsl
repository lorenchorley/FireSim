// scene: kept
// view: rock
// J11 Four kinds of country, side by side: dry woodland, tall wet forest with ferns, low heath, open grass. Each has its own fire.
float gKind = 0.0;
bool treeAt(vec2 cell, out vec2 base, out float height) {
  float h = hash1(cell + 11.3); base = (cell + 0.5 + 0.3 * (vec2(hash1(cell + 3.1), hash1(cell + 7.7)) - 0.5)) * CELL; height = gKind < 0.5 ? 8.5 + 4.0 * hash1(cell + 5.9) : 19.0 + 8.0 * hash1(cell + 5.9);
  return gKind < 1.5 && abs(cell.x) < 60.0 && abs(cell.y) < 60.0 && h < (gKind < 0.5 ? 0.55 : 0.92) && distance(base, vec2(5.5, 6.0)) > 9.0 && (base.y < -5.0 || base.x > 15.0);
}
float plants(vec2 p) { // height of what grows on the ground
  float a = n1(vec3(p * 1.05, 1.0)), b = n1(vec3(p * 3.1, 4.0)), c = noise2(p * 0.22);
  return gKind < 0.5 ? 0.9 * smoothstep(0.62, 0.9, c + 0.25 * a) * (0.5 + 0.6 * b) + 0.10 * b : gKind < 1.5 ? 0.85 * a + 0.35 * b : gKind < 2.5 ? 1.35 * smoothstep(0.2, 0.75, a) * (0.7 + 0.4 * b) : 0.16 * b + 0.10 * a;
}
float ground(vec2 p) {
  float x = p.x, y = x > 50.0 ? 13.5 + 8.0 * (1.0 - exp(-(x - 50.0) / 30.0)) : 0.27 * x;
  return y + 2.6 * (noise2(p * 0.055) - 0.5) + 0.35 * (noise2(p * 0.4) - 0.5) + plants(p) * smoothstep(-0.6, 1.4, x - frontX(p.y));
}
float flameHeight(float z) {
  float n = noise2(vec2(z * 0.33, uTime * 0.9)), f = noise2(vec2(z * 1.3, uTime * 2.6));
  return (gKind < 0.5 ? 1.6 + 2.6 * n + 1.0 * f : gKind < 1.5 ? 8.0 + 7.0 * n + 2.0 * f : gKind < 2.5 ? 4.5 + 4.0 * n + 1.5 * f : 0.7 + 1.0 * n + 0.6 * f) * frontMask(z);
}
vec3 keptShadeGround(vec3 p, float d) {
  vec3 n = groundNormal(p.xz); float g = plants(p.xz), a = n1(p * 2.1), b = n1(vec3(p.x * 14.0 + 3.0 * p.z, p.y * 4.0, p.z * 6.0)), t = burnt(p.xz) + 1.6 * (a - 0.5), far = noise2(p.xz * 0.3); vec3 low, top;
  if (gKind < 0.5) { low = vec3(0.24, 0.17, 0.09); top = g > 0.35 ? vec3(0.20, 0.23, 0.10) : vec3(0.46, 0.37, 0.18); }
  else if (gKind < 1.5) { low = vec3(0.018, 0.045, 0.014); top = mix(vec3(0.10, 0.27, 0.05), vec3(0.17, 0.33, 0.07), far); }
  else if (gKind < 2.5) { low = vec3(0.05, 0.06, 0.03); top = mix(vec3(0.19, 0.24, 0.11), vec3(0.30, 0.25, 0.14), smoothstep(0.4, 0.7, far)); if (n1(p * 7.0) > 0.86) top = vec3(0.75, 0.50, 0.62); }
  else { low = vec3(0.40, 0.29, 0.11); top = mix(vec3(0.72, 0.57, 0.27), vec3(0.58, 0.50, 0.24), far); }
  float leaf = 0.55 * cells(p * vec3(2.6, 2.0, 2.6)) + 0.45 * cells(p.zyx * vec3(6.5, 5.0, 6.5)), bush = gKind < 0.5 ? smoothstep(0.2, 0.4, g) : gKind < 2.5 ? 1.0 : 0.0;
  n = normalize(n * mix(vec3(1.0), vec3(0.55, 1.0, 0.55), bush) + bush * 1.3 * (vec3(n2(p * 5.0), n1(p * 8.0)) - 0.5));
  vec3 col = mix(low, top, smoothstep(0.05, gKind < 0.5 ? 0.12 : gKind > 2.5 ? 0.22 : 0.95, g)) * mix(0.55 + 0.9 * b, 0.10 + 1.9 * leaf, bush);
  col = mix(col, mix(vec3(0.022), vec3(0.16), smoothstep(0.55, 0.8, a) * b), smoothstep(0.0, 1.8, t));
  vec3 c = col * (sunLight() * max(dot(n, sunDir()) * 0.8 + 0.2, 0.0) * treeShadow(p + vec3(0, 0.1, 0)) + skyLight() * (0.5 + 0.5 * n.y) + 3.0 * keptLight(p, n));
  return c + vec3(3.0, 0.55, 0.05) * smoothstep(0.55, 0.8, b) * smoothstep(0.5, 2.0, t) * exp(-max(t, 0.0) / 9.0);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  float w = uRes.x * 0.25, k = floor(pixel.x / w), x = pixel.x - (k + 0.5) * w; gKind = k; if (k > 0.5 && k < 1.5) gTreeLean = vec2(0.01, 0.0);
  vec2 q = vec2(uRes.x * 0.17 + x * 1.9, uRes.y * 0.56 + (pixel.y - uRes.y * 0.5) * 1.9); vec3 ro, rd, n; float d; camera(q, ro, rd); ro.y += 1.6;
  float t = keptTrace(ro, rd); d = t > 0.0 ? t : 1000.0; vec4 h = keptTrees(ro, rd, min(d, 200.0), n); vec3 c;
  if (h.x > 0.0) { d = h.x; c = keptShadeTree(ro + rd * d, h, n) * (k > 0.5 ? h.y > 0.5 ? vec3(0.45, 0.85, 0.45) : vec3(1.1, 1.05, 1.0) : vec3(1.0)); c = haze(c, d, rd); }
  else c = t > 0.0 ? haze(keptShadeGround(ro + rd * t, t), t, rd) : farHills(rd, keptSky(rd));
  vec4 f = keptFire(ro, rd, d, 44), s = keptSmoke(ro, rd, d, 22); c = c * (1.0 - f.a) + f.rgb;
  float lum = dot(s.rgb, vec3(0.33)); s = k < 0.5 ? s * 0.30 : k < 1.5 ? vec4(mix(s.rgb, vec3(1.25, 1.15, 1.02) * lum, 0.75) * 1.5 + 0.10 * s.a, s.a) * 0.45 : k < 2.5 ? vec4(s.rgb * vec3(0.60, 0.50, 0.44), s.a) * 0.50 : s * 0.15;
  c = c * (1.0 - s.a) + s.rgb; c = toneMap(c);
  float edge = (0.5 * w - abs(x)) * 360.0 / uRes.y; colour = vec4(mix(vec3(0.95, 0.94, 0.90), c, k < 0.5 && x < 0.0 || k > 2.5 && x > 0.0 ? 1.0 : smoothstep(0.8, 1.8, edge)), 1.0);
}
