import { describe, expect, it } from 'vitest';
import { lineFire } from '../testRun';
import { HELD, leanField, leanOf } from './flameLean';

const fire = lineFire();
/** The whole grid of the fire: 24 x 24 cells of 20 m. */
const PLACE = [90, -310, 480, 480] as const;
const flat = (): number => 0;
/** Ground that rises 1 m on each metre towards the east. */
const slope = (x: number): number => x;
const still = (_x: number, _y: number, out: number[]): void => void out.splice(0, 2, 0, 0);
const all = (v: number): Float32Array => new Float32Array(fire.arrivalTime.length).fill(v);

describe('leanField', () => {
  /** What:  flames on the two sides of a line lean towards each other when the simulated wind blows towards the line on both sides.
   *  Why:   two fronts that meet would lean the same way, although the simulated fire draws in the air from both sides (J4).
   *  ELI18: Air flows in from the left and from the right. The flames must lean to the middle. */
  it('leanField leans flames towards each other when the wind near the ground does so (J4)', () => {
    // Arrange
    const inwards = (x: number, _y: number, out: number[]): void => void out.splice(0, 2, x < 330 ? 7 : -7, 0);
    // Act
    const f = leanField(fire, undefined, PLACE, { local: true, gully: false }, [0, 0], inwards, flat);
    // Assert
    expect([f.data[0], f.data[(f.width - 1) * 2]]).toEqual([0.5, -0.5]);
  });

  /** What:  without J4 every flame leans with the mean wind.
   *  Why:   the switch would do nothing, or the picture without it would differ from today's lean.
   *  ELI18: The switch is off. All flames lean the same way. */
  it('leanField leans every flame with the mean wind when the local wind is not asked for (J4)', () => {
    // Arrange
    const [east, north] = leanOf(5, 3);
    // Act
    const f = leanField(fire, undefined, PLACE, { local: false, gully: false }, [5, 3], still, flat);
    // Assert
    expect(new Set(f.data)).toEqual(new Set([Math.fround(east), Math.fround(north)]));
  });

  /** What:  a flame that the model holds to the slope leans up the slope.
   *  Why:   fire in a gully would stand upright although the model lays it on the slope (J2).
   *  ELI18: The model says that the flame lies on the hill. The drawn flame must lean up the hill. */
  it('leanField leans a flame up the slope when the model holds it to the slope (J2)', () => {
    // Arrange
    const layers = { attach: all(1) };
    // Act
    const f = leanField(fire, layers, PLACE, { local: false, gully: true }, [0, 0], still, slope);
    // Assert
    expect([f.data[0], f.data[1]]).toEqual([Math.fround(HELD), 0]);
  });

  /** What:  in a gully where the model does not hold the flame, the slope changes nothing.
   *  Why:   the picture would show a gully fire that the simulation does not have (rule 2).
   *  ELI18: The gully alone is not enough. The model must say that the flame lies on it. */
  it('leanField ignores the slope when the ground is a gully but the model does not hold the flame to it (J2, rule 2)', () => {
    // Arrange
    const layers = { attach: all(0), trench: all(1) };
    // Act
    const f = leanField(fire, layers, PLACE, { local: false, gully: true }, [0, 0], still, slope);
    // Assert
    expect(f.most).toBe(0);
  });
});
