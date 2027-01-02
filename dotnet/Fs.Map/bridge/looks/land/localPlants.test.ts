import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { VegGroup, VEG_GROUP_COUNT } from '../../../../../src/render/vegetationPlacement';
import { lookOf, type Facts } from '../../../../../studies/plants/looks';
import { AREAS, areaOf, speciesAt, speciesIn } from './localPlants';
import { SPECIES_FACTS } from './species/speciesFacts';
import { SPECIES } from './species/speciesModels';

const facts = (JSON.parse(readFileSync(new URL('../../../../../studies/plants/species.json', import.meta.url), 'utf8')) as { species: Facts[] }).species;
const groups = Array.from({ length: VEG_GROUP_COUNT }, (_, g) => g as VegGroup);

/** Every species that can stand in a place, over all groups, damp and dry, and many heights of the ground and of the plant. */
function all(area: string | null, grounds = [100, 400, 700, 1000, 1300, 1700]): string[] {
  const list = speciesIn(area);
  const found = new Set<string>();
  for (const group of groups) for (const damp of [false, true]) for (const ground of grounds) for (const high of [0.5, 1, 1.5, 2.5, 4, 6, 9, 14, 19, 25, 35]) for (let c = 0; c < 40; c++) {
    const id = speciesAt(area, list, { group, damp, ground, high }, (c + 0.5) / 40);
    if (id !== null) found.add(id);
  } // prettier-ignore
  return [...found].sort((a, b) => Number(a.slice(1)) - Number(b.slice(1)));
}

describe('SPECIES_FACTS', () => {
  /** What:  names, places, heights and colours of the map are those of the facts.
   *  Why:   a plant would stand where no source has it, or have another colour than on the page where the owner chose it.
   *  ELI18: The map has a short copy of the facts. This test compares the copy with the facts. */
  it.each(facts.map((f) => [f.id, f] as const))('SPECIES_FACTS has the places, heights and colours of %s when it is compared with studies/plants (one source)', (id, f) => {
    // Arrange
    const want = { id, name: f.name, areas: f.areas, least: f.height.usual[0], most: f.height.most, look: lookOf(f) };
    // Act
    const have = SPECIES_FACTS.find((s) => s.id === id);
    // Assert
    expect(have).toEqual(want);
  });
});

describe('areaOf', () => {
  /** What:  the middle of each demo site of the application gets its own name.
   *  Why:   a map would have the plants of another place.
   *  ELI18: The application has nine places. The map must know in which one it is. */
  it('areaOf names all places of DemoSites.cs when it is asked for their middle (K2)', () => {
    // Arrange
    const text = readFileSync(new URL('../../../../Fs.Scenario/Data/DemoSites.cs', import.meta.url), 'utf8');
    const sites = [...text.matchAll(/Name = "([^"]+)".*?Lat = (-?[\d.]+), Lon = (-?[\d.]+)/g)].map((m) => ({ name: m[1]!, lat: Number(m[2]), lon: Number(m[3]) }));
    // Act
    const wrong = sites.filter((s) => !s.name.includes(areaOf(s) ?? '-'));
    // Assert
    expect([sites.length, wrong]).toEqual([AREAS.length, []]);
  });

  /** What:  a map far from every named place has no name.
   *  Why:   trees of the Blue Mountains would stand in a country where they do not grow.
   *  ELI18: No source says what grows there. The map then shows the general plants. */
  it.each([['Sydney coast', -33.9, 151.25], ['Melbourne', -37.8, 144.95], ['Perth', -31.95, 115.86]])('areaOf gives nothing when the map is at %s (K2)', (_, lat, lon) => {
    // Arrange
    const middle = { lat, lon };
    // Act
    const area = areaOf(middle);
    // Assert
    expect(area).toBeNull();
  });
});

describe('speciesAt', () => {
  /** What:  the list of what may stand in each named place.
   *  Why:   a plant would stand where it does not grow, or a chosen plant would never be seen.
   *  ELI18: Each place has its own list of plants. No other plant may stand there. */
  it.each([
    ['Katoomba', ['T1', 'T2', 'T6', 'T7', 'T8', 'T11', 'T13', 'T14', 'T16', 'T18', 'T19']],
    ['Blackheath', ['T1', 'T2', 'T3', 'T4', 'T9', 'T15', 'T18', 'T19', 'T20']],
    ['Mount Tomah', ['T5', 'T15']],
    ['Kanangra Walls', ['T3', 'T7', 'T8', 'T13', 'T14', 'T16', 'T19', 'T20']],
    ['Thredbo Valley', ['T8', 'T10']],
    ['Gospers Mountain', ['T1', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'T8', 'T9', 'T11', 'T12', 'T13', 'T14', 'T15', 'T16', 'T18', 'T19', 'T20']],
    ['Pigeon House Mountain', ['T2', 'T3', 'T4', 'T6', 'T7', 'T8', 'T11', 'T14', 'T15', 'T16', 'T19', 'T20']],
    ['Barrington Tops', ['T8', 'T16']],
    ['Warrumbungle Range', ['T12', 'T13', 'T17']],
  ])('speciesAt gives only the species of %s when every kind of ground is asked for (D60)', (area, want) => {
    // Arrange
    const place = area;
    // Act
    const have = all(place);
    // Assert
    expect(have).toEqual(want);
  });

  /** What:  every one of the 20 species can stand in at least one place.
   *  Why:   the owner wants to keep all of them; a wrong rule could hide one for ever.
   *  ELI18: Twenty plants were chosen. Each one must have a place on some map. */
  it('speciesAt has a place for each of the 20 species when all named places are asked (D60)', () => {
    // Arrange
    const places = AREAS.map((a) => a.name);
    // Act
    const found = new Set(places.flatMap((p) => all(p)));
    // Assert
    expect(found.size).toBe(SPECIES.length);
  });

  /** What:  a place that has no name keeps today's plants.
   *  Why:   the map would show species for which nobody has a source.
   *  ELI18: The program does not know this place. It shows the plants of before. */
  it('speciesAt gives no species when the place is not known (D60)', () => {
    // Arrange
    const place = null;
    // Act
    const have = all(place);
    // Assert
    expect(have).toEqual([]);
  });

  /** What:  the ironbark stands only in the deep valleys of the Blue Mountains.
   *  Why:   it is a tree of warm low ground: on the plateau it would be wrong.
   *  ELI18: This tree likes warm valleys. It must not stand on the high ground at Katoomba. */
  it('speciesAt keeps the ironbark off the plateau when the ground at Katoomba is 1,000 m high (D60)', () => {
    // Arrange
    const heights = [1000];
    // Act
    const have = all('Katoomba', heights);
    // Assert
    expect(have).not.toContain('T13');
  });

  /** What:  a plantation of pines keeps today's pines.
   *  Why:   rows of cypress or she-oak would look like a wrong forest for a fire in a plantation.
   *  ELI18: People planted these pines in rows. They stay pines. */
  it.each(AREAS.map((a) => a.name))('speciesAt leaves the pines of a plantation as they are when the place is %s (rule 2)', (area) => {
    // Arrange
    const list = speciesIn(area);
    // Act
    const ids = [0.01, 0.3, 0.6, 0.99].map((c) => speciesAt(area, list, { group: VegGroup.Conifer, damp: false, ground: 800, high: 12 }, c));
    // Assert
    expect(ids).toEqual([null, null, null, null]);
  });
});
