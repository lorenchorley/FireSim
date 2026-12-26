// view: near
// before: night
// H12 Embers at night: long glowing curves that show every turn of the wind, as in a photograph with a long exposure.
// Three kinds: many thin fast sparks, leaves that swing, heavy bark that burns in pulses and falls early.

// Height of the path of ember k at x metres from the front. Neighbours share the same large gusts.
float h12Path(float x, float z, float k, float kind, float r) {
  float gust = (n1(vec3(x * 0.115 + 4.0, z * 0.09, 7.5)) - 0.5) * 9.0 * smoothstep(1.0, 12.0, x) + (n1(vec3(x * 0.22, z * 0.16, 31.5)) - 0.5) * 3.6 * smoothstep(0.0, 5.0, x);
  float climb = kind < 0.5 ? (0.55 + 0.75 * r) * x : (kind < 1.5 ? (0.42 + 0.45 * r) * x - 0.004 * x * x : (0.85 + 0.35 * r) * x - 0.030 * x * x);
  float own = kind > 0.5 && kind < 1.5 ? 0.70 * sin(x * 1.5 + k) * smoothstep(1.0, 5.0, x) : 0.0;                 // a leaf swings
  return 1.5 + 4.0 * fract(r * 7.0) + climb + gust * (kind < 1.5 ? 1.0 : 0.45) + own;
}

void mainImage(out vec4 colour, in vec2 pixel) {
  gNight = 0.95;
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), sum = vec3(0.0);
  vec4 f = keptFire(ro, rd, depth, 28); c = c * (1.0 - f.a) + f.rgb;
  vec4 s = keptSmoke(ro, rd, depth, 18); c = c * (1.0 - s.a) + s.rgb * 0.30;     // dark smoke: the trails must stand out
  float px = 1.15 / uRes.y;
  for (int i = 0; i < 46; i++) {
    float k = float(i), m = mod(k, 8.0), kind = m < 5.0 ? 0.0 : (m < 7.0 ? 1.0 : 2.0), r = hash1(vec2(k, 2.0));
    float z = -44.0 + 47.0 * (k + 0.5) / 46.0, t = (z - ro.z) / rd.z;                                            // each ember has its own upright plane
    if (t < 1.0 || t > depth) continue;
    vec3 p = ro + rd * t; float x = p.x + 1.0; if (x < 0.0 || x > 60.0) continue;
    float life = kind < 0.5 ? 6.0 : 12.0, speed = kind < 0.5 ? 9.5 : (kind < 1.5 ? 5.0 : 4.0), u = fract(uTime / life + hash1(vec2(k, 9.0)));
    float head = u * life * speed, tail = kind < 0.5 ? 17.0 : (kind < 1.5 ? 12.0 : 9.0), back = head - x;
    if (back < -0.6 || back > tail) continue;
    float g = -0.6, y = h12Path(x, z, k, kind, r) + g, slope = (h12Path(x + 0.12, z, k, kind, r) + g - y) / 0.12;
    float d = abs(p.y - y) / sqrt(1.0 + slope * slope), w = max(kind < 0.5 ? 0.020 : (kind < 1.5 ? 0.050 : 0.115), 0.62 * px * t), thin = kind < 0.5 ? 0.75 : 1.0;
    float fade = 1.0 - back / tail, cool = 1.0 - smoothstep(6.0, kind < 0.5 ? 34.0 : 46.0, x);
    float beat = kind > 1.5 ? 0.45 + 0.55 * smoothstep(-0.4, 0.6, sin(x * 3.2 + k)) : 1.0;                          // turning bark: a row of dashes
    float show = smoothstep(-0.6, 0.0, back) * fade * smoothstep(0.0, 2.0, x) * (1.0 - smoothstep(0.88, 1.0, u)) * beat;
    vec3 hot = mix(vec3(1.4, 0.10, 0.01), kind < 0.5 ? vec3(2.6, 1.45, 0.45) : (kind < 1.5 ? vec3(2.6, 0.66, 0.06) : vec3(2.3, 0.30, 0.02)), cool * (0.35 + 0.65 * fade));
    sum += hot * show * thin * (exp(-d * d / (w * w)) + 0.10 * exp(-d / (w * 5.0)));
    float e = length(vec2(back, p.y - y)); sum += vec3(3.4, 1.9, 0.7) * cool * exp(-e * e / (w * w * 5.0)) * smoothstep(0.0, 2.0, x) * (1.0 - smoothstep(0.88, 1.0, u));
  }
  c += sum;
  colour = vec4(toneMap(c), 1.0);                                       // without keptCamera(): its glare hides the thin lines
}
