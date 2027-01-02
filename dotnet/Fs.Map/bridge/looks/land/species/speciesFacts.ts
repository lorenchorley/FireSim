/**
 * What the map needs of the facts of the 20 species: where they grow, how high they get, and their colours. A copy of studies/plants
 * (species.json, and lookOf in looks.ts): the map does not carry their texts and sources. localPlants.test.ts compares the two.
 */
export interface SpeciesLook {
  roughA: string; roughB: string; smoothA: string; smoothB: string; mark: string;
  /** How strong the marks are on rough and on smooth bark; relief of the two (m). */
  marks: readonly [number, number]; relief: readonly [number, number];
  top: string; under: string; fresh: string; shoot: string; young: string; flower: string; flowerB: string; dead: string; gloss: number;
  /** Black up to this part of the height after a fire that took the crown. */
  black: number;
} // prettier-ignore

export interface SpeciesFacts {
  id: string;
  name: string;
  /** The named places of the application where the sources have it. */
  areas: readonly string[];
  /** Lowest usual height and the most reported (m). */
  least: number;
  most: number;
  look: SpeciesLook;
}

// prettier-ignore
export const SPECIES_FACTS: readonly SpeciesFacts[] = [
  { id: 'T1', name: 'Blue Mountains ash', areas: ['Katoomba', 'Blackheath', 'Gospers Mountain'], least: 20, most: 40,
    look: { roughA: '#7d766c', roughB: '#a3998c', smoothA: '#f3ecd6', smoothB: '#b9b3a4', mark: '#d8c48e', marks: [0, 0.5], relief: [0.03, 0.004], top: '#4f6f3a', under: '#4f6f3a', fresh: '#8fa79a', shoot: '#7b978e', young: '#7d7e5f', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.2 } },
  { id: 'T2', name: 'Sydney peppermint', areas: ['Katoomba', 'Blackheath', 'Gospers Mountain', 'Pigeon House Mountain'], least: 10, most: 20,
    look: { roughA: '#857d74', roughB: '#ada397', smoothA: '#efece4', smoothB: '#d8d4c8', mark: '#8d8a78', marks: [0, 0.1], relief: [0.03, 0.004], top: '#5f7758', under: '#5f7758', fresh: '#7f9a8e', shoot: '#6a8062', young: '#7d7d66', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.72 } },
  { id: 'T3', name: 'Silvertop ash', areas: ['Blackheath', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain'], least: 5, most: 35,
    look: { roughA: '#3d3733', roughB: '#5a524c', smoothA: '#f1eee2', smoothB: '#dcd8c8', mark: '#8d8a78', marks: [0, 0.1], relief: [0.09, 0.004], top: '#4c6b38', under: '#4c6b38', fresh: '#93a99f', shoot: '#5f7a50', young: '#7e7d61', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.72 } },
  { id: 'T4', name: 'Hard-leaved scribbly gum', areas: ['Blackheath', 'Gospers Mountain', 'Pigeon House Mountain'], least: 5, most: 20,
    look: { roughA: '#c9c8c0', roughB: '#fffffa', smoothA: '#efe6cc', smoothB: '#aba99f', mark: '#54341f', marks: [0.95, 0.95], relief: [0.03, 0.004], top: '#66795a', under: '#66795a', fresh: '#8aa097', shoot: '#566a49', young: '#84806b', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.4 } },
  { id: 'T5', name: 'Smooth-barked apple', areas: ['Mount Tomah', 'Gospers Mountain'], least: 15, most: 30,
    look: { roughA: '#b7a9a0', roughB: '#93857c', smoothA: '#cf9c88', smoothB: '#aba098', mark: '#a4684a', marks: [0.4, 0.4], relief: [0.012, 0.012], top: '#55763f', under: '#7f9468', fresh: '#a03c3a', shoot: '#5f8240', young: '#b0392f', flower: '#f4efd9', flowerB: '#868377', dead: '#a58a5c', gloss: 0.16, black: 0.6 } },
  { id: 'T6', name: 'Red bloodwood', areas: ['Katoomba', 'Gospers Mountain', 'Pigeon House Mountain'], least: 10, most: 35,
    look: { roughA: '#5f524a', roughB: '#927d6e', smoothA: '#a3603f', smoothB: '#6e5a4e', mark: '#45100c', marks: [0.9, 0.9], relief: [0.045, 0.045], top: '#3f6334', under: '#8fa27c', fresh: '#6d9250', shoot: '#567b42', young: '#6b7241', flower: '#f3ecd2', flowerB: '#868274', dead: '#a58a5c', gloss: 0.16, black: 1 } },
  { id: 'T7', name: 'Narrow-leaved stringybark', areas: ['Katoomba', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain'], least: 5, most: 20,
    look: { roughA: '#857c73', roughB: '#8a553e', smoothA: '#9a5f43', smoothB: '#83786d', mark: '#8d8a78', marks: [0, 0.1], relief: [0.06, 0.004], top: '#4a6b39', under: '#4a6b39', fresh: '#6a9446', shoot: '#5a8040', young: '#6e7640', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 1 } },
  { id: 'T8', name: 'Ribbon gum', areas: ['Katoomba', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain', 'Barrington Tops', 'Thredbo Valley'], least: 30, most: 90,
    look: { roughA: '#5f574e', roughB: '#7c7165', smoothA: '#f4efdf', smoothB: '#cfcabb', mark: '#8d8a78', marks: [0, 0.1], relief: [0.03, 0.004], top: '#5b7d42', under: '#5b7d42', fresh: '#7fa05a', shoot: '#6d8f4e', young: '#7c814a', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.3 } },
  { id: 'T9', name: 'Mountain blue gum', areas: ['Blackheath', 'Gospers Mountain'], least: 40, most: 75,
    look: { roughA: '#837a70', roughB: '#aa9f92', smoothA: '#ebe3c8', smoothB: '#bcc0be', mark: '#e3cb84', marks: [0, 0.45], relief: [0.03, 0.004], top: '#3f6636', under: '#86a07a', fresh: '#6d9a55', shoot: '#568046', young: '#6b7644', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 0.25 } },
  { id: 'T10', name: 'Snow gum', areas: ['Thredbo Valley'], least: 2, most: 7,
    look: { roughA: '#cfd0cb', roughB: '#ffffff', smoothA: '#f0e6c0', smoothB: '#92957c', mark: '#cf9a7c', marks: [0.6, 0.6], relief: [0.03, 0.004], top: '#5e7d5c', under: '#5e7d5c', fresh: '#8fa9a0', shoot: '#77937e', young: '#83846e', flower: '#fbf8ee', flowerB: '#8a8883', dead: '#a58a5c', gloss: 0.16, black: 0.16 } },
  { id: 'T11', name: 'Coachwood', areas: ['Katoomba', 'Gospers Mountain', 'Pigeon House Mountain'], least: 10, most: 40,
    look: { roughA: '#a9ada6', roughB: '#dce1d8', smoothA: '#787c75', smoothB: '#4e524c', mark: '#a0a69a', marks: [0.7, 0.7], relief: [0.012, 0.012], top: '#2f5a2c', under: '#7d9d6a', fresh: '#b0565c', shoot: '#5d8540', young: '#6d8f4a', flower: '#c9525a', flowerB: '#6f2d32', dead: '#a58a5c', gloss: 0.16, black: 0.7 } },
  { id: 'T12', name: 'Black cypress-pine', areas: ['Gospers Mountain', 'Warrumbungle Range'], least: 8, most: 20.25,
    look: { roughA: '#4a423b', roughB: '#5a4d43', smoothA: '#6b5c50', smoothB: '#4a423b', mark: '#8d8a78', marks: [0, 0.1], relief: [0.05, 0.05], top: '#2f4a2f', under: '#2f4a2f', fresh: '#596e46', shoot: '#2f4a2f', young: '#5d5b3c', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 1 } },
  { id: 'T13', name: 'Narrow-leaved ironbark', areas: ['Katoomba', 'Kanangra Walls', 'Gospers Mountain', 'Warrumbungle Range'], least: 10, most: 35,
    look: { roughA: '#2f2b2a', roughB: '#57504c', smoothA: '#4b4542', smoothB: '#2f2b2a', mark: '#5e1f16', marks: [0.5, 0.5], relief: [0.1, 0.1], top: '#6f8068', under: '#6f8068', fresh: '#8b9c84', shoot: '#5c6d53', young: '#888068', flower: '#efe6c4', flowerB: '#837f6c', dead: '#a58a5c', gloss: 0.16, black: 1 } },
  { id: 'T14', name: 'Black she-oak', areas: ['Katoomba', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain'], least: 5, most: 15,
    look: { roughA: '#4a433f', roughB: '#5a504a', smoothA: '#6a5f57', smoothB: '#4a433f', mark: '#8d8a78', marks: [0, 0.1], relief: [0.05, 0.05], top: '#4f5f45', under: '#4f5f45', fresh: '#6e7b54', shoot: '#5f6d4d', young: '#71684a', flower: '#8a4a2f', flowerB: '#4c291a', dead: '#6b5a4b', gloss: 0.16, black: 1 } },
  { id: 'T15', name: 'Old man banksia', areas: ['Blackheath', 'Mount Tomah', 'Gospers Mountain', 'Pigeon House Mountain'], least: 3, most: 16,
    look: { roughA: '#7f756d', roughB: '#9a8f86', smoothA: '#9a8f86', smoothB: '#7f756d', mark: '#8d8a78', marks: [0, 0.1], relief: [0.05, 0.05], top: '#3c5e33', under: '#8d9a72', fresh: '#627b48', shoot: '#4f6d3e', young: '#65683e', flower: '#cbc5a6', flowerB: '#777563', dead: '#8f8a82', gloss: 0.24, black: 1 } },
  { id: 'T16', name: 'Rough tree fern', areas: ['Katoomba', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain', 'Barrington Tops'], least: 2.5, most: 20,
    look: { roughA: '#3f322a', roughB: '#46362b', smoothA: '#6b4a33', smoothB: '#3f322a', mark: '#8d8a78', marks: [0, 0.1], relief: [0.04, 0.04], top: '#3f6b2f', under: '#7f9f62', fresh: '#8fb04a', shoot: '#678e3d', young: '#77803e', flower: '#efe6c4', flowerB: '#837f6c', dead: '#6b4a33', gloss: 0.16, black: 1 } },
  { id: 'T17', name: 'Grass tree', areas: ['Warrumbungle Range'], least: 1, most: 5,
    look: { roughA: '#2b2522', roughB: '#4a3a2e', smoothA: '#4a3a2e', smoothB: '#2b2522', mark: '#8d8a78', marks: [0, 0.1], relief: [0.03, 0.03], top: '#7f978c', under: '#7f978c', fresh: '#8dae8a', shoot: '#86a38b', young: '#8f9078', flower: '#cbb482', flowerB: '#735433', dead: '#b39a63', gloss: 0.16, black: 1 } },
  { id: 'T18', name: 'Waratah', areas: ['Katoomba', 'Blackheath', 'Gospers Mountain'], least: 2, most: 4,
    look: { roughA: '#6a6152', roughB: '#8a7e6b', smoothA: '#7a6f58', smoothB: '#6a6152', mark: '#8d8a78', marks: [0, 0], relief: [0.03, 0.004], top: '#3a5f34', under: '#6d8a58', fresh: '#617b49', shoot: '#4e6d3f', young: '#65683f', flower: '#c4142b', flowerB: '#6c0b18', dead: '#a58a5c', gloss: 0.24, black: 1 } },
  { id: 'T19', name: 'Blue Mountains mallee ash', areas: ['Katoomba', 'Blackheath', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain'], least: 2, most: 7,
    look: { roughA: '#a9a49b', roughB: '#dcd5ca', smoothA: '#dcc7b4', smoothB: '#a9a49b', mark: '#d8a48c', marks: [0.5, 0.5], relief: [0.03, 0.004], top: '#557a3a', under: '#557a3a', fresh: '#628a3f', shoot: '#4b6a34', young: '#7a8243', flower: '#f5f0dc', flowerB: '#878479', dead: '#a58a5c', gloss: 0.42, black: 1 } },
  { id: 'T20', name: 'Heath-leaved banksia', areas: ['Blackheath', 'Kanangra Walls', 'Gospers Mountain', 'Pigeon House Mountain'], least: 1, most: 7,
    look: { roughA: '#7a7067', roughB: '#9f9286', smoothA: '#8c8278', smoothB: '#7a7067', mark: '#8d8a78', marks: [0, 0.1], relief: [0.03, 0.004], top: '#456a3a', under: '#6f8260', fresh: '#6f8f3c', shoot: '#4c6836', young: '#82883b', flower: '#d9772b', flowerB: '#774118', dead: '#a58a5c', gloss: 0.16, black: 1 } },
];
