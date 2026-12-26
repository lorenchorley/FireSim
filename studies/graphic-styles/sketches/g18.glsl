// view: wide
// G18 Wind you can see: drawn ribbons that follow the slope (long and quick up high, short and slow near the ground),
// crowns that lean, dust and leaves near the ground.
void mainImage(out vec4 colour, in vec2 pixel) {
  gTreeLean = vec2(0.20 + 0.05 * sin(uTime * 1.05), 0.0); gSway = 0.03;
  vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, d);
  c = todayFire(c, ro, rd, d); c = todaySmoke(c, ro, rd, d); c = todayEmbers(c, ro, rd, d);
  for (int i = 0; i < 22; i++) { // dust close to the ground
    float k = float(i), r = hash1(vec2(k, 21.0)), life = fract(r + uTime / 5.0); vec2 b = vec2(-24.0 + 62.0 * hash1(vec2(k, 22.0)) + 16.0 * life, -34.0 + 56.0 * hash1(vec2(k, 23.0)));
    float R = 0.8 + 2.2 * life; vec3 o = vec3(b.x, ground(b) + 0.35 * R, b.y); float t = dot(o - ro, rd); if (t < 0.0 || t > d + R) continue;
    vec3 v = (ro + rd * t - o) * vec3(0.55, 1.5, 0.8) / R; float q = dot(v, v); if (q > 1.0) continue;
    c = mix(c, vec3(0.95, 0.74, 0.50), 0.42 * (1.0 - q) * (0.4 + 0.9 * noise(vec3(v.xy * 2.5 + r * 9.0, uTime * 0.6))) * sin(PI * life));
  }
  float px = 1.0 / (2.1 * uRes.y);
  for (int i = 0; i < 13; i++) { // ribbons, far ones first
    float k = float(i), r = hash1(vec2(k, 31.0)), z0 = -44.0 + 5.2 * k, h0 = i % 3 == 0 ? 1.6 : 4.0 + 13.0 * r, speed = 6.0 * pow(h0 / 10.0, 0.3);
    float t = (z0 - ro.z) / rd.z, x = ro.x + rd.x * t, z = z0 + 2.2 * sin(x * 0.10 + r * 40.0); t = (z - ro.z) / rd.z; if (t < 3.0 || t > d) continue;
    vec3 p = ro + rd * t; x = p.x; if (x < -40.0 || x > 60.0) continue;
    float L = 7.0 + 2.2 * speed, s = (x - speed * uTime * 1.6) / (L * 1.9) + r * 5.0, id = floor(s), f = (s - id) * 1.9; if (f > 1.0) continue; // f: 0 tail, 1 head
    float y = ground(vec2(x, z)) + h0 + 0.7 * sin(x * 0.22 + id * 2.0 + uTime * 0.6) + 0.10 * h0 * sin(x * 0.07 + r * 9.0);
    float w = (0.16 + 0.22 * smoothstep(0.0, 0.8, f)) * (1.0 - smoothstep(0.86, 1.0, f)) + 0.0, e = abs(p.y - y), aa = 1.4 * px * t;
    float head = max(abs(p.y - y) - 0.75 * (1.0 - f) / 0.17, 0.0); bool tip = f > 0.83; if (tip) { w = 0.75 * (1.0 - f) / 0.17; }
    float body = 1.0 - smoothstep(w, w + aa, e), line = 1.0 - smoothstep(w + 0.10, w + 0.10 + aa, e), a = smoothstep(0.0, 0.45, f);
    c = mix(c, vec3(0.02, 0.10, 0.18), 0.40 * line * a * (1.0 - body)); c = mix(c, mix(vec3(0.50, 0.85, 1.0), vec3(1.6), f), 0.74 * body * a);
  }
  for (int i = 0; i < 34; i++) { // leaves that turn over
    float k = float(i), r = hash1(vec2(k, 41.0)), life = fract(r + uTime / (4.0 + 3.0 * r)), z = -30.0 + 58.0 * hash1(vec2(k, 42.0)), x = -26.0 + 40.0 * hash1(vec2(k, 43.0)) + 24.0 * life;
    vec3 o = vec3(x, ground(vec2(x, z)) + 0.4 + 3.2 * abs(sin(life * 7.0 + r * 9.0)) * (0.3 + r), z + sin(uTime + k)); float t = dot(o - ro, rd); if (t < 0.0 || t > d) continue;
    vec3 v = ro + rd * t - o; float an = uTime * (3.0 + 4.0 * r) + k; vec2 q = vec2(dot(v.xz, vec2(0.86, 0.5)), v.y); q = mat2(cos(an), -sin(an), sin(an), cos(an)) * q;
    float s = max(0.24, 1.5 * px * t * 2.0), e = length(q / vec2(s, s * (0.35 + 0.25 * sin(an * 1.7)))); c = mix(c, r < 0.5 ? vec3(0.50, 0.20, 0.05) : vec3(0.28, 0.24, 0.06), (1.0 - smoothstep(0.7, 1.1, e)) * smoothstep(0.0, 0.1, life) * (1.0 - smoothstep(0.9, 1.0, life)));
  }
  colour = vec4(toneMap(c), 1.0);
}
