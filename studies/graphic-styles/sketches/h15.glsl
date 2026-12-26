// view: rock
// still: 6.5
// H15 Leaves that dry before the fire: the heat turns leaves and grass from green to brown, with thin steam, before the flames come.
float dried(vec2 p) { // 0 green, 1 brown: the brown line runs ahead of the front
  float t = loopT(), go = smoothstep(0.0, 9.5, t) * (1.0 - smoothstep(10.3, 12.0, t)), far = p.x - frontX(p.y);
  return smoothstep(2.6, -2.6, far - 2.5 - 8.5 * go + 3.4 * (noise2(p * 0.45) - 0.5));
}
vec2 spot(float i) { return i < 0.5 ? vec2(5.6, -5.0) : i < 1.5 ? vec2(9.0, -9.5) : i < 2.5 ? vec2(8.0, -2.6) : vec2(11.4, -4.6); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd, n; float depth; camera(pixel, ro, rd);
  float t = keptTrace(ro, rd); depth = t > 0.0 ? t : 1000.0; vec3 c; vec4 hit = keptTrees(ro, rd, min(depth, 230.0), n);
  const vec3 GREEN = vec3(0.42, 0.60, 0.40), BROWN = vec3(1.12, 0.74, 0.44);
  if (hit.x > 0.0) {
    depth = hit.x; vec3 p = ro + rd * hit.x; vec2 base; float H; treeAt(treeCell(hit.z), base, H);
    c = keptShadeTree(p, hit, n) * (hit.y > 0.5 && burnt(base) < 0.0 ? mix(vec3(0.8, 1.1, 0.7), vec3(1.7, 0.95, 0.5), dried(p.xz)) : vec3(1.0)); c = haze(c, hit.x, rd);
  } else if (t > 0.0) {
    vec3 p = ro + rd * t; float b = burnt(p.xz), blade = n1(vec3(p.x * 16.0 + 2.0 * p.z, 1.0, p.z * 5.0));
    c = keptShadeGround(p, t) * (b < 0.0 && groundNormal(p.xz).y > 0.85 ? mix(GREEN, BROWN, dried(p.xz + 0.5 * blade)) * (0.75 + 0.5 * blade) : vec3(1.0)); c = haze(c, t, rd);
  } else c = farHills(rd, keptSky(rd));
  for (int i = 0; i < 4; i++) { // two young trees and two shrubs in the way of the fire
    float k = float(i), H = i < 2 ? 6.8 - k : 2.3, g = i < 2 ? 0.0 : 0.30; vec2 b = spot(k), q = ro.xz - b; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz); if (B * B - A * (dot(q, q) - 9.0) < 0.0) continue;
    vec3 o = ro - vec3(b.x, ground(b) - 0.1, b.y); float best = depth, y = 0.5 - g, s = 0.10 * sin(uTime * 1.6 + k * 2.0); vec3 m = vec3(0, 1, 0), top = vec3(0.25 + s, H * (0.84 - g), 0.1), f = vec3(0.05, H * y * 0.75, 0.0);
    keptBranch(o, rd, vec3(0), f, H * 0.013 + 0.02, best, m); keptBranch(o, rd, f, top, H * 0.009 + 0.01, best, m);
    vec3 e1 = vec3(0.17 * H + s, H * (y + 0.12), 0.08 * H), e2 = vec3(-0.15 * H + s, H * (y + 0.18), 0.05 * H), e3 = vec3(0.02 * H + s, H * (y + 0.14), -0.17 * H);
    keptBranch(o, rd, f, e1, 0.03, best, m); keptBranch(o, rd, f, e2, 0.03, best, m); float wood = best, R = H * (i < 2 ? 0.15 : 0.22);
    keptClump(o, rd, vec4(top, R), 1.0, best, m); keptClump(o, rd, vec4(e1, R), 1.0, best, m); keptClump(o, rd, vec4(e2, R), 1.0, best, m); keptClump(o, rd, vec4(e3, R), 1.0, best, m);
    if (best >= depth) continue;
    vec3 p = ro + rd * best; m = normalize(m); float leaf = step(best, wood - 0.001), l = n1(p * 9.0), d = dried(p.xz - vec2(0.9 * (p.y - ground(b)) / H, 0.0) + 1.6 * (n1(p * 2.0) - 0.5));
    vec3 col = leaf > 0.5 ? mix(vec3(0.115, 0.215, 0.055), mix(vec3(0.33, 0.20, 0.045), vec3(0.27, 0.115, 0.035), l), d) * (0.55 + 0.9 * l) : vec3(0.36, 0.28, 0.21) * (0.6 + 0.6 * l);
    c = col * (sunLight() * clamp(dot(m, sunDir()) * 0.75 + 0.25, 0.0, 1.0) + skyLight() * (0.6 + 0.4 * m.y) + 3.0 * keptLight(p, m)); depth = best;
  }
  vec4 f = keptFire(ro, rd, depth, 40); c = c * (1.0 - f.a) + f.rgb;
  for (int i = 0; i < 16; i++) { // steam leaves the plants where they dry now
    float k = float(i), life = fract(hash1(vec2(k, 3.0)) + uTime / 4.0), r = hash1(vec2(k, 5.0)); vec2 b = i < 10 ? spot(mod(k, 4.0)) + 1.6 * (vec2(r, hash1(vec2(k, 6.0))) - 0.5) : vec2(3.0 + 8.0 * r, -12.0 + 14.0 * hash1(vec2(k, 7.0)));
    float now = dried(b); now = smoothstep(0.02, 0.35, now) * (1.0 - smoothstep(0.75, 1.0, now)) + 0.25 * now * (1.0 - now);
    vec3 o = vec3(b.x + 2.6 * life, ground(b) + (i < 10 ? (mod(k, 4.0) < 1.5 ? 3.6 : 1.2) : 0.3) + 3.2 * life, b.y); float R = 0.5 + 1.5 * life, tc = dot(o - ro, rd); if (tc < 0.5 || tc > depth + R) continue;
    vec3 v = ro + rd * tc - o; float q = length(v) / R; if (q > 1.0) continue;
    c = mix(c, vec3(1.0, 0.96, 0.90), 0.62 * now * smoothstep(1.0, 0.1, q + 1.1 * (n4(v * 1.6 + vec3(k, -uTime * 0.5, r)) - 0.45)) * smoothstep(0.0, 0.2, life) * (1.0 - life));
  }
  f = keptSmoke(ro, rd, depth, 22); c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
