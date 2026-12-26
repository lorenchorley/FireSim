// scene: kept
// view: wide
// still: 6.5
// J13 Rain on the burnt ground: hot ash steams, the soil turns dark and shiny, grey water runs down the slope, the fire sinks.

void mainImage(out vec4 colour, in vec2 pixel) {
  float now = loopT(), k = smoothstep(0.0, 3.6, now) * (1.0 - smoothstep(9.8, 12.0, now));        // the rain comes and goes
  float wet = smoothstep(1.2, 5.5, now) * (1.0 - smoothstep(10.0, 12.0, now)), steam = smoothstep(0.8, 3.6, now) * (1.0 - 0.55 * smoothstep(6.0, 9.5, now)) * (1.0 - smoothstep(9.8, 12.0, now));
  gSunTint = vec3(1.0 - 0.88 * k); gAsh = 1.0 - 0.95 * wet; gGlow = 1.0 - 0.7 * k;
  vec3 ro, rd; camera(pixel, ro, rd);
  float depth; vec3 c = keptBase(ro, rd, depth), P = ro + rd * depth, grey = vec3(0.30, 0.325, 0.36);
  if (depth > 900.0) {                                                                            // low cloud with darker curtains of rain
    float a = atan(rd.z, rd.x), y = max(rd.y, 0.0), n = n4(vec3(rd.xz / (y + 0.30) * 0.9 + vec2(0.0833 * uTime, 0.0), 2.0));
    vec3 cloud = mix(vec3(0.10, 0.11, 0.13), vec3(0.44, 0.46, 0.49), smoothstep(0.36, 0.66, n)) * mix(1.15, 0.80, smoothstep(0.0, 0.5, y));
    float curtain = smoothstep(0.42, 0.70, n1(vec3(a * 5.0 + y * 1.5 - 0.10 * uTime, 1.0, 8.5))) * (1.0 - smoothstep(0.05, 0.40, y));
    cloud = mix(cloud, vec3(0.20, 0.215, 0.24), 0.65 * curtain);
    c = mix(c, mix(cloud, c * 0.7, 0.15 * (1.0 - smoothstep(0.0, 0.10, rd.y))), k);
  } else {
    bool land = abs(P.y - ground(P.xz)) < 0.05 + 0.004 * depth;
    float old = land ? smoothstep(0.0, 1.5, burnt(P.xz)) : 0.0;
    c *= mix(1.0, land ? mix(0.72, 0.36, old) : 0.75, wet);
    if (land) {
      vec3 n = groundNormal(P.xz); vec2 w = n2(P * vec3(1.3, 1.3, 1.3) + vec3(0.0, uTime * 0.7, 0.0)) - 0.5;
      // Small streams follow the slope (along x) and wander a little.
      float s = P.z * 0.34 + 2.6 * n1(vec3(P.x * 0.13, P.z * 0.12, 5.5)) + 0.5 * n1(vec3(P.x * 0.6, 2.0, 9.5)), row = abs(fract(s) - 0.5), id = hash1(vec2(floor(s), 7.0));
      float wide = step(0.45, id) * (0.02 + 0.10 * id) * smoothstep(3.5, 7.0, now + 2.0 * id) * (1.0 - smoothstep(10.0, 11.8, now)) * old, line = (1.0 - smoothstep(wide * 0.6, wide + 0.02, row)) * step(0.004, wide);
      vec3 m = normalize(n + vec3(w.x, 0.0, w.y) * mix(0.30, 0.12, line)), r = reflect(rd, m);
      float fres = 0.05 + 0.95 * pow(1.0 - max(dot(-rd, m), 0.0), 4.0), run = n4(vec3(P.x * 0.45 + uTime * 1.333, P.z * 1.4, 3.5));
      c = mix(c, vec3(0.085, 0.086, 0.090) + 0.13 * smoothstep(0.50, 0.68, run), line * 0.85);
      vec3 shine = mix(vec3(0.42, 0.45, 0.50), vec3(0.75, 0.77, 0.80), smoothstep(0.0, 0.5, r.y)) * smoothstep(-0.15, 0.25, r.y);
      c += shine * fres * wet * mix(0.20, 0.50, old) * (0.30 + 1.1 * smoothstep(0.35, 0.65, n4(P * 0.55)) + 0.25 * line);
    }
  }
  vec4 f = keptFire(ro, rd, depth, 44); f *= 1.0 - 0.86 * wet; c = c * (1.0 - f.a) + f.rgb;
  vec4 s = keptSmoke(ro, rd, depth, 24); s.rgb = mix(s.rgb, s.a * vec3(0.40, 0.42, 0.45), 0.75 * k); s *= 1.0 - 0.55 * wet; c = c * (1.0 - s.a) + s.rgb;

  // Steam over the hot ash, thickest just behind the front.
  float far = min(depth, 120.0), t = 12.0, dt = max(far - t, 0.0) / 30.0, T = 1.0; vec3 L = vec3(0.0); t += dt * keptJitter();
  for (int i = 0; i < 30; i++) {
    if (T < 0.03 || t > far) break;
    vec3 p = ro + rd * t; float e = max(0.0, abs(p.z + 14.0) - 15.0), back = -1.0 - 0.04 * e * e - p.x, h = p.y - 0.27 * p.x;
    if (back > -8.0 && h < 16.0) {
      float n = n4(vec3(p.x * 0.10 - uTime * 0.1667, p.y * 0.11 - uTime * 0.3333, p.z * 0.10)), top = 3.0 + 13.0 * smoothstep(0.38, 0.66, n4(vec3(p.x * 0.045, uTime * 0.0833, p.z * 0.045 + 3.0)));
      float d = smoothstep(0.49, 0.70, n) * smoothstep(-8.0 + h * 0.3, 1.0, back) * exp(-max(back, 0.0) / 26.0) * (1.0 - smoothstep(0.35 * top, top, h)) * smoothstep(-1.0, 0.8, h);
      float a = 1.0 - exp(-d * dt * 0.17 * steam); L += T * a * mix(vec3(0.30, 0.32, 0.35), vec3(0.72, 0.735, 0.76), smoothstep(0.50, 0.76, n + 0.012 * h)); T *= 1.0 - a;
    }
    t += dt;
  }
  c = c * T + L;
  c = mix(c, grey, k * (1.0 - exp(-min(depth, 260.0) * 0.0034)));                                 // the rain between the eye and the land

  // Rain: four sheets of short slanted lines.
  vec2 u = (2.0 * pixel - uRes) / uRes.y;
  for (int i = 0; i < 4; i++) {
    float j = float(i), size = 7.0 + 6.0 * j; vec2 q = vec2((u.x + 0.10 * u.y) * size + j * 3.3, u.y * (0.9 + 0.35 * j) + uTime * (3.0 - 0.33 * j) + j * 0.7);
    float col = floor(q.x), r = hash1(vec2(col, j)); q.y += r * 17.0; float cell = hash1(vec2(col + 31.0 * j, floor(q.y)));
    float x = abs(fract(q.x) - 0.5) / size * uRes.y * 0.5, y = fract(q.y), a = (1.0 - smoothstep(0.35, 1.1 - 0.12 * j, x)) * smoothstep(0.0, 0.10, y) * (1.0 - smoothstep(0.16, 0.34, y)) * step(0.35, cell);
    c = mix(c, vec3(0.66, 0.69, 0.73), a * k * (0.42 - 0.07 * j));
  }
  gGlow = 0.4; colour = vec4(toneMap(mix(keptCamera(c, pixel), c, 0.8 * k)), 1.0);
}
