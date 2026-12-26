// view: sky
// still: 3.55
// G19 Real sky and storm cloud: light scattered by the air from afternoon to dusk to night, and the cloud of a very large fire.
// The time of day goes there and back in 12 s; in the application it follows the clock.
vec3 airLight(vec3 rd, vec3 sun, out vec3 through) { // one scattering, lengths in km
  float y0 = max(rd.y, 0.012), len = min(60.0, 9.0 / y0), ds = len / 12.0, mu = dot(rd, sun); vec3 bR = vec3(0.0058, 0.0135, 0.0331), sumR = vec3(0), sumM = vec3(0); float oR = 0.0, oM = 0.0;
  const float bM = 0.016;
  for (int i = 0; i < 12; i++) {
    float h = (float(i) + 0.5) * ds * y0, dR = exp(-h / 8.0) * ds, dM = exp(-h / 1.4) * ds; oR += dR; oM += dM;
    float sy = sun.y + 0.0011 * sqrt(max(h, 0.0)) * 4.0, path = 1.0 / (max(sy, 0.0) + 0.045 * exp(-9.0 * max(sy, 0.0)) + 0.004), dark = smoothstep(-0.10, 0.03, sy);
    vec3 T = exp(-bR * (oR + 8.0 * exp(-h / 8.0) * path) - bM * 1.1 * (oM + 1.4 * exp(-h / 1.4) * path) - vec3(0.0070, 0.0200, 0.0009) * min(path, 14.0)); /* the last part is ozone: it keeps the dusk blue and rose, not green */ sumR += T * dR * dark; sumM += T * dM * dark;
  }
  through = exp(-bR * oR - bM * oM);
  float g = 0.78, pR = 0.0597 * (1.0 + mu * mu), pM = 0.1194 * (1.0 - g * g) * (1.0 + mu * mu) / ((2.0 + g * g) * pow(1.0 + g * g - 2.0 * g * mu, 1.5));
  return 20.0 * (sumR * bR * pR + sumM * bM * pM);
}
// The cloud, in units of 100 m, seen far behind the hill: a leaning stem that opens into heaped tops.
float cloudShape(vec3 p) {
  float h = p.y; if (h < 0.3 || h > 17.0) return -1.0;
  float ax = 0.012 * h * h + 0.15 * h, w = mix(1.7 + 0.20 * h, 6.3, smoothstep(5.5, 10.0, h)) * sqrt(clamp((17.0 - h) / 5.5, 0.0, 1.0));
  vec2 q = vec2(p.x - ax, p.z * 1.05); return 1.0 - length(q) / max(w, 0.1);
}
float cloudDens(vec3 p, int oct) {
  float s = cloudShape(p); if (s < -0.6) return 0.0; vec3 q = p * 0.72 + vec3(0.0, -uTime * 0.05, 0.0);
  float n = 0.0, a = 0.55; for (int i = 0; i < 5; i++) { if (i >= oct) break; n += a * (1.0 - abs(2.0 * noise(q) - 1.0)); a *= 0.5; q = q * 2.1 + 3.7; }
  return clamp((s + 1.15 * (n - 0.60)) * 2.6, 0.0, 1.0);
}
void mainImage(out vec4 colour, in vec2 pixel) {
  float day = 0.5 + 0.5 * cos(2.0 * PI * uTime / 12.0), el = mix(-0.085, 0.42, smoothstep(0.0, 1.0, day)); // height of the sun
  gSun = normalize(vec3(-0.62, el, -0.62)); vec3 real = gSun; float up = smoothstep(-0.03, 0.20, el);
  gNight = 1.0 - smoothstep(-0.12, 0.10, el); gSunTint = mix(vec3(0.9, 0.28, 0.08), vec3(1.0), up); if (gSun.y < 0.06) gSun = normalize(vec3(-0.62, 0.06, -0.62));
  vec3 ro, rd, T; float d; camera(pixel, ro, rd);
  vec3 c = baseScene(ro, rd, d);
  if (d > 900.0) {
    vec3 sky = airLight(rd, real, T); float s = dot(rd, real);
    sky += T * vec3(30.0, 22.0, 13.0) * smoothstep(0.99935, 0.9997, s) * step(0.0, rd.y);
    vec3 cell = floor(rd * 190.0); sky += (1.0 - smoothstep(-0.13, 0.0, el)) * T * vec3(0.8, 0.85, 1.0) * step(0.9972, hash1(cell)) * (0.3 + hash1(cell + 5.0)) * (1.0 - smoothstep(0.15, 0.5, length(fract(rd * 190.0) - 0.5)));
    sky += vec3(0.004, 0.006, 0.013);
    // Walk through the cloud. Its foot is about 3.5 km away.
    vec3 o = vec3(-7.6, 0.5, 14.0), k = vec3(0.0); vec3 dir = rd; float A = dot(dir.xz, dir.xz), see = 1.0, t0, t1; vec2 q = o.xz - vec2(4.0, 0.0); float B = dot(q, dir.xz), D = B * B - A * (dot(q, q) - 121.0);
    if (D > 0.0) {
      t0 = max((-B - sqrt(D)) / A, 0.0); t1 = (-B + sqrt(D)) / A; if (dir.y > 0.0) t1 = min(t1, 17.0 / dir.y); float dt = max(t1 - t0, 0.0) / 48.0, t = t0 + dt * hash1(pixel);
      vec3 sunC = mix(vec3(2.6, 0.55, 0.12), vec3(3.3, 2.7, 2.0), up) * smoothstep(-0.10, 0.04, el), amb = mix(vec3(0.02, 0.028, 0.05), vec3(0.40, 0.47, 0.60), smoothstep(-0.12, 0.3, el)); float mu = max(dot(rd, real), 0.0);
      for (int i = 0; i < 48; i++) {
        vec3 p = o + dir * t; float n = cloudDens(p, 5);
        if (n > 0.01) {
          float sh = cloudDens(p + gSun * 0.7, 3) + 1.3 * cloudDens(p + gSun * 1.9, 2) + 1.2 * cloudDens(p + gSun * 3.6, 2);
          float dirt = 1.0 - smoothstep(2.0, 9.0, p.y); vec3 alb = mix(vec3(0.95), vec3(0.42, 0.34, 0.28), dirt);
          vec3 l = alb * (sunC * (exp(-1.5 * sh) * (0.75 + 1.8 * pow(mu, 6.0)) + 0.16 * exp(-0.35 * sh)) + amb * (0.35 + 0.05 * p.y));
          l += vec3(1.7, 0.42, 0.06) * exp(-p.y * 0.55) * (0.5 + 0.9 * gNight) * (0.5 + n);   // the fire lights it from below
          float a = 1.0 - exp(-n * dt * 2.6); k += see * a * l; see *= 1.0 - a; if (see < 0.02) break;
        }
        t += dt;
      }
    }
    sky = sky * see + mix(airLight(rd, real, T) , k, 0.90) * (1.0 - see) * 1.0;
    float a = atan(rd.z, rd.x) * 6.0; vec3 hz = airLight(normalize(vec3(rd.x, 0.05, rd.z)), real, T);
    for (int i = 0; i < 3; i++) { float j = float(i), h = 0.085 - 0.03 * j + 0.05 * (noise2(vec2(a * (0.7 + 0.3 * j) + 9.0 * j, j)) - 0.4) + 0.006 * noise2(vec2(a * 7.0, j)); sky = mix(sky, mix(hz * 0.75, skyLight() * 0.14, 0.35 + 0.25 * j), smoothstep(0.0, 0.004, h - rd.y)); }
    c = sky;
  }
  c = todayFire(c, ro, rd, d); c = todaySmoke(c, ro, rd, d); c = todayEmbers(c, ro, rd, d);
  colour = vec4(toneMap(c), 1.0);
}
