import { describe, expect, it } from 'vitest';
import { fingerprint, smokyAir } from '../testRun';
import { smokeFromAir } from '../volume/smokeField';
import { eyeLoss, groundLoss } from './smokeShade';

const UP = [0, 0, 1] as const;
/** The block of smoke of smokyAir stands over 450 to 650 m east and 350 to 550 m north, about 100 to 400 m high; the ground is at 600 m. */
const field = (): NonNullable<ReturnType<typeof smokeFromAir>> => smokeFromAir(smokyAir(), 600)!;

describe('groundLoss', () => {
  /** What:  under the smoke light is lost, and far beside it none.
   *  Why:   the dark would fall on the wrong place of the map.
   *  ELI18: Smoke is above one part of the ground. Only that part gets darker. */
  it('groundLoss takes light only under the smoke when the sun is overhead', () => {
    // Arrange
    const f = field();
    // Act
    const loss = groundLoss(f, UP);
    // Assert
    expect([loss[(4 * f.nx + 5) * 2]! > 0.5, loss[(1 * f.nx + 1) * 2]]).toEqual([true, 0]);
  });

  /** What:  with the sun in the west the shade lies east of the smoke.
   *  Why:   the shade would point towards the sun.
   *  ELI18: The sun is on the left. The shade must be on the right. */
  it('groundLoss puts the shade on the far side when the sun is low in the west', () => {
    // Arrange
    const f = field();
    const loss = groundLoss(f, [-0.8, 0, 0.6]);
    // Act
    const [west, east] = [loss[(4 * f.nx + 3) * 2]!, loss[(4 * f.nx + 8) * 2]!];
    // Assert
    expect(east).toBeGreaterThan(west + 0.2);
  });

  /** What:  the smoke picture has the same bytes before and after.
   *  Why:   a look would change what the next look or frame reads (rule 1).
   *  ELI18: This code only reads the smoke. It must not change it. */
  it('groundLoss leaves the smoke as it was when it reads it', () => {
    // Arrange
    const f = field();
    const before = fingerprint(f);
    // Act
    groundLoss(f, UP);
    // Assert
    expect(fingerprint(f)).toBe(before);
  });
});

describe('eyeLoss', () => {
  /** What:  an eye under the smoke loses the sun, an eye high over it does not.
   *  Why:   the whole picture would turn dark for a person who looks from outside.
   *  ELI18: You stand under the smoke: it is dark. You fly over the smoke: it is bright. */
  it('eyeLoss is zero for the sun when the eye is over the smoke', () => {
    // Arrange
    const f = field();
    // Act
    const [under, over] = [eyeLoss(f, [550, 450, 602], UP).sun, eyeLoss(f, [550, 450, 2500], UP).sun];
    // Assert
    expect([under > 0.5, over]).toEqual([true, 0]);
  });
});
