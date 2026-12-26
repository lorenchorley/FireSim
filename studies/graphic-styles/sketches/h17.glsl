// view: near
// H17 The morning after: low sun, black trunks, white shapes of ash where logs lay, last threads of smoke, islands of green.
bool island(vec2 p) { return noise2(p * 0.085 + 3.7) + 0.14 * (noise2(p * 0.9) - 0.5) + 0.06 * (noise2(p * 4.0) - 0.5) > 0.70; } // the fire went round these places
vec4 logAt(float i) { return i < 0.5 ? vec4(-9.6, 1.2, -7.6, 2.6) : i < 1.5 ? vec4(-7.2, -3.2, -5.6, -0.8) : i < 2.5 ? vec4(-10.4, -3.0, -8.4, -4.4) : i < 3.5 ? vec4(-3.4, 1.4, -1.0, 0.2) : vec4(-4.6, -8.0, -1.6, -7.2); }
void mainImage(out vec4 colour, in vec2 pixel) {
  gSun = normalize(vec3(0.22, 0.135, -0.97)); gSunTint = vec3(1.05, 0.72, 0.45); gGlow = 0.0; gAsh = 0.55;
  vec3 ro, rd, n; float depth; camera(pixel, ro, rd);
  float t = keptTrace(ro, rd), g = 0.0; depth = t > 0.0 ? t : 1000.0; vec3 c; vec4 hit = keptTrees(ro, rd, min(depth, 230.0), n);
  for (int i = 0; i < 4; i++) { // black trunks close by
    vec2 b = i == 0 ? vec2(-8.4, -5.4) : i == 1 ? vec2(-2.2, -3.6) : i == 2 ? vec2(-4.4, -11.5) : vec2(3.0, 0.8); float H = i == 1 ? 9.0 : i == 3 ? 3.2 : 7.5, best = hit.x > 0.0 ? hit.x : depth, was = best; vec3 o = ro - vec3(b.x, ground(b) - 0.2, b.y), f = vec3(0.12, 0.55 * H, 0.05), m = n;
    keptBranch(o, rd, vec3(0), f, 0.19, best, m); keptBranch(o, rd, f, vec3(0.5, H, -0.2), 0.11, best, m); keptBranch(o, rd, f, vec3(-0.9, 0.86 * H, 0.5), 0.06, best, m); keptBranch(o, rd, f * vec3(1.0, 1.3, 1.0), vec3(1.2, 0.95 * H, 0.6), 0.05, best, m);
    if (best < was) { hit = vec4(best, 2.0, 0.0, 0.0); n = normalize(m + 1e-4); }
  }
  if (hit.x > 0.0) {
    depth = hit.x; vec3 p = ro + rd * depth;
    if (hit.y > 1.5) { float a = n1(p * vec3(11.0, 3.0, 11.0)); c = vec3(0.035, 0.031, 0.030) * (0.5 + a) * (skyLight() * 1.2 + sunLight() * max(dot(n, sunDir()) * 0.8 + 0.2, 0.0)); c += sunLight() * 0.05 * pow(1.0 - abs(dot(n, rd)), 3.0) * step(0.0, dot(n, sunDir())); }
    else { vec2 base; float H; treeAt(treeCell(hit.z), base, H); gFront = island(base) ? -90.0 : 60.0; c = keptShadeTree(p, hit, n); }
    c = haze(c, depth, rd);
  } else if (t > 0.0) {
    vec3 p = ro + rd * t; bool green = island(p.xz); gFront = green ? -90.0 : 60.0; c = keptShadeGround(p, t);
    if (green && groundNormal(p.xz).y > 0.85) c *= vec3(0.50, 0.70, 0.40) * (0.65 + 0.7 * n1(vec3(p.x * 19.0, 2.0, p.z * 9.0)));
    else for (int i = 0; i < 5; i++) { // a log that burnt away leaves its own shape in white
      vec4 l = logAt(float(i)); vec2 ba = l.zw - l.xy, pa = p.xz - l.xy; float k = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0), q = length(pa - ba * k) + 0.16 * (n1(p * 6.0) - 0.5) + 0.10 * (n1(p * 17.0) - 0.5);
      c = mix(c, vec3(0.60, 0.58, 0.56) * (0.65 + 0.5 * n1(p * 23.0)) * (sunLight() * 0.24 + skyLight()), 0.9 * (1.0 - smoothstep(0.19, 0.34, q)));
      c = mix(c, c * 0.45, smoothstep(0.30, 0.37, q) * (1.0 - smoothstep(0.37, 0.7, q)));
    }
    c = haze(c, t, rd);
  } else c = farHills(rd, keptSky(rd));
  float mu = max(dot(rd, sunDir()), 0.0); vec3 lit = vec3(1.0, 0.66, 0.40) * (0.42 + 1.0 * pow(mu, 5.0));
  c = mix(c, lit, (1.0 - exp(-min(depth, 160.0) * 0.0085)) * (1.0 - smoothstep(0.02, 0.24, rd.y)) * (0.55 + 0.6 * n4(vec3(rd.x * 3.0 + uTime * 0.03, rd.y * 14.0, rd.z * 3.0)))); // thin haze that lies in the low places
  for (int i = 0; i < 7; i++) { // last threads of smoke, bright against the sun
    float k = float(i); vec4 l = logAt(k); vec2 b = i < 5 ? mix(l.xy, l.zw, 0.3 + 0.4 * hash1(vec2(k, 4.0))) : vec2(3.0 + 5.0 * (k - 5.0), -14.0 - 4.0 * (k - 5.0)), to = b - ro.xz; float d = length(to); vec2 w = to / d; float dn = dot(rd.xz, w); if (dn < 0.2) continue;
    float tt = d / dn; if (tt > depth + 0.4) continue; vec3 q = ro + rd * tt; float h = q.y - ground(b); if (h < 0.0 || h > 9.0) continue;
    float x = dot(q.xz - b, vec2(-w.y, w.x)), wd = 0.035 + 0.055 * h, bend = 0.035 * h * h + 0.26 * h * (n1(vec3(k * 7.0, h * 0.55 - uTime * 0.55, uTime * 0.07)) - 0.5), u = (x - bend) / wd;
    c = mix(c, lit * 1.25, clamp(0.42 * exp(-u * u) * (0.35 + 0.9 * n1(vec3(u * 1.2 + k, h * 1.1 - uTime * 0.9, k))) * smoothstep(0.0, 0.3, h) * (1.0 - smoothstep(3.0, 9.0, h)), 0.0, 1.0));
  }
  vec2 e = (2.0 * pixel - uRes) / uRes.y; colour = vec4(toneMap(c * (1.0 - 0.22 * dot(e * vec2(0.5, 0.75), e * vec2(0.5, 0.75)))), 1.0);
}
