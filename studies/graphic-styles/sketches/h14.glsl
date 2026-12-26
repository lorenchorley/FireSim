// view: ground
// H14 Burning bark, close to a trunk: strips curl away from the wood, burn from below, tear off and fly away.
const vec2 AXIS = vec2(9.85, 0.12);
const float R = 0.50, N = 14.0;
// The strip nearest to a point. y: height above the camera's ground. Gives the distance to it, how far down
// the strip the point is (0 fixed end, 1 free end) and how much of it is burnt away (1 all).
float strip(float ang, float r, float y, out float down, out float gone, out float seed, out float a) {
  float k = floor(ang / 6.2832 * N); a = (ang - (k + 0.5) * 6.2832 / N) * r; float row = y / 1.25 + 0.37 * k; seed = hash1(vec2(mod(k, N), floor(row)));
  float life = fract(uTime / 12.0 + seed), curl = smoothstep(0.0, 0.5, life); down = 1.0 - fract(row); gone = 1.15 * smoothstep(0.30, 0.85, life);
  float off = 0.012 + (0.10 + 0.34 * fract(seed * 7.0)) * curl * down * down * (1.0 + 0.12 * sin(uTime * 3.0 + seed * 40.0 + down * 3.0));
  float w = (0.074 - 0.045 * down) * (0.55 + 0.45 * smoothstep(0.0, 0.2, down)) * (0.7 + 0.6 * fract(seed * 13.0)) * (0.65 + 0.4 * n1(vec3(y * 9.0, seed * 50.0, 0.0)) + 0.35 * n1(vec3(y * 37.0, seed * 50.0, sign(a) * 3.0 + 4.0)));
  vec2 q = abs(vec2(a - 0.10 * (fract(seed * 5.0) - 0.5) * down * curl, r - R - off - 0.25 * curl * a * a / 0.1)) - vec2(w, 0.006);
  return max(length(max(q, 0.0)) + min(max(q.x, q.y), 0.0), (down - 1.02 + gone + 0.07 * n1(vec3(a * 60.0, seed * 90.0, 2.0)) + 1.6 * abs(a) * step(gone, 0.02)) * 1.25);
}
float charEdge(float ang) { return 0.45 + 0.13 * loopT() * (1.0 - smoothstep(10.5, 12.0, loopT())) + 0.55 * (n1(vec3(cos(ang) * 1.6, sin(ang) * 1.6, 5.0)) - 0.5) + 0.30 * n1(vec3(ang * 5.0, 1.0, 2.0)); }
void mainImage(out vec4 colour, in vec2 pixel) {
  vec3 ro, rd; float d; camera(pixel, ro, rd); float y0 = ground(AXIS), down, gone, seed, aa;
  vec3 c = kept(pixel); d = 60.0;
  vec2 q = ro.xz - AXIS; float A = dot(rd.xz, rd.xz), B = dot(q, rd.xz), D = B * B - A * (dot(q, q) - 1.1), wood = B * B - A * (dot(q, q) - R * R);
  if (D > 0.0) {
    float t0 = (-B - sqrt(D)) / A, t1 = (-B + sqrt(D)) / A, t = t0, hit = -1.0, tw = wood > 0.0 ? (-B - sqrt(wood)) / A : 1e3;
    for (int i = 0; i < 46; i++) {                  // strips
      vec3 p = ro + rd * t; vec2 v = p.xz - AXIS; float e = strip(atan(v.y, v.x), length(v), p.y - y0, down, gone, seed, aa);
      if (e < 0.003) { hit = t; break; }
      t += clamp(e * 0.55, 0.006, 0.09); if (t > min(t1, tw)) break;
    }
    if (hit > 0.0 || tw < 1e3) {
      d = hit > 0.0 ? hit : tw; vec3 p = ro + rd * d; vec2 v = p.xz - AXIS; float ang = atan(v.y, v.x), y = p.y - y0, f = n4(vec3(ang * 3.0, y * 0.45, 1.0)), g = n1(vec3(ang * 26.0, y * 3.0, 7.0)), edge = y - charEdge(ang) + 0.25 * (f - 0.5);
      vec3 n = normalize(vec3(v.x, 0.0, v.y) + 0.9 * vec3(g - 0.5, f - 0.5, 0.5 - g)), col; float ember = 0.0;
      if (hit > 0.0) {
        float b = 1.02 - gone - down;                // distance along the strip to the burning end
        col = mix(vec3(0.27, 0.12, 0.055), vec3(0.46, 0.27, 0.15), g) * (0.45 + 0.9 * f) * smoothstep(0.02, 0.32, b + 0.15 * (g - 0.5)); ember = (1.0 - smoothstep(0.0, 0.10, b + 0.05 * (g - 0.5))) * step(0.02, gone);
      } else {
        col = mix(vec3(0.62, 0.53, 0.42), vec3(0.42, 0.33, 0.26), smoothstep(0.42, 0.62, f)) * (0.7 + 0.5 * g);
        col *= 1.0 - 0.55 * (1.0 - smoothstep(0.12, 0.30, abs(fract(ang / 6.2832 * N) - 0.5)));      // shade under the strips
        col = mix(vec3(0.018, 0.015, 0.014) * (0.5 + g), col, smoothstep(-0.05, 0.22, edge));
        ember = (1.0 - smoothstep(0.0, 0.05, abs(edge + 0.02))) * 0.8 + 0.7 * (1.0 - smoothstep(0.03, 0.16, cells(vec3(ang * 1.7, y * 1.3, 2.0)))) * (1.0 - smoothstep(-0.3, 0.0, edge)) * smoothstep(0.4, 0.6, f);
      }
      vec3 glow = vec3(1.0, 0.38, 0.09) * 1.5 * exp(-abs(edge - 0.25) * 1.7) * (0.8 + 0.3 * n1(vec3(uTime * 2.0, ang, y)));
      c = col * (sunLight() * max(dot(n, sunDir()), 0.0) + skyLight() * vec3(0.8, 0.65, 0.5) + vec3(0.12, 0.07, 0.035) + glow + 3.0 * keptLight(p, n)) + vec3(3.4, 0.75, 0.07) * ember;
    }
    // Flames on the edge of the burnt bark and on the ends of the strips.
    float dt = (min(t1, d) - t0) / 40.0, T = 1.0; vec3 L = vec3(0); t = t0 + dt * hash1(pixel);
    if (dt > 0.0) for (int i = 0; i < 40; i++) {
      vec3 p = ro + rd * t; vec2 v = p.xz - AXIS; float ang = atan(v.y, v.x), r = length(v), y = p.y - y0, e = charEdge(ang), h = y - e + 0.20, s = (r - R - 0.06 - 0.10 * h) * 9.0, tall = 1.15, k = 4.2; t += dt;
      strip(ang, r, y, down, gone, seed, aa); float z = down - 1.02 + gone;       // z: metres / 1.25 above the burning end is below 0
      if (gone > 0.06 && gone < 1.0 && r > R + 0.04 && z < 0.06) {
        float off = (0.10 + 0.34 * fract(seed * 7.0)) * (1.02 - gone) * (1.02 - gone);
        h = 0.07 - 1.25 * z; s = length(vec2((r - R - off - 0.08 * h) * 14.0, aa * 17.0)) + 1.5 * (1.0 - smoothstep(0.0, 0.16, h)); tall = min(0.62, 1.05 * (1.02 - gone)); k = 7.0;
      }
      if (h < 0.0 || h > tall * 1.3 || abs(s) > 2.0) continue;
      float heat, G = keptGas(s, h * k, ang * R * k, tall * k, heat), a = 1.0 - exp(-G * 12.0 * dt); L += T * a * keptHeat(heat * 0.86); T *= 1.0 - a;
    }
    c = c * T + L;
  }
  // Pieces that have torn off.
  for (int i = 0; i < 9; i++) {
    float k = float(i), sd = hash1(vec2(k, 3.0)), u = fract(uTime / 4.0 + sd), a = u * 4.0, turn = a * (1.5 + 2.0 * sd) + 6.0 * sd;
    vec3 b = vec3(AXIS.x + 0.2 + 0.75 * a + 0.1 * sin(a * 3.0 + k), y0 + 0.7 + 1.1 * hash1(vec2(k, 5.0)) + 0.75 * a - 0.10 * a * a, AXIS.y + (sd - 0.5) * 1.2 - 0.45 * a), to = b - ro; float t = dot(to, rd); if (t < 0.4 || t > d) continue;
    vec3 v = ro + rd * t - b; vec2 w = vec2(dot(v, normalize(vec3(-rd.z, 0.0, rd.x))), v.y); w = mat2(cos(turn), sin(turn), -sin(turn), cos(turn)) * w;
    float len = 0.07 + 0.09 * sd, thin = 0.018 * (0.35 + 0.65 * abs(sin(turn * 1.7))); w.y += 0.9 * (w.x * w.x) - 0.01;
    float e = max(abs(w.x) - len, abs(w.y) - thin), px = 1.2 * t / uRes.y, on = (1.0 - smoothstep(-px, px, e)) * smoothstep(0.0, 0.06, u) * (1.0 - smoothstep(0.85, 1.0, u)), hot = smoothstep(len * (0.45 + 0.5 * u), len * 1.05, abs(w.x) + 0.04 * n1(v * 40.0));
    c = mix(c, mix(vec3(0.06, 0.04, 0.03), vec3(3.2, 0.85, 0.10), hot), on); c += vec3(1.0, 0.30, 0.04) * 0.35 * exp(-max(e, 0.0) * 28.0) * (1.0 - u) * smoothstep(0.0, 0.06, u);
  }
  colour = vec4(toneMap(c), 1.0);
}
