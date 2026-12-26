// view: near
// G16 Burnt ground: black soil, white ash where wood burnt away, glowing logs and stumps, thin smoke.
vec2 cells(vec2 p) { // distance to the nearest point, and to the edge between two
  vec2 i = floor(p), f = p - i; float a = 9.0, b = 9.0;
  for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) { vec2 g = vec2(x, y), c = i + g; float d = length(g + vec2(hash1(c), hash1(c + 31.0)) - f); if (d < a) { b = a; a = d; } else if (d < b) b = d; }
  return vec2(a, b - a);
}
void logAt(int i, out vec3 a, out vec3 b, out float r) {
  vec2 p = i == 0 ? vec2(-9.0, 3.1) : i == 1 ? vec2(-6.6, -1.8) : i == 2 ? vec2(-8.6, -2.6) : i == 3 ? vec2(-5.0, 1.9) : i == 4 ? vec2(-6.0, -7.5) : vec2(-10.6, 1.2);
  float k = float(i), an = i == 0 ? 0.5 : 2.4 * k, l = i == 5 ? 0.5 : 1.3 + 0.8 * hash1(vec2(k, 2.0)); vec2 d = l * vec2(cos(an), sin(an));
  r = i == 3 ? 0.24 : 0.13 + 0.07 * hash1(vec2(k, 3.0)); a = vec3(p.x - d.x, 0, p.y - d.y); b = vec3(p.x + d.x, 0, p.y + d.y);
  if (i == 3) { a = vec3(p.x, -0.1, p.y); b = vec3(p.x + 0.12, 1.15, p.y); a.y += ground(a.xz); b.y += ground(a.xz); return; }  // a stump
  a.y = ground(a.xz) + r * 0.6; b.y = ground(b.xz) + r * 0.6;
}
float breathe(vec2 p) { return 0.72 + 0.28 * sin(uTime * 1.1 + 6.0 * noise2(p * 0.8)); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float depth; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, depth), p = ro + rd * depth;
  float age = burnt(p.xz);
  if (depth < 60.0 && age > 0.0 && p.y - ground(p.xz) < 0.12) {
    float fade = smoothstep(0.0, 2.5, age), d = 1.0;
    float n1 = noise2(p.xz * 0.7), n2 = noise2(p.xz * 3.7), n3 = noise2(p.xz * 15.0), n4 = noise2(p.xz * 47.0);
    float relief = 0.10 * n2 + 0.035 * n3 + 0.012 * n4, e = 0.05;
    vec3 n = groundNormal(p.xz);
    float rx = 0.10 * noise2((p.xz + vec2(e, 0)) * 3.7) + 0.035 * noise2((p.xz + vec2(e, 0)) * 15.0), rz = 0.10 * noise2((p.xz + vec2(0, e)) * 3.7) + 0.035 * noise2((p.xz + vec2(0, e)) * 15.0), r0 = 0.10 * n2 + 0.035 * n3;
    n = normalize(n - vec3(rx - r0, 0.0, rz - r0) / e * 0.45);
    vec3 col = mix(vec3(0.018, 0.016, 0.016), vec3(0.075, 0.062, 0.055), n3 * 0.6 + n4 * 0.5);
    float white = smoothstep(0.66, 0.86, n1 * 0.62 + n2 * 0.30 + n3 * 0.16);      // pale ash in patches
    float litter = smoothstep(0.70, 0.78, noise2(vec2(p.x * 5.0 + p.z * 3.0, p.z * 22.0 - p.x * 14.0)));
    col = mix(col, vec3(0.27, 0.26, 0.25) * (0.75 + 0.35 * n4), max(white, 0.4 * litter * step(0.5, n1) * (1.0 - smoothstep(9.0, 16.0, depth))));
    for (int i = 0; i < 6; i++) { // ash and heat beside each log
      vec3 a, b; float r; logAt(i, a, b, r); vec2 ba = b.xz - a.xz, pa = p.xz - a.xz; float k = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0), q = length(pa - ba * k) - r;
      col = mix(col, vec3(0.34, 0.33, 0.315) * (0.7 + 0.4 * n4), (1.0 - smoothstep(0.10, 0.55, q + 0.35 * (n2 - 0.5))) * 0.9); d *= 0.35 + 0.65 * smoothstep(0.0, 0.28, q);
    }
    float sun = max(dot(n, sunDir()), 0.0) * treeShadow(p + vec3(0, 0.05, 0));
    vec3 g = col * (sunLight() * sun + skyLight()) * d;
    vec2 v = cells(p.xz * 2.6); float hot = (1.0 - smoothstep(0.02, 0.16, v.y)) * smoothstep(0.45, 0.75, noise2(p.xz * 0.9 + 4.0)) * (1.0 - smoothstep(6.0, 34.0, age));
    float bed = smoothstep(0.42, 0.75, n3 * 0.5 + n2 * 0.6) * (1.0 - smoothstep(2.0, 11.0, age));
    g += vec3(3.4, 0.62, 0.05) * (0.8 * hot + bed) * breathe(p.xz) * (0.4 + n4);
    c = mix(c, haze(g, depth, rd), fade);
  }
  for (int i = 0; i < 6; i++) { // the logs
    vec3 a, b; float r; logAt(i, a, b, r); float t = capsule(ro, rd, a, b, r * 1.0);
    vec3 end = i == 3 ? b : (dot(rd, b - a) > 0.0 ? a : b), ax = normalize(b - a); float te = dot(end - ro, ax) / dot(rd, ax); bool cut = false;
    if (te > 0.0 && length(ro + rd * te - end) < r) { if (t < 0.0 || te < t) { t = te; cut = true; } }
    if (t < 0.0 || t > depth) continue;
    vec3 q = ro + rd * t, o = q - a, n = cut ? (i == 3 ? ax : -sign(dot(rd, ax)) * ax) : normalize(o - ax * dot(o, ax)); float along = dot(o, ax), ang = atan(n.y, dot(n, normalize(cross(ax, vec3(0.3, 1, 0.1)))));
    vec2 v = cells(cut ? o.xy * 9.0 + o.z * 5.0 : vec2(along * 6.0, ang * 1.6)); float gap = 1.0 - smoothstep(0.03, 0.2, v.y), under = i == 3 ? 0.55 : smoothstep(0.5, -0.6, n.y);
    vec3 col = mix(vec3(0.03, 0.027, 0.026), vec3(0.22, 0.21, 0.205), smoothstep(0.5, 0.95, noise(q * 5.0)) * smoothstep(-0.2, 0.7, n.y));
    float heat = clamp(gap * (0.45 + under) + 0.7 * under * smoothstep(0.35, 0.7, noise(q * 6.0)), 0.0, 1.2) * smoothstep(0.25, 0.6, noise(q * 1.7 + float(i)));
    c = col * (sunLight() * max(dot(n, sunDir()), 0.0) + skyLight() * (0.6 + 0.4 * n.y)) * (1.0 - 0.6 * gap) + mix(vec3(3.0, 0.42, 0.03), vec3(5.0, 1.9, 0.35), heat) * heat * breathe(q.xz);
    depth = t;
  }
  c = todayFire(c, ro, rd, depth);
  for (int i = 0; i < 9; i++) { // threads of smoke, each a leaning ribbon that widens and curls
    vec3 a, b; float r; if (i < 6) logAt(i, a, b, r); else { a = vec3(-11.0 + 3.5 * float(i - 6), 0, -10.0 - 3.0 * float(i - 6)); a.y = ground(a.xz); b = a; }
    vec3 o = i == 3 ? b : 0.5 * (a + b); vec2 to = o.xz - ro.xz; float dist = length(to); vec2 w = to / dist; float dn = dot(rd.xz, w); if (dn < 0.2) continue;
    float t = dist / dn; if (t > depth + 0.5) continue; vec3 q = ro + rd * t; float h = q.y - o.y; if (h < 0.0 || h > 6.0) continue;
    float s = float(i) * 5.0, x = dot(q.xz - o.xz, vec2(-w.y, w.x)), bend = -w.y * 0.05 * h * h + 0.13 * h * (noise(vec3(s, h * 0.9 - uTime * 1.1, uTime * 0.12)) - 0.5) * 2.0;
    float wd = 0.09 + 0.17 * h, u = (x - bend) / wd, y = exp(-u * u) * (0.45 + 0.9 * noise(vec3(u * 1.4 + s, h * 1.6 - uTime * 1.7, s)));
    c = mix(c, vec3(0.60, 0.56, 0.53), clamp(0.34 * y * smoothstep(0.0, 0.3, h) * (1.0 - smoothstep(2.0, 6.0, h)), 0.0, 1.0));
  }
  c = todaySmoke(c, ro, rd, depth); c = todayEmbers(c, ro, rd, depth);
  colour = vec4(toneMap(c), 1.0);
}
