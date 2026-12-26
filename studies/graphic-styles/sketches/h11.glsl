// view: wide
// still: 8.5
// H11 Embers that fly far: the wind carries embers over the rock step. Where one lands, a small fire starts and grows towards the front.

vec4 h11Spot(int i) {                                        // x, z, start (s), size; the last one falls short of the step
  return i == 0 ? vec4(30.0, 3.0, 0.6, 0.85) : i == 1 ? vec4(43.0, 9.0, 2.2, 0.75) : i == 2 ? vec4(41.0, -7.0, 1.4, 1.1) : i == 3 ? vec4(28.0, -11.0, 3.4, 0.8) : vec4(9.5, 12.0, 2.8, 0.55);
}
vec3 h11Path(vec3 a, vec3 b, float high, float u, float seed) {
  vec3 p = mix(a, b, u); p.y += high * 4.0 * u * (1.0 - u) + 0.8 * sin(u * 11.0 + seed * 40.0) * u * (1.0 - u) * 4.0;
  p.z += 2.0 * sin(u * 7.0 + seed * 30.0) * u * (1.0 - u) * 4.0; return p;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth, now = loopT(), end = 1.0 - smoothstep(10.8, 12.0, now), px = 1.0 / uRes.y;
  vec3 c = keptBase(ro, rd, depth), P = ro + rd * depth;
  bool onGround = depth < 200.0 && abs(P.y - ground(P.xz)) < 0.25;
  vec4 f = keptFire(ro, rd, depth, 44); c = c * (1.0 - f.a) + f.rgb;

  for (int i = 0; i < 5; i++) {                              // the small fires
    vec4 q = h11Spot(i); float age = now - q.z, grow = smoothstep(0.0, 8.0, age) * q.w * end;
    if (age < 0.0 || grow < 0.004) continue;
    float R = 0.30 + 2.6 * grow, k = float(i); vec2 mid = q.xy - vec2(R * 0.75, 0.0);
    if (onGround) {
      vec2 v = (P.xz - mid) * vec2(0.62, 1.0); float d = length(v) + (1.3 * (n1(vec3(P.xz * 0.9, k)) - 0.5) + 0.7 * (n1(vec3(P.xz * 3.1, k)) - 0.5)) * min(R, 1.6);
      float n = n1(vec3(P.xz * 4.0, uTime * 0.5));
      c *= 1.0 - 0.80 * (1.0 - smoothstep(0.45 * R, R + 0.35, d)) * smoothstep(0.0, 0.15, grow);
      c += vec3(2.8, 0.75, 0.07) * exp(-pow((d - R) / 0.40, 2.0)) * smoothstep(0.25, 0.75, n) * min(1.0, grow * 8.0);
      c += vec3(0.75, 0.24, 0.04) * grow * exp(-max(d - R, 0.0) / 2.2) * 0.30 * smoothstep(R - 0.8, R + 0.4, d);
    }
    vec3 e = vec3(mid.x, ground(mid), mid.y), to = e - ro; float t = length(to.xz) / max(length(rd.xz), 0.01);
    if (t > depth + R + 1.0) continue;
    vec3 v = ro + rd * t; vec2 side = normalize(vec2(-to.z, to.x)); float x = dot(v.xz - mid, side), h = v.y - e.y - 0.27 * x * side.x + 0.2;
    if (h < 0.0) continue;
    // thin smoke first, the flames before it
    float lean = side.x * smokeLean(h) * 0.9, w = 0.6 * R + 0.17 * h, n = n4(vec3((x - lean) * 0.13 + k * 3.0, h * 0.10 - uTime * 0.40, k));
    float a = exp(-pow((x - lean) / w, 2.0)) * smoothstep(0.30, 0.62, n) * (1.0 - smoothstep(10.0, 36.0, h)) * min(1.0, grow * 3.0) * 0.92;
    c = mix(c, mix(vec3(0.13, 0.11, 0.10), vec3(0.58, 0.54, 0.50), smoothstep(0.0, 14.0, h) * (0.5 + n * 0.8)) + vec3(0.7, 0.18, 0.02) * exp(-h / 1.6), a);
    float H = 0.8 + 4.6 * grow, y = h / H, m = n4(vec3((x - side.x * 0.35 * h) * 0.62 + k * 5.0, h * 0.26 - uTime * 0.75, k * 2.0 + uTime * 0.10)), e2 = n4(vec3((x - side.x * 0.35 * h) * 2.3 + k * 3.0, h * 0.85 - uTime * 2.2, k * 4.0)); m = 0.5 * m + 0.5 * e2;
    float g = 1.0 - smoothstep(0.0, 0.40, pow(abs(x - side.x * 0.35 * h) / (R * 1.25), 2.0) * 0.8 + y * 1.0 - 3.6 * (m - 0.40));
    g *= step(y, 1.8) * smoothstep(0.0, 0.35, h); c = mix(c, mix(vec3(1.3, 0.20, 0.015), vec3(2.3, 1.05, 0.20), clamp(g * (1.05 - 0.8 * y) + 2.6 * (e2 - 0.5), 0.0, 1.0)), 0.92 * g);
  }

  vec4 s = keptSmoke(ro, rd, depth, 24); c = c * (1.0 - s.a) + s.rgb;
  for (int i = 0; i < 34; i++) {                             // the embers; the first five start the fires
    float k = float(i), r = hash1(vec2(k, 3.0)), fly = 3.6 + 1.6 * r, u, z0 = -14.0 + 30.0 * (hash1(vec2(k, 4.0)) - 0.5); vec2 to;
    if (i < 5) { vec4 q = h11Spot(i); u = fract((now - q.z + fly) / 12.0) * 12.0 / fly; to = q.xy; }
    else { u = fract(uTime / 6.0 + hash1(vec2(k, 5.0))) * 6.0 / fly; to = vec2(16.0 + 36.0 * r, z0 + 22.0 * hash1(vec2(k, 6.0))); }
    if (u > 1.12) continue;
    float v = min(u, 1.0);
    vec3 a = vec3(-1.0, 4.0, z0), b = vec3(to.x, ground(to) + 0.1, to.y), p = h11Path(a, b, 8.0 + 9.0 * r, v, r), q = h11Path(a, b, 8.0 + 9.0 * r, max(v - 0.10, 0.0), r);
    vec3 e = q - p, w = p - ro; float ud = dot(e, rd), wd = dot(w, rd), den = dot(e, e) - ud * ud, l = den > 1e-4 ? clamp((ud * wd - dot(w, e)) / den, 0.0, 1.0) : 0.0, t = wd + ud * l;
    if (t < 1.0 || t > depth + 0.6) continue;
    float d = length(w + e * l - rd * t), size = max(0.10 + 0.08 * r, 1.25 * px * t * 0.5), heat = 1.0 - 0.45 * v, show = smoothstep(0.0, 0.08, u) * (1.0 - smoothstep(1.0, 1.12, u));
    vec3 hot = mix(vec3(1.9, 0.22, 0.02), vec3(3.2, 1.65, 0.40), heat * (1.0 - l));
    c = mix(c, hot * 0.75, clamp(0.40 * exp(-d / (size * 2.6)) * (1.0 - l), 0.0, 1.0) * show);
    c = mix(c, hot, (1.0 - smoothstep(size * 0.7, size * 1.6, d * (1.0 + 1.3 * l))) * (1.0 - 0.8 * l) * show);
  }
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
