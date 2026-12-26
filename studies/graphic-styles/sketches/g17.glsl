// view: rock
// G17 Real ground and rock: layers, cracks and lichen in the cliff, single blades of dry grass, stones in the soil.
// A finished version would use photos of real cliffs; here everything is computed.
float ledge(float y, float z) { // how far the rock stands out at a height: hard and soft layers
  float s = y * 2.6 + 0.8 * noise2(vec2(z * 0.35, 2.0)), k = floor(s), f = s - k;
  return mix(hash1(vec2(k, 3.0)), hash1(vec2(k + 1.0, 3.0)), smoothstep(0.80, 1.0, f)) + 0.10 * f;
}
float crack(vec3 p) { float a = abs(noise(vec3(p.z * 1.1 + 0.5 * p.x, p.y * 0.28, 4.0)) - 0.5); return 1.0 - smoothstep(0.0, 0.035, a); }
float rough(vec3 p) { return fbm(p * vec3(2.2, 3.4, 2.2), 4); }
float nearRock(vec2 p) { float e = p.x - rockEdge(p.y); return smoothstep(-2.0, -0.3, e) * (1.0 - smoothstep(1.4, 3.0, e)); }
float real(vec3 p) { // height above the detailed surface
  float k = nearRock(p.xz), push = k * (0.75 * ledge(p.y, p.z) + 0.55 * rough(p) - 0.55 - 0.35 * crack(p));
  float h = ground(vec2(p.x + push, p.z));
  vec2 c = floor(p.xz / 1.3), o = (c + 0.25 + 0.5 * vec2(hash1(c), hash1(c + 9.0))) * 1.3; float s = hash1(c + 4.0); // loose stones
  if (s > 0.62) { float r = 0.10 + 0.34 * (s - 0.62) * 2.6 * (0.4 + k + smoothstep(10.0, 13.0, p.x)); vec2 d = (p.xz - o) * vec2(1.0, 0.8 + s * 0.4); h += max(0.0, r * r * 1.1 - dot(d, d)) / r * (0.75 + 0.5 * noise(p * 5.0)); }
  return p.y - h;
}
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float depth; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, depth);
  vec4 tree = traceTrees(ro, rd, min(depth + 0.1, 230.0));
  float far = tree.x > 0.0 ? tree.x : 1e9;
  // Look for the detailed surface along the ray, near the camera only
  float t = 0.4, hit = -1.0, last = 0.4, top = -1.0;
  for (int i = 0; i < 64; i++) {
    vec3 p = ro + rd * t; float h = real(p);
    if (h < 0.0015 * t) { for (int k = 0; k < 4; k++) { float m = 0.5 * (last + t); if (real(ro + rd * m) < 0.0015 * m) t = m; else last = m; } hit = t; break; }
    last = t; t += max(0.42 * h, 0.006 * t); if (t > 60.0 || p.y > 26.0) break;
  }
  if (hit > 0.0 && hit < far) {
    vec3 p = ro + rd * hit; float e = 0.004 + 0.0025 * hit;
    vec3 n = normalize(vec3(real(p + vec3(e,0,0)) - real(p - vec3(e,0,0)), real(p + vec3(0,e,0)) - real(p - vec3(0,e,0)), real(p + vec3(0,0,e)) - real(p - vec3(0,0,e))));
    float k = nearRock(p.xz), a = noise(p * 9.0), b = noise(p * 31.0), big = fbm(p * 0.8, 3), occ = clamp(0.35 + 0.65 * real(p + n * 0.35) / 0.35, 0.12, 1.0);
    float shade = 1.0, s = 0.12; for (int i = 0; i < 12; i++) { float h = real(p + n * 0.03 + sunDir() * s); shade = min(shade, 0.5 + 7.0 * h / s); s += clamp(h, 0.06, 0.5); if (shade < 0.0) break; }
    shade = clamp(shade, 0.0, 1.0) * treeShadow(p + n * 0.1);
    vec3 rock = mix(vec3(0.50, 0.31, 0.19), vec3(0.36, 0.30, 0.26), smoothstep(0.35, 0.65, big));             // sandstone, warm and grey
    rock = mix(rock, vec3(0.56, 0.43, 0.29), 0.6 * smoothstep(0.55, 0.9, hash1(vec2(floor(p.y * 2.6 + 0.8 * noise2(vec2(p.z * 0.35, 2.0))), 3.0))));
    rock *= 0.55 + 0.5 * a + 0.35 * b; rock *= 1.0 - 0.55 * crack(p); rock = mix(rock, vec3(0.10, 0.085, 0.075), 0.65 * smoothstep(0.6, 0.8, noise(vec3(p.z * 1.6, p.y * 0.25, 2.0))));
    rock = mix(rock, vec3(0.44, 0.45, 0.33), 0.75 * smoothstep(0.66, 0.74, noise(p * 3.3 + 7.0)) * step(0.35, a));  // lichen
    vec3 soil = mix(vec3(0.29, 0.19, 0.11), vec3(0.42, 0.31, 0.18), a) * (0.55 + 0.7 * b);
    float isRock = clamp(k * smoothstep(0.86, 0.66, n.y) + smoothstep(0.93, 0.80, n.y), 0.0, 1.0); vec3 col = mix(soil, rock, isRock);
    float burn = smoothstep(0.0, 1.5, burnt(p.xz)); col = mix(col, vec3(0.03), burn * (1.0 - 0.5 * isRock));
    c = haze(col * (sunLight() * max(dot(n, sunDir()), 0.0) * shade + (skyLight() * (0.55 + 0.45 * n.y) + vec3(0.20, 0.12, 0.06)) * occ), hit, rd); depth = hit;
    // Grass: walk down through the layer of blades above this point
    float GH = 0.42, step_ = GH / max(-rd.y, 0.05) / 28.0; float g0 = max(hit - 28.0 * step_, 0.5); step_ = (hit - g0) / 28.0;
    if (hit < 34.0) for (int i = 0; i < 28; i++) {
      float u = g0 + step_ * (float(i) + hash1(pixel)); vec3 q = ro + rd * u; float h = q.y - ground(q.xz); if (h > GH || h < 0.0) continue;
      float y = h / GH, tuft = smoothstep(0.30, 0.62, noise2(q.xz * 0.9)) * (0.55 + 0.6 * noise2(q.xz * 3.0)) * (1.0 - 0.9 * nearRock(q.xz - vec2(0.3, 0.0)));
      vec2 w = q.xz - vec2(0.16 + 0.05 * sin(uTime * 2.2 + q.x * 0.9 + q.z * 0.5), 0.03) * y * y - 0.05 * y * vec2(sin(q.z * 37.0), sin(q.x * 41.0));
      vec2 s2 = w * 26.0 / (1.0 + 0.05 * u), i2 = floor(s2); float r = hash1(i2 + 0.5); if (burnt(q.xz) > -0.4) continue;
      float hb = tuft * (0.35 + 0.75 * r), rad = 0.42 * (1.0 - y / max(hb, 0.01)); if (y > hb || length(fract(s2) - 0.5) > rad + 0.12) continue;
      vec3 blade = mix(vec3(0.50, 0.38, 0.17), vec3(0.64, 0.53, 0.28), hash1(i2 + 3.0)); if (hash1(i2 + 8.0) > 0.8) blade = vec3(0.27, 0.29, 0.12);
      float back = pow(max(dot(rd, sunDir()), 0.0), 3.0);
      c = haze(blade * (0.25 + 0.85 * y / max(hb, 0.05)) * (sunLight() * (0.42 + 0.7 * back) * (0.25 + 0.75 * treeShadow(q)) + skyLight() * 0.8), u, rd); depth = u; break;
    }
  }
  c = todayFire(c, ro, rd, depth); c = todaySmoke(c, ro, rd, depth); c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
