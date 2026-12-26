// view: rock
// still: 3
// H18 Wind in grass and trees: gusts run up the slope as waves in the grass, crowns bend, leaves and dust fly. Nothing is drawn on top.
float gust(vec2 p) { return smoothstep(0.38, 0.64, noise2(vec2((p.x - 7.5 * uTime) * 0.13 + 0.3 * sin(p.y * 0.16), p.y * 0.075)) * 0.75 + 0.25 * noise2(vec2((p.x - 8.5 * uTime) * 0.42, p.y * 0.21))); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd, n; float depth; camera(pixel, ro, rd);
  gTreeLean = vec2(0.07 + 0.20 * gust(vec2(9.0, -14.0)), 0.02); gSway = 0.022;
  float t = keptTrace(ro, rd); depth = t > 0.0 ? t : 1000.0; vec3 c; vec4 hit = keptTrees(ro, rd, min(depth, 230.0), n);
  if (hit.x > 0.0) { depth = hit.x; c = haze(keptShadeTree(ro + rd * depth, hit, n), depth, rd); }
  else if (t > 0.0) {
    vec3 p = ro + rd * t; float w = gust(p.xz), grass = smoothstep(0.80, 0.90, groundNormal(p.xz).y) * step(burnt(p.xz), 0.0);
    c = keptShadeGround(p, t); c = mix(c, c * mix(vec3(0.55, 0.60, 0.56), vec3(1.60, 1.46, 1.20), w), grass); // bent stalks show their pale side
    if (t < 45.0 && grass > 0.5) { // single stalks close by: walk down through their layer
      const float GH = 0.62; float len = GH / max(-rd.y, 0.05), a = max(t - len, 0.4), dt = (t - a) / 30.0, u = a + dt * keptJitter();
      for (int i = 0; i < 30; i++) {
        vec3 q = ro + rd * u; float y = (q.y - ground(q.xz)) / GH, g = gust(q.xz);
        if (y > 0.0 && y < 1.0) {
          vec2 s = q.xz - vec2(0.10 + 0.52 * g + 0.05 * sin(uTime * 5.0 + q.x * 2.0 + q.z * 3.0), 0.05) * y * y; s = mat2(0.82, 0.57, -0.57, 0.82) * s; s *= 20.0 / (1.0 + 0.06 * u); vec2 id = floor(s); float r = hash1(id + 0.5), top = (0.45 + 0.6 * r) * (1.0 - 0.35 * g) * (0.55 + 0.6 * noise2(q.xz * 0.9));
          if (y < top && length(fract(s) - 0.5 - 0.42 * (vec2(r, hash1(id + 6.0)) - 0.5)) < 0.42 * (1.0 - 0.75 * y / top) + 0.05) {
            vec3 stalk = mix(vec3(0.47, 0.36, 0.17), vec3(0.62, 0.52, 0.28), hash1(id + 3.0)); if (r > 0.82) stalk = vec3(0.27, 0.30, 0.12);
            c = haze(stalk * (0.22 + 0.85 * y / top) * mix(0.58, 1.60, g) * (sunLight() * 0.50 + skyLight() * 0.8), u, rd); depth = u; break;
          }
        }
        u += dt;
      }
    }
  } else c = farHills(rd, keptSky(rd));
  vec4 f = keptFire(ro, rd, depth, 36); c = c * (1.0 - f.a) + f.rgb; f = keptSmoke(ro, rd, depth, 22); c = c * (1.0 - f.a) + f.rgb;
  for (int i = 0; i < 14; i++) { // dust that a gust lifts from the ground
    float k = float(i), r = hash1(vec2(k, 21.0)), life = fract(r + uTime / 3.2); vec2 b = vec2(2.0 + 9.0 * hash1(vec2(k, 22.0)) + 11.0 * life, -20.0 + 22.0 * hash1(vec2(k, 23.0))); float R = 0.6 + 1.9 * life; vec3 o = vec3(b.x, ground(b) + 0.5 * R, b.y); float tc = dot(o - ro, rd); if (tc < 1.0 || tc > depth + R) continue;
    vec3 v = (ro + rd * tc - o) * vec3(0.45, 1.3, 0.8) / R; float q = dot(v, v); if (q > 1.0) continue;
    c = mix(c, vec3(1.0, 0.80, 0.56), 0.50 * gust(b) * (1.0 - q) * smoothstep(0.25, 0.7, n4(v * 1.8 + vec3(r * 9.0 - uTime * 0.7, 0.0, k))) * sin(PI * life));
  }
  for (int i = 0; i < 40; i++) { // leaves that turn over in the wind
    float k = float(i), r = hash1(vec2(k, 41.0)), life = fract(r + uTime / (2.2 + 1.6 * r)), z = -16.0 + 21.0 * hash1(vec2(k, 42.0)), x = -1.0 + 7.0 * hash1(vec2(k, 43.0)) + 17.0 * life;
    vec3 o = vec3(x, ground(vec2(x, z)) + 0.3 + (0.8 + 4.0 * r) * abs(sin(life * 5.0 + r * 9.0)), z + 0.6 * sin(uTime * 2.0 + k)); float tc = dot(o - ro, rd); if (tc < 0.8 || tc > depth) continue;
    vec3 v = ro + rd * tc - o; float an = uTime * (3.0 + 4.0 * r) + k, s = max(0.07 + 0.05 * r, 1.1 * tc / uRes.y); vec2 q = mat2(cos(an), -sin(an), sin(an), cos(an)) * vec2(dot(v.xz, vec2(0.9, 0.42)), v.y);
    c = mix(c, r < 0.5 ? vec3(0.42, 0.19, 0.06) : r < 0.75 ? vec3(0.62, 0.45, 0.20) : vec3(0.20, 0.22, 0.07), (1.0 - smoothstep(0.7, 1.1, length(q / vec2(s, s * (0.32 + 0.22 * sin(an * 1.7)))))) * smoothstep(0.0, 0.08, life) * (1.0 - smoothstep(0.92, 1.0, life)));
  }
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
