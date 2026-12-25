/**
 * The two changes of the shader of src/render/terrainLayer.ts (frozen), made from outside:
 *  - the ground does not draw the replaced squares;
 *  - the cliff surface is drawn by the ground's own fragment shader with the surface's normal, so that light, night, fog,
 *    photo, fire, heat maps and vertical exaggeration are the same as on the ground.
 * Each change looks for a line of the ground's shader and throws when it is not there any more.
 */

function patch(source: string, anchor: string, change: (anchor: string) => string): string {
  if (!source.includes(anchor)) throw new Error(`The ground's shader has changed: "${anchor.trim()}" not found.`);
  return source.replace(anchor, () => change(anchor));
}

/** The ground's fragment shader that leaves the masked squares out. */
export function maskedGround(source: string): string {
  const head = 'uniform sampler2D uFsCliffMask; uniform vec4 uFsCliffXf; uniform float uFsCliffOn;\n';
  const withHead = patch(source, 'void main() {', (a) => head + a);
  // At the end, so that the derivatives of the lines before are taken in every pixel.
  return patch(
    withHead,
    'gl_FragColor = vec4(ldr, 1.0);',
    (a) => `if (uFsCliffOn > 0.5) {
    vec2 cm = (vLocal - uFsCliffXf.xy) / uFsCliffXf.zw;
    if (cm.x > 0.0 && cm.y > 0.0 && cm.x < 1.0 && cm.y < 1.0 && texture(uFsCliffMask, cm).r > 0.5) discard;
  }
  ${a}`,
  );
}

export const CLIFF_VERT = /* glsl */ `
uniform float uVex;
attribute float aRim;
attribute float aKind;
attribute float aSure;
varying vec2 vLocal;
varying float vZ;
varying float vDist;
varying vec3 vFsNormal;
varying float vFsRim;
varying float vFsKind;
varying vec3 vFsSure;
void main() {
  vec3 w = vec3(position.x, position.z * uVex, -position.y);
  vLocal = position.xy;
  vZ = position.z;
  vFsNormal = vec3(normal.x, normal.z / uVex, -normal.y);
  vFsRim = aRim / 255.0;
  vFsKind = aKind;
  // Grey: the terrain as it is. Blue, orange, purple: seen, partly seen, invented.
  vFsSure = aSure < 0.5 ? vec3(0.62) : aSure < 1.5 ? vec3(0.0, 0.447, 0.698) : aSure < 2.5 ? vec3(0.902, 0.624, 0.0) : vec3(0.8, 0.475, 0.655);
  vec4 mv = viewMatrix * vec4(w, 1.0);
  vDist = -mv.z;
  gl_Position = projectionMatrix * mv;
}
`;

/** The surface's fragment shader, from the ground's (compiled without the CLIFF define: its procedural ledges would mix with the photo's). */
export function surfaceFragment(ground: string): string {
  let s = patch(ground, 'void main() {', (a) => `varying vec3 vFsNormal; varying float vFsRim; varying float vFsKind; varying vec3 vFsSure; uniform float uFsByConfidence;\n${a}`);
  s = patch(s, 'vec3 n = normalize(vec3(-uVex * grad.x, 1.0, uVex * grad.y));', () => 'vec3 n = normalize(vFsNormal);');
  s = patch(s, 'float slope = length(grad);', () => 'float slope = length(n.xz) / max(abs(n.y) * uVex, 0.05);');
  s = patch(
    s,
    '// ── Land-use zones',
    (a) => `// ── The walls: sandstone where they are steep, plants and water where the reading of the photo names them.
  if (uPlainBase < 0.5) {
    float steepWall = smoothstep(0.7, 1.4, slope) * (1.0 - vFsRim);
    vec3 sand = mix(vec3(0.153, 0.115, 0.080), vec3(0.371, 0.287, 0.195), 0.4 + 0.6 * fsNoise(vec2(p.x + p.y, vZ * 4.0) / 30.0));
    vec3 face = vFsKind > 2.5 ? vec3(0.03, 0.07, 0.11) : vFsKind > 1.5 ? vec3(0.045, 0.075, 0.03) * (0.6 + 0.8 * fsNoise(p / 3.0 + vZ)) : sand * (0.9 + strataV + 0.12 * (fine - 0.5));
    base = mix(base, face, steepWall);
  }

  ${a}`,
  );
  return patch(
    s,
    '// ── Decals',
    (a) => `if (uFsByConfidence > 0.5) ldr = mix(ldr, vFsSure * (0.55 + 0.45 * max(dot(n, normalize(vec3(0.4, 0.8, 0.45))), 0.0)), 0.88);

  ${a}`,
  );
}
