// view: sky
// still: 6
// H19 Storm made by the fire: the cloud grows and darkens, glows softly from inside, and its rain dries before it lands.
// The glow swells and fades over seconds. It never flashes.
float grown() { return 0.5 - 0.5 * cos(uTime * PI / 6.0); }
float cloud(vec3 p) { // units of 100 m; the foot of the cloud is far behind the hill
  float top = 14.6 + 2.4 * grown(), h = p.y, head = smoothstep(5.0, 7.0, h), anvil = smoothstep(top - 4.6, top - 2.0, h), w = mix(mix(2.0 + 0.2 * h, 6.6, head), 10.5, anvil) * sqrt(clamp((top - h) / 1.6, 0.0, 1.0));
  float s = 1.0 - length(vec2(p.x - 0.18 * h - 3.0 * anvil, p.z)) / max(w, 0.1); if (s < -0.5 || h < 0.0) return 0.0;
  vec3 q = p * 0.42 + vec3(0.0, -0.10 * uTime, 0.0); float n = 1.0 - abs(2.0 * n4(q) - 1.0) * 1.9, m = n4(q * 2.9 + 3.0);
  return clamp((s * 1.5 + 0.55 * (n - 0.45) + 0.80 * (m - 0.5)) * 3.0, 0.0, 1.0);
}
float glowAt(float i) { float x = fract(uTime / 6.0 + 0.37 * i); return pow(max(sin(PI * clamp(x * 1.6, 0.0, 1.0)), 0.0), 2.0); } // up in 1.9 s, down in 1.9 s
void mainImage(out vec4 colour, in vec2 pixel) {
  gSunTint = mix(vec3(0.75, 0.62, 0.52), vec3(0.42, 0.36, 0.34), grown()); vec3 ro, rd; float d; camera(pixel, ro, rd);
  vec3 c = keptBase(ro, rd, d), sun = sunDir(); float dark = 0.5 + 0.35 * grown();
  if (d < 900.0) c *= mix(vec3(1.0), vec3(0.62, 0.66, 0.76), dark);
  else {
    c *= mix(vec3(1.0), vec3(0.55, 0.58, 0.64), dark * smoothstep(-0.02, 0.30, rd.y)); c = mix(c, vec3(0.36, 0.37, 0.39), 0.75 * dark * smoothstep(0.0, 0.25, rd.y));
    vec3 o = vec3(-8.6, 0.4, 15.6), L = vec3(0), g1 = vec3(1.5, 10.0, 3.5), g2 = vec3(5.5, 8.0, 4.5), g3 = vec3(-2.0, 7.4, 5.0); float A = dot(rd.xz, rd.xz), T = 1.0; vec2 q = o.xz - vec2(3.5, 0.0); float B = dot(q, rd.xz), D = B * B - A * (dot(q, q) - 170.0);
    float a1 = glowAt(0.0), a2 = glowAt(1.0), a3 = glowAt(2.0);
    if (D > 0.0) {
      float t = max((-B - sqrt(D)) / A, 0.0), t1 = min((-B + sqrt(D)) / A, 18.0 / max(rd.y, 0.01)), dt = max(t1 - t, 0.0) / 42.0; t += dt * keptJitter();
      for (int i = 0; i < 42; i++) {
        vec3 p = o + rd * t; float n = cloud(p);
        if (n > 0.01) {
          float sh = cloud(p + sun * 0.9) + 1.8 * cloud(p + sun * 2.6), low = 1.0 - smoothstep(3.0, 11.0, p.y), under = smoothstep(7.8, 5.2, p.y) * smoothstep(3.0, 5.0, p.y);
          vec3 l = mix(vec3(0.95, 0.94, 0.93), vec3(0.26, 0.23, 0.215), low) * (sunLight() * mix(0.75, 0.42, grown()) * (exp(-2.3 * sh) + 0.07 * exp(-0.4 * sh)) + vec3(0.46, 0.48, 0.52) * (0.035 + 0.016 * p.y) * (1.0 - 0.6 * under));
          l += vec3(1.5, 0.36, 0.05) * exp(-p.y * 0.75) * (0.4 + n);
          l += vec3(0.62, 0.66, 1.0) * 1.0 * (0.25 + 1.2 * n) * (a1 * exp(-0.20 * dot(p - g1, p - g1)) + a2 * exp(-0.24 * dot(p - g2, p - g2)) + 0.8 * a3 * exp(-0.30 * dot(p - g3, p - g3)));
          float a = 1.0 - exp(-n * dt * 2.4); L += T * a * l; T *= 1.0 - a; if (T < 0.02) break;
        }
        t += dt;
      }
    }
    // Rain under the cloud: grey veils that thin out and end in the air
    float t = (0.6 - o.z) / min(rd.z, -0.05); vec3 p = o + rd * t; float x = p.x + 0.25 * (6.6 - p.y), veil = n1(vec3(x * 0.9, 1.0, 2.0)) * smoothstep(2.0, 3.4, abs(p.x - 1.4)) * (1.0 - smoothstep(5.0, 7.0, abs(p.x - 1.4))), end = 0.9 + 2.4 * n1(vec3(x * 1.3, 5.0, 2.0));
    veil *= (0.55 + 0.45 * n1(vec3(x * 9.0, p.y * 0.35 + uTime * 1.3, 7.0))) * smoothstep(end, end + 1.8, p.y) * (1.0 - smoothstep(6.8, 8.4, p.y)) * (0.35 + 0.65 * grown());
    c = mix(c, vec3(0.10, 0.11, 0.13), 0.85 * clamp(veil * 3.4, 0.0, 1.0)); c = c * T + L;
    c = farHills(rd, c);
  }
  vec4 f = keptFire(ro, rd, d, 40); c = c * (1.0 - f.a) + f.rgb; f = keptSmoke(ro, rd, d, 26); c = c * (1.0 - f.a) + f.rgb;
  colour = vec4(toneMap(keptCamera(c, pixel)), 1.0);
}
