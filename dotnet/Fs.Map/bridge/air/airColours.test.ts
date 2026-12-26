import { describe, expect, it } from 'vitest';
import { VISION_TYPES, deltaE, minPairDistance, simulateVision } from '../../../../src/render/colourVision';
import { INTENSITY_CLASSES, hexToRgb } from '../../../../src/render/palette';
import { DIFFERENCE, SECTION, STREAK } from './airColours';

const sets: [string, readonly string[]][] = [
  ['lines on the map', Object.values(STREAK)],
  ['section', SECTION],
  ['difference of two runs', DIFFERENCE],
];
const fire = INTENSITY_CLASSES.stops.map((s) => s.colour);

describe('airColours', () => {
  /** What:  the smallest distance between two colours of one key, for normal sight and for three kinds of colour blindness.
   *  Why:   about one man in twelve could not tell rising from sinking air.
   *  ELI18: Some people do not see all colours. They must still see that two colours of the key are different. */
  it.each(sets)('airColours keep the %s apart when the watcher is colour-blind', (_name, colours) => {
    // Arrange
    const limit = 10; // colourVision.ts: above 10 is easy to see

    // Act
    const worst = Math.min(...VISION_TYPES.map((v) => minPairDistance(colours, v)));

    // Assert
    expect(worst).toBeGreaterThan(limit);
  });

  /** What:  the smallest distance between a colour of the air views and a colour of the fire intensity key.
   *  Why:   air could be read as fire.
   *  ELI18: The colours of the air must not look like the colours of the fire. */
  it.each(sets)('airColours keep the %s away from the fire intensity key when seen with normal sight', (_name, colours) => {
    // Arrange
    const see = (hex: string) => simulateVision(hexToRgb(hex), 'normal');

    // Act
    const nearest = Math.min(...colours.flatMap((c) => fire.map((f) => deltaE(see(c), see(f)))));

    // Assert
    expect(nearest).toBeGreaterThan(30);
  });
});
