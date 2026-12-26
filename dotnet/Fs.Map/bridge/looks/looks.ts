/**
 * The graphical looks that the owner chose (docs/plans/dotnet/GRAPHICS.md): one switch each. A look changes the drawing only,
 * never the fire. `built` says that the application can draw it now; the others are listed so that the choice is complete.
 * The same list is in MapLooks.cs: keep the two alike (MapLooksTests.cs compares them).
 */
export type LookId = 'g4' | 'g5' | 'g6' | 'g9' | 'g10' | 'g12' | 'g13' | 'g15' | 'g16' | 'g17' | 'g19' | 'g20' | 'h11' | 'j9';

export interface LookEntry {
  readonly id: LookId;
  readonly name: string;
  readonly built: boolean;
}

export const LOOKS: readonly LookEntry[] = [
  { id: 'g4', name: 'Flames with volume', built: true },
  { id: 'g5', name: 'Light from the fire', built: false },
  { id: 'g6', name: 'Hot air', built: false },
  { id: 'g9', name: 'Smoke with volume', built: true },
  { id: 'g10', name: 'Inside the smoke', built: false },
  { id: 'g12', name: 'Glowing embers', built: true },
  { id: 'g13', name: 'Ember storm', built: false },
  { id: 'g15', name: 'Trees that burn', built: false },
  { id: 'g16', name: 'Burnt ground', built: false },
  { id: 'g17', name: 'Real ground and rock', built: false },
  { id: 'g19', name: 'Real sky and storm cloud', built: false },
  { id: 'g20', name: 'Film camera', built: false },
  { id: 'h11', name: 'Embers that fly far', built: true },
  { id: 'j9', name: 'Small fires join', built: true },
];

/** The known, built looks of a list, each once, in the order of LOOKS. Anything else (an old preference) is left out. */
export function cleanLooks(ids: readonly unknown[] | null | undefined): LookId[] {
  if (!Array.isArray(ids)) return [];
  return LOOKS.filter((l) => l.built && ids.includes(l.id)).map((l) => l.id);
}
