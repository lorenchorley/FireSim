// scene: kept
// view: near
// J14 New green, some weeks later: bright shoots on black trunks and the first grass in the ash.
vec3 shoot(float r) { return r < 0.72 ? mix(vec3(0.075, 0.150, 0.028), vec3(0.185, 0.270, 0.055), r * 1.4) : mix(vec3(0.26, 0.16, 0.05), vec3(0.32, 0.09, 0.045), (r - 0.72) * 3.5); } // young leaves are lime, some red
void keptClump(vec3 o, vec3 rd, vec4 c, float leaf, inout float best, inout vec3 n) { // ragged, with holes: young leaves on short twigs
  vec3 s = vec3(1.0, 0.85, 1.0) / c.w, q = (o - c.xyz) * s, d = rd * s; float A = dot(d, d), B = dot(q, d), e = dot(q, q) - B * B / A; if (e > 1.2) return;
  float f = clamp(4.2 / c.w, 2.5, 13.0);
  for (int i = 0; i < 3; i++) { // near side, middle, far side of the tuft
    float t = (-B + (float(i) - 1.0) * 0.8 * sqrt((1.2 - e) * A)) / A; vec3 p = o + rd * t; float r = 0.6 * n1(p * vec3(f, 0.6 * f, f)) + 0.4 * n1(p * f * 2.3);
    if (t > 0.0 && t < best && r > 0.50 + 0.26 * e) { best = t; n = normalize(q + d * t) + 1.6 * (vec3(n2(p * f), r) - 0.5); return; }
  }
}
float tufts(vec2 p) { return smoothstep(0.50, 0.72, 0.62 * n1(vec3(p * 0.75, 3.0)) + 0.38 * n1(vec3(p * 2.3, 6.0))); }
void mainImage(out vec4 colour, in vec2 pixel) {
  gFront = 60.0; gGlow = 0.0; gAsh = 0.30; gLeaf = 0.95; gSun = normalize(vec3(-0.62, 0.50, 0.60)); gSunTint = vec3(0.92, 1.0, 1.10);
  vec3 ro, rd, n, m, c; float d; camera(pixel, ro, rd); float t = keptTrace(ro, rd), leaf = 0.0; d = t > 0.0 ? t : 1000.0; vec4 hit = keptTrees(ro, rd, min(d, 230.0), n);
  if (hit.x > 0.0) d = hit.x; bool own = false;
  for (int i = 0; i < 4; i++) { // trunks close by, with sleeves of new leaves
    vec2 b = i == 0 ? vec2(-8.6, -4.4) : i == 1 ? vec2(-3.6, -3.4) : i == 2 ? vec2(-4.8, -11.0) : vec2(1.8, -5.6); float k = float(i), H = i == 1 ? 9.5 : 8.0, best = d; m = n; vec2 o2 = ro.xz - b; float A = dot(rd.xz, rd.xz), B = dot(o2, rd.xz); if (B * B - A * (dot(o2, o2) - 6.0) < 0.0) continue;
    vec3 o = ro - vec3(b.x, ground(b) - 0.2, b.y), f = vec3(0.15, 0.52 * H, 0.05), top = vec3(0.6, H, -0.2), a1 = vec3(-1.3, 0.84 * H, 0.5), a2 = vec3(1.5, 0.80 * H, 0.6);
    keptBranch(o, rd, vec3(0), f, 0.20, best, m); keptBranch(o, rd, f, top, 0.12, best, m); keptBranch(o, rd, f, a1, 0.075, best, m); keptBranch(o, rd, f, a2, 0.07, best, m); float wood = best;
    for (int j = 0; j < 11; j++) { float g = float(j), u = hash1(vec2(g, k)); vec3 e = j < 5 ? mix(vec3(0), f, 0.24 + 0.18 * g + 0.10 * u) : j < 8 ? mix(f, top, 0.30 + 0.34 * (g - 5.0)) : mix(f, j == 8 ? a1 : a2, j == 9 ? 0.6 : 0.98); keptClump(o, rd, vec4(e + 0.34 * (vec3(u, 0.0, hash1(vec2(k, g))) - 0.5), 0.26 + 0.30 * u), 1.0, best, m); }
    if (best < d) { d = best; n = normalize(m + 1e-4); leaf = best < wood - 0.001 ? 1.0 : 0.0; own = true; }
  }
  vec3 p = ro + rd * d;
  if (own || hit.x > 0.0) {
    if (!own) leaf = step(0.5, hit.y); float r = n1(p * (own ? 6.0 : 2.0)), bark = n1(p * vec3(9.0, 2.5, 9.0)); if (!own && leaf < 0.5 && n1(p * 1.6) > 0.60) leaf = 1.0;
    vec3 col = leaf > 0.5 ? shoot(r) * (0.25 + 1.5 * cells(p * vec3(7.0, 4.0, 7.0))) : vec3(0.040, 0.036, 0.034) * (0.4 + 1.2 * bark); float s = clamp(dot(n, sunDir()) * 0.75 + 0.25, 0.0, 1.0);
    c = haze(col * (sunLight() * s + skyLight() * (0.6 + 0.4 * n.y)) + leaf * col * sunLight() * 0.35 * pow(max(dot(rd, sunDir()), 0.0), 2.0), d, rd);
  } else if (t > 0.0) {
    float g = tufts(p.xz), b = n1(vec3(p.x * 21.0, 1.0, p.z * 11.0)); c = keptShadeGround(p, t) * vec3(1.25, 1.15, 1.05);
    vec3 nn = groundNormal(p.xz); c = mix(c, shoot(0.6 * b) * (0.30 + 0.8 * b) * (sunLight() * max(dot(nn, sunDir()), 0.0) * treeShadow(p) + skyLight()), 0.62 * g * smoothstep(0.80, 0.90, nn.y)); c = haze(c, t, rd);
    if (t < 26.0) { // single blades close by
      const float GH = 0.42; float len = GH / max(-rd.y, 0.05), a = max(t - len, 0.3), dt = (t - a) / 28.0, u = a + dt * keptJitter();
      for (int i = 0; i < 28; i++) {
        vec3 q = ro + rd * u; float y = (q.y - ground(q.xz)) / GH, tf = tufts(q.xz);
        if (y > 0.0 && y < 1.0 && tf > 0.15) {
          vec2 s = mat2(0.82, 0.57, -0.57, 0.82) * (q.xz - vec2(0.10, 0.05) * y * y * (1.0 + sin(uTime * 1.6 + q.x + q.z))) * 21.0, id = floor(s); float h = hash1(id + 0.5), top = tf * (0.35 + 0.65 * h);
          if (y < top && length(fract(s) - 0.5 - 0.4 * (vec2(h, hash1(id + 6.0)) - 0.5)) < 0.36 * (1.0 - 0.8 * y / top)) { c = haze(shoot(0.65 * hash1(id + 3.0)) * (0.35 + 0.9 * y / top) * (sunLight() * 0.55 + skyLight()), u, rd); d = u; break; }
        }
        u += dt;
      }
    }
  } else c = farHills(rd, keptSky(rd));
  vec2 e = (2.0 * pixel - uRes) / uRes.y; colour = vec4(toneMap(c * 0.95 * (1.0 - 0.18 * dot(e * vec2(0.5, 0.75), e * vec2(0.5, 0.75)))), 1.0);
}
