// view: near
// H20 Heat camera: brighter is hotter. White hot front, warm ground behind it, embers and hidden hot spots seen through the smoke.
float hidden(vec2 p) { // places that still burn under the ash
  float s = 0.0; for (int i = 0; i < 6; i++) { float k = float(i); vec2 q = p - vec2(-11.5 + 7.5 * hash1(vec2(k, 51.0)), -9.0 + 11.5 * hash1(vec2(k, 52.0))); s = max(s, exp(-dot(q, q) / (0.05 + 0.35 * hash1(vec2(k, 53.0)))) * (0.80 + 0.20 * sin(uTime * 0.8 + 2.0 * k))); } return s;
}
void mainImage(out vec4 colour, in vec2 pixel) {
  float block = max(1.0, floor(uRes.y / 200.0 + 0.5)); vec2 px = (floor(pixel / block) + 0.5) * block; // such cameras have few pixels
  vec3 ro, rd, n; float depth; camera(px, ro, rd); float t = keptTrace(ro, rd), h; depth = t > 0.0 ? t : 1000.0;
  vec4 hit = keptTrees(ro, rd, min(depth, 230.0), n);
  if (hit.x > 0.0) {
    depth = hit.x; vec3 p = ro + rd * depth; vec2 base; float H; treeAt(treeCell(hit.z), base, H); float b = burnt(base);
    h = 0.20 + 0.07 * max(dot(n, sunDir()), 0.0) + 1.2 * keptLight(p, n).r + (b > 0.0 ? (0.40 * exp(-b / 30.0) * (1.0 - 0.5 * hit.w) + 0.35 * smoothstep(0.6, 0.85, n1(p * vec3(3.0, 1.5, 3.0))) * (1.0 - hit.y)) : 0.0);
  } else if (t > 0.0) {
    vec3 p = ro + rd * t; n = groundNormal(p.xz); float b = burnt(p.xz) + 1.5 * (n1(p * 2.0) - 0.5), a = n1(p * 1.3), f = n4(p * vec3(2.2, 0.6, 1.6));
    h = 0.25 + 0.10 * max(dot(n, sunDir()), 0.0) * treeShadow(p) + 0.09 * (f - 0.5) + 0.9 * keptLight(p, n).r * step(b, 0.0);
    if (b > 0.0) h = 0.30 + 0.50 * exp(-b / 11.0) * (0.55 + 0.9 * f) + 0.10 * a + 0.55 * hidden(p.xz) + 0.16 * (1.0 - smoothstep(0.0, 0.30, cells(p * 1.9))) * exp(-b / 22.0);
  } else h = 0.05 + 0.10 * exp(-9.0 * max(rd.y, 0.0));
  h = mix(h, 0.15, 1.0 - exp(-min(depth, 260.0) * 0.004) * step(depth, 900.0) - step(900.0, depth)); // the air between takes a part
  vec4 f = keptFire(ro, rd, depth, 44); h = h * (1.0 - f.a) + 0.56 * f.a + 0.24 * f.r;
  f = keptSmoke(ro, rd, depth, 18); h = mix(h, 0.30 + 0.12 * f.r, 0.13 * f.a); // heat goes through smoke almost unchanged
  h += 0.55 * min(keptEmbers(vec3(0), ro, rd, depth).r, 1.2);
  h += 0.022 * (hash1(vec3(px, floor(uTime * 9.0))) - 0.5) + 0.010 * (hash1(vec2(px.x, 3.0)) - 0.5);
  h = clamp(h, 0.0, 1.0); vec3 c = vec3(0.92, 0.97, 1.0) * pow(h, 1.25) * 0.95;
  c = mix(c, vec3(1.0, 0.83, 0.32), smoothstep(0.55, 0.68, h)); c = mix(c, vec3(1.0, 0.50, 0.10), smoothstep(0.66, 0.78, h)); c = mix(c, vec3(1.0, 0.97, 0.90), smoothstep(0.80, 0.96, h)); // the hottest parts in colour, as on a crew's camera
  // Scale at the right, cross in the middle
  vec2 q = pixel / uRes.y, m = q - 0.5 * uRes / uRes.y; float W = uRes.x / uRes.y; m = abs(m);
  if (max(m.x, m.y) < 0.045 && max(m.x, m.y) > 0.014 && min(m.x, m.y) < 0.0022) c = vec3(0.35, 1.0, 0.55);
  if (q.x > W - 0.065 && q.x < W - 0.035 && q.y > 0.2 && q.y < 0.8) { float s = (q.y - 0.2) / 0.6; c = vec3(0.92, 0.97, 1.0) * pow(s, 1.25) * 0.95; c = mix(c, vec3(1.0, 0.83, 0.32), smoothstep(0.55, 0.68, s)); c = mix(c, vec3(1.0, 0.50, 0.10), smoothstep(0.66, 0.78, s)); c = mix(c, vec3(1.0, 0.97, 0.90), smoothstep(0.80, 0.96, s)); }
  colour = vec4(c, 1.0);
}
