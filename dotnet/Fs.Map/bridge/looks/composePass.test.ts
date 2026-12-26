import { describe, expect, it } from 'vitest';
import { composeText } from './composePass';

const SHARED = 'float shared(float a) { return a; }';
const count = (text: string, part: string): number => text.split(part).length - 1;

describe('composeText', () => {
  /** What:  a block of shader text that two looks use is in the pass once.
   *  Why:   the graphics card refuses a text with the same function twice, and no look would be drawn.
   *  ELI18: Two looks can share one part of the program. The program must hold this part only once. */
  it('composeText holds a shared block once when two looks use it', () => {
    // Arrange
    const pieces = [{ glsl: [SHARED, 'float a1;'], uniforms: {} }, { glsl: [SHARED, 'float b1;'], uniforms: {} }];
    // Act
    const text = composeText(pieces);
    // Assert
    expect(count(text, SHARED)).toBe(1);
  });

  /** What:  the joined picture for the camera keeps what is brighter than the screen.
   *  Why:   flames would be cut to white before the camera sees them: no glare, and a wrong exposure.
   *  ELI18: Flames are brighter than the screen can show. The camera must still get the full brightness. */
  it('composeText does not cut colours to the screen when the picture goes to the camera', () => {
    // Arrange
    const pieces = [{ glsl: 'vec3 cam(vec3 c, vec2 uv) { return c; }', uniforms: {}, finish: 'cam' }];
    // Act
    const text = composeText(pieces, 'join');
    // Assert
    expect(text).toContain('result = vec4(c, 1.0);');
  });
});
