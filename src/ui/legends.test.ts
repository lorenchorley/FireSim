import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { legendFor as rendererLegend } from '../render/legends';
import { INTENSITY_CLASSES } from '../render/palette';
import { GLOSSARY } from './content';
import { fromExternalLegend, intensityMeaning, legendFor, type Legend } from './legends';

/** The classes of the intensity key as the 3-D map shows them: the renderer's colours and ranges, the UI's words. */
const shown = (): (Legend & { kind: 'classes' })['classes'] => {
  const l = fromExternalLegend(rendererLegend('intensity')!, legendFor('intensity'));
  if (l.kind !== 'classes') throw new Error('the intensity key has no classes');
  return l.classes;
};
/** The rows of the NSW RFS table of 2014 as our research copied them: intensity, words. */
const table = readFileSync(new URL('../../docs/research/10-firefighter-education.md', import.meta.url), 'utf8')
  .split('\n')
  .filter((l) => /^\s*\| [\d–+]+ \| [\d.–+]+ m \| [\d,–+]+ kW\/m \|/.test(l))
  .map((l) => l.split('|').map((c) => c.trim()))
  .map((c) => ({ intensity: c[3]!, words: c[4]! }));

describe('the words and limits of fireline intensity', () => {
  const rows = [
    { intensity: '50–500 kW/m', says: 'Offensive operations usually possible', at: 499, key: 'attack usually possible' },
    { intensity: '500–2,000 kW/m', says: 'too intense for direct attack', at: 500, key: 'too intense for direct attack' },
    { intensity: '2,000+ kW/m', says: 'Indirect attack recommended', at: 2000, key: 'indirect attack recommended' },
  ];
  for (const r of rows) {
    /**
     * What:  the words of the key at the start (or just below the end) of a row of the NSW RFS table of 2014, against that row.
     * Why:   the app could again allow direct attack on a fire that the table calls too intense.
     * ELI18: The table says what crews can do. The app must say the same.
     */
    it(`intensityMeaning says “${r.key}” when the intensity is ${r.at} kW/m and the table says it for ${r.intensity}`, () => {
      // Arrange
      const row = table.find((t) => t.intensity === r.intensity);
      // Act
      const words = intensityMeaning(r.at);
      // Assert
      expect({ table: row?.words.includes(r.says), words }).toEqual({ table: true, words: r.key });
    });
  }

  /**
   * What:  the words in Stats at the start of each colour class, against the words of the key on the map.
   * Why:   Stats and the map could give two different limits for one fire.
   * ELI18: Two screens speak about the same fire. They must use the same words.
   */
  it('intensityMeaning gives the words of the map key when the intensity is at the start of each colour class', () => {
    // Arrange
    const starts = INTENSITY_CLASSES.stops.map((s) => s.at);
    // Act
    const words = starts.map(intensityMeaning);
    // Assert
    expect(words).toEqual(shown().slice(0, starts.length).map((c) => c.note!.charAt(0).toLowerCase() + c.note!.slice(1)));
  });

  /**
   * What:  the two limits of attack in the word list.
   * Why:   Help could keep old limits after the key changed.
   * ELI18: The word list and the map key must give the same numbers.
   */
  it('the word list gives 500 and 2,000 kW/m as the limits when a person looks up Intensity', () => {
    // Arrange
    const entry = GLOSSARY.find((g) => g.term === 'Intensity');
    // Act
    const body = entry?.body;
    // Assert
    expect(body).toMatch(/Under about 500 kW\/m crews can usually attack.*Above that it is too intense for direct attack.*above about 2,000 kW\/m, indirect attack/);
  });
});
