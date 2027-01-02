/**
 * The one change of the shader of src/render/terrainLayer.ts (frozen), made from outside: before the lighting, each drawn point
 * of a steep face looks itself up in the photo's marks, through the camera that was found. The geometry, the rock layers, the
 * cracks of the map's own wall, its rim and foot and the trees are not touched; where the marks are empty, nothing changes.
 * The change looks for a line of the ground's shader and throws when it is not there any more.
 */
const ANCHOR = '// ── Land-use zones';

const HEAD = /* glsl */ `
uniform sampler2D uFsMarks; uniform sampler2D uFsDepth;
uniform vec3 uFsEye, uFsRight, uFsDown, uFsForward;
uniform vec2 uFsFocal; // focal length in picture widths and heights
uniform float uFsShown, uFsBySight;
varying vec3 vFsBend; // how the moved wall turns the light (cliffRelief.ts); zero on the ground
`;

const BODY = /* glsl */ `// ── Marks of the photo on the walls (Fs.Map bridge/cliff).
  if (uFsShown > 0.5) {
    vec3 fsq = vec3(p, vZ) - uFsEye;
    float fsz = dot(fsq, uFsForward);
    vec2 fsuv = vec2(0.5) + uFsFocal * vec2(dot(fsq, uFsRight), dot(fsq, uFsDown)) / max(fsz, 1.0);
    float fsSteep = smoothstep(0.75, 1.3, slope);
    if (fsz > 1.0 && fsSteep > 0.0 && all(greaterThan(fsuv, vec2(0.0))) && all(lessThan(fsuv, vec2(1.0)))) {
      // The drawn wall is steeper than the 10 m ground that the camera was fitted on: a few tens of metres are allowed.
      float fsGround = textureLod(uFsDepth, fsuv, 0.0).r;
      vec2 fsOut = -grad / max(length(grad), 0.01);
      vec2 fsToEye = normalize(uFsEye.xy - p);
      float fsSeen = fsGround > 0.0 && abs(fsz - fsGround) < 70.0 + 0.04 * fsz ? smoothstep(-0.6, -0.2, dot(fsOut, fsToEye)) : 0.0;
      float fsw = fsSteep * fsSeen;
      vec4 fsm = textureLod(uFsMarks, fsuv, 0.0) * fsw;
      // Bush on a wall is clumps with rock between them: the rock layers stay to be seen.
      float fsClump = smoothstep(0.42, 0.62, 0.6 * fsNoise(vec2(p.x + p.y, vZ * 1.6) / 9.0) + 0.4 * fsNoise(vec2(p.x - p.y, vZ) / 2.5));
      // The shrubs stand there as plants (cliffRelief.ts): the paint only darkens the rock around them.
      base = mix(base, vec3(0.040, 0.066, 0.026) * (0.6 + 0.8 * fsNoise(p / 3.0 + vZ)), 0.35 * fsClump * fsm.b);
      base = mix(base, vec3(0.42, 0.50, 0.56), 0.9 * fsm.a);
      base *= 1.0 - 0.8 * fsm.r;
      base = mix(base, base * 1.8 + vec3(0.075, 0.052, 0.026), fsm.g);
      n = normalize(n + vFsBend);
      if (uFsBySight > 0.5) base = mix(base, vec3(0.80, 0.34, 0.0), 0.75 * fsw);
    }
  }

  `;

/** The vertex shader of the ground, with the turn of the moved wall handed on. The ground has no such attribute: it reads zero. */
export function movedGround(source: string): string {
  const at = 'vLocal = position.xy;';
  if (!source.includes(at) || !source.includes('uniform float uVex;')) throw new Error(`The ground's shader has changed: "${at}" not found.`);
  return source
    .replace('void main() {', () => 'attribute vec3 aFsBend; varying vec3 vFsBend;\nvoid main() {')
    .replace(at, () => `${at}\n  vFsBend = vec3(aFsBend.x, aFsBend.z / uVex, -aFsBend.y);`);
}

export function markedGround(source: string): string {
  for (const needed of ['void main() {', ANCHOR, 'vec3 n = normalize(', 'float slope = ', 'vec2 grad = ']) {
    if (!source.includes(needed)) throw new Error(`The ground's shader has changed: "${needed}" not found.`);
  }
  return source.replace('void main() {', () => `${HEAD}void main() {`).replace(ANCHOR, () => BODY + ANCHOR);
}
