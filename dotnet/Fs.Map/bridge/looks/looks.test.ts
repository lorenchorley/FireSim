import { describe, expect, it } from 'vitest';
import { composeText } from './composePass';
import { cleanLooks } from './looks';

describe('cleanLooks', () => {
  /** What:  only looks that can be drawn stay in the list.
   *  Why:   an old or damaged preference could switch on something that does not exist.
   *  ELI18: The saved list can hold wrong names. The program keeps only the names that it knows and can draw. */
  it('cleanLooks keeps only looks that are built when the saved list holds others', () => {
    // Arrange
    const saved = ['g9', 'g1', 'g4', 'g4', 7, 'no such look'];
    // Act
    const ids = cleanLooks(saved);
    // Assert
    expect(ids).toEqual(['g4', 'g9']);
  });
});

describe('composeText', () => {
  /** What:  the pieces are called in the fixed order: bend, surface, volume, picture.
   *  Why:   the blur of a camera could come before the smoke, and the smoke would look pasted on.
   *  ELI18: Each look adds one step to the picture. The steps have a fixed order. */
  it('composeText calls the pieces in the fixed order when two looks give them the other way round', () => {
    // Arrange
    const pieces = [
      { glsl: '', uniforms: {}, finish: 'aFinish', over: 'aOver' },
      { glsl: '', uniforms: {}, surface: 'bSurface', bend: 'bBend' },
    ];
    // Act
    const text = composeText(pieces);
    // Assert
    const order = ['bBend(', 'bSurface(', 'aOver(', 'aFinish('].map((f) => text.indexOf(f));
    expect(order).toEqual([...order].sort((a, b) => a - b));
  });
});
