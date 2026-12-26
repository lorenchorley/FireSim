// scene: kept
// view: ground
// still: 7.1
// before: 0.85
// J8 Embers along the ground: at dusk, far from the front (small, left), the wind drives embers from left to right, low over dark grass.
// They gather on the lee side of logs and rocks, glow there, and start the first small flames.
// Things that lie in the way: x, z, size, turn (logs) or 9 (rock).
vec4 thing(int i) {
  return i == 0 ? vec4(2.6, 2.6, 1.25, -0.75) : i == 1 ? vec4(5.6, 3.6, 0.42, 9.0) : i == 2 ? vec4(6.6, -0.6, 1.6, -0.55) : i == 3 ? vec4(1.2, -3.2, 1.7, -0.9) : i == 4 ? vec4(4.0, -4.6, 0.75, 9.0) : vec4(9.6, -4.4, 1.9, -0.7);
}
// One sheet of embers at height h above the ground: many small streaks that move with the wind.
vec3 sheet(vec3 ro, vec3 rd, float d, float near, float h, float seed, vec2 cell) {
  float up = max(ro.y - ground(ro.xz), 0.3) , t = d * clamp(1.0 - h / up, 0.05, 1.0); if (t > near) return vec3(0); vec3 p = ro + rd * t;
  float speed = 5.0 + 1.6 * seed; vec2 q = vec2(p.x - uTime * speed, p.z + 0.35 * sin(p.x * 0.8 + uTime * 0.7 + seed * 3.0)) / cell, id = floor(q), f = fract(q);
  float r = hash1(id + 31.0 * seed), r2 = hash1(id.yx + 17.0 * seed), px = 0.9 * t / uRes.y; if (r > 0.55) return vec3(0);
  vec2 v = (f - vec2(0.45 + 0.2 * r2, 0.3 + 0.4 * fract(r * 37.0))) * cell; float size = 0.013 + 0.016 * r2, w = max(size, px), tail = clamp(-v.x, 0.0, (0.12 + 0.30 * r2) * cell.x);
  float e = length(vec2(v.x + tail, v.y)), hop = 0.55 + 0.45 * sin(uTime * 5.0 * (0.6 + r2) + r * 50.0);
  float stream = smoothstep(0.40, 0.70, n1(vec3(p.z * 0.75 + 0.25 * sin(p.x * 0.5 + seed), p.x * 0.10 - uTime * 0.35, seed * 5.0)));
  float show = (0.03 + 1.15 * stream * stream) * (1.0 - smoothstep(11.0, 14.0, p.x)) * smoothstep(2.0, 5.5, t) * size / w * (0.45 + 0.55 * hop);
  return mix(vec3(1.9, 0.26, 0.02), vec3(3.4, 1.35, 0.24), r2 * r2) * show * ((1.0 - smoothstep(w * 0.5, w * 1.5, e)) * (1.0 - tail / (0.45 * cell.x)) * 1.5 + 0.10 * exp(-e / (w * 3.0)));
}
void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.85; gGlow = 0.16; gFront = -31.0; vec3 ro, rd, n = vec3(0, 1, 0); float d; 
  // Its own place: the wind blows across the picture and the ground fills two thirds of it.
  ro = vec3(4.6 + 0.10 * sin(uTime * PI / 6.0), 0.0, 9.6); ro.y = ground(ro.xz) + 2.0; vec2 uv = (2.0 * pixel - uRes) / uRes.y; rd = normalize(vec3(uv.x, uv.y * 0.97 - 1.5 * 0.24, -1.5 * 0.97 - uv.y * 0.24));
  vec3 c = keptBase(ro, rd, d), fire = vec3(1.0, 0.36, 0.08), P = ro + rd * d; float now = loopT(), fade = 1.0 - smoothstep(10.8, 12.0, now), d0 = d;
  bool grass = d < 200.0 && P.y - ground(P.xz) < 0.2;
  if (grass) c *= 0.42; else if (d < 200.0) c *= 0.65;
  vec4 f = keptFire(ro, rd, d, 44); c = c * (1.0 - f.a) + f.rgb;
  f = keptSmoke(ro, rd, d, 20) * 0.5; c = c * (1.0 - f.a) + f.rgb;
  vec3 warm = vec3(0);
  for (int i = 0; i < 6; i++) {
    vec4 o = thing(i); float k = float(i), glow = smoothstep(-1.5 + 0.4 * k, 5.0 + 0.5 * k, now) * fade, best = d, len = o.w > 5.0 ? o.z : o.z, y0 = ground(o.xy); vec3 m = vec3(0);
    vec2 dir = o.w > 5.0 ? vec2(0.0, 1.0) : vec2(sin(o.w), cos(o.w));
    vec3 a = vec3(o.x - dir.x * len, 0.0, o.y - dir.y * len), b = vec3(o.x + dir.x * len, 0.0, o.y + dir.y * len); a.y = ground(a.xz) + 0.16; b.y = ground(b.xz) + 0.20;
    float thick = o.w > 5.0 ? o.z : 0.24;
    if (o.w > 5.0) { vec3 s = vec3(1.0, 1.35, 0.85) / o.z, q = (ro - vec3(o.x, y0 + 0.15, o.y)) * s, r = rd * s; float A = dot(r, r), B = dot(q, r), D = B * B - A * (dot(q, q) - 0.85 - 0.3 * n1(ro + rd * 9.0)); if (D > 0.0) { best = (-B - sqrt(D)) / A; m = (q + r * best) * s; } }
    else { keptBranch(ro, rd, a, b, thick, best, m); }
    if (best < d && best > 0.5) {
      vec3 q = ro + rd * best; float g = n4(q * (o.w > 5.0 ? vec3(1.5) : vec3(5.0, 5.0, 1.2))); n = normalize(normalize(m) + 0.5 * (vec3(n2(q * 6.0), g) - 0.5)); d = best; grass = false;
      vec3 col = (o.w > 5.0 ? vec3(0.40, 0.34, 0.28) : vec3(0.27, 0.19, 0.13)) * (0.35 + 1.1 * g);
      float low = 1.0 - smoothstep(0.05, 0.42, q.y - ground(q.xz));
      c = col * (sunLight() * max(dot(n, sunDir()), 0.0) + skyLight() * (0.6 + 0.4 * n.y) + 3.0 * keptLight(q, n) + fire * 2.6 * glow * low * max(n.x + 0.35, 0.0)) + vec3(3.0, 0.60, 0.05) * glow * low * smoothstep(0.50, 0.72, g) * step(0.0, n.x);
    }
    if (grass) {                                    // the drift of embers on the side away from the wind
      vec2 v = P.xz - o.xy; float across = abs(dot(v, dir)) - len * 0.85, x = dot(v, vec2(dir.y, -dir.x)) - thick * 0.7, long_ = 0.30 + 1.25 * glow;
      float in_ = (1.0 - smoothstep(-0.25, 0.25, across)) * smoothstep(-0.25, 0.02, x) * exp(-max(x, 0.0) / long_ * 1.7), bits = smoothstep(0.40, 0.70, n4(P * vec3(4.2, 1.0, 4.2)));
      c = mix(c, c * 0.25, clamp(in_ * glow * 1.5, 0.0, 1.0)); c += mix(vec3(2.2, 0.32, 0.02), vec3(3.4, 1.25, 0.18), bits * glow) * in_ * (0.15 + bits) * (0.35 + 1.5 * glow) * step(0.02, glow);
      c += (c + 0.02) * fire * 5.0 * glow / (1.0 + 1.3 * dot(v, v));
    }
    if (glow > 0.45 && (i == 0 || i == 2)) {                 // where enough of them lie, a first small flame
      vec3 e = vec3(o.x, 0.0, o.y) + vec3(dir.y, 0.0, -dir.x) * 0.38; e.y = ground(e.xz); vec3 to = e - ro; vec2 sd = normalize(vec2(-to.z, to.x)); float t = length(to.xz) / length(rd.xz); if (t > d + 0.5) continue;
      vec3 v = ro + rd * t; float x = dot(v.xz - e.xz, sd), h = v.y - e.y - 0.27 * x * sd.x + 0.05, H = 0.75 * smoothstep(0.45, 1.0, glow) * (0.6 + 0.8 * n1(vec3(k, uTime * 1.7, x * 0.9))), heat; if (h < 0.0 || h > H * 1.4) continue;
      float g = keptGas(x / (len * 0.42), h * 3.6, x * 3.6 + k * 9.0, max(H, 0.05) * 3.6, heat) * (1.0 - smoothstep(0.9, 1.3, h / max(H, 0.05))), A = clamp(g * 2.2, 0.0, 0.92) * smoothstep(0.0, 0.10, h); c = mix(c, keptHeat(heat), A);
    }
  }
  if (d0 < 60.0 && P.y - ground(P.xz) < 0.2) {
    c += sheet(ro, rd, d0, d, 0.04, 1.0, vec2(0.62, 0.17)) + sheet(ro, rd, d0, d, 0.16, 2.0, vec2(0.85, 0.24)) + sheet(ro, rd, d0, d, 0.42, 3.0, vec2(1.4, 0.45));
  }
  colour = vec4(toneMap(c), 1.0);
}
