/**
 * Every graphical look of the plan (docs/plans/dotnet/GRAPHICS.md): one switch each. A look changes the drawing only, never the
 * fire. `built` says that the application can draw it now; `style` says that only one of the looks with this word is drawn.
 * The same list, with its place in Settings, is in MapLooks.cs: keep the two alike (MapLooksTests.cs compares them).
 */
// prettier-ignore
export type LookId =
  | 'g4' | 'h5' | 'g3' | 'g2' | 'h1' | 'h2' | 'h3' | 'h4' | 'j1' | 'j2' | 'j4'
  | 'g9' | 'h10' | 'g8' | 'g10' | 'h6' | 'h7' | 'j5' | 'j7' | 'g12' | 'g13' | 'h11'
  | 'h13' | 'j8' | 'j9' | 'j10' | 'g15' | 'g16' | 'g17' | 'g18' | 'h15' | 'h16' | 'h17'
  | 'h18' | 'j11' | 'j12' | 'j13' | 'j15' | 'g5' | 'g19' | 'h8' | 'h9' | 'h19' | 'j3'
  | 'j6' | 'j16' | 'j17' | 'g6' | 'g20' | 'h20' | 'j18' | 'j19' | 'j20' | 'k1' | 'k2';

export interface LookEntry {
  readonly id: LookId;
  readonly name: string;
  readonly built: boolean;
  readonly style?: 'flames' | 'smoke';
}

export const LOOKS: readonly LookEntry[] = [
  { id: 'g4', name: 'Flames with volume', built: true, style: 'flames' },
  { id: 'h5', name: 'Real flames, light version', built: true, style: 'flames' },
  { id: 'g3', name: 'Layered flames', built: true, style: 'flames' },
  { id: 'g2', name: 'Painted flames', built: true, style: 'flames' },
  { id: 'h1', name: 'Crown fire', built: true },
  { id: 'h2', name: 'Fire whirl', built: false },
  { id: 'h3', name: 'Flames that fit the plants', built: true },
  { id: 'h4', name: 'Flames behind dark smoke', built: true },
  { id: 'j1', name: 'Head, flanks and rear', built: true },
  { id: 'j2', name: 'Fire in a gully', built: true },
  { id: 'j4', name: 'Two fronts meet', built: true },
  { id: 'k1', name: 'Show the fire edge through smoke', built: true },
  { id: 'g9', name: 'Smoke with volume', built: true, style: 'smoke' },
  { id: 'h10', name: 'Real smoke, light version', built: true, style: 'smoke' },
  { id: 'g8', name: 'Soft smoke column', built: true, style: 'smoke' },
  { id: 'g10', name: 'Inside the smoke', built: true },
  { id: 'h6', name: 'Smoke that shows the fuel', built: true },
  { id: 'h7', name: 'Smoke in the valley', built: true },
  { id: 'j5', name: 'The long plume', built: true },
  { id: 'j7', name: 'Smoke under a lid', built: true },
  { id: 'g12', name: 'Glowing embers', built: true },
  { id: 'g13', name: 'Ember storm', built: true },
  { id: 'h11', name: 'Embers that fly far', built: true },
  { id: 'h13', name: 'Falling ash', built: false },
  { id: 'j8', name: 'Embers along the ground', built: true },
  { id: 'j9', name: 'Small fires join', built: true },
  { id: 'j10', name: 'Embers over the edge', built: true },
  { id: 'g15', name: 'Trees that burn', built: true },
  { id: 'k2', name: 'Local trees and shrubs', built: true },
  { id: 'g16', name: 'Burnt ground', built: true },
  { id: 'g17', name: 'Real ground and rock', built: true },
  { id: 'g18', name: 'Wind you can see', built: false },
  { id: 'h15', name: 'Leaves that dry before the fire', built: false },
  { id: 'h16', name: 'Fire at the cliff', built: true },
  { id: 'h17', name: 'The morning after', built: true },
  { id: 'h18', name: 'Wind in grass and trees', built: false },
  { id: 'j11', name: 'Four kinds of country', built: true },
  { id: 'j12', name: 'What the fire left', built: true },
  { id: 'j13', name: 'Rain on the burnt ground', built: true },
  { id: 'j15', name: 'Green creeks', built: true },
  { id: 'g5', name: 'Light from the fire', built: true },
  { id: 'g19', name: 'Real sky, sun and haze', built: true },
  { id: 'h8', name: 'Sunbeams through smoke', built: true },
  { id: 'h9', name: 'Day turned to night', built: true },
  { id: 'h19', name: 'Storm made by the fire', built: false },
  { id: 'j3', name: 'The range at night', built: true },
  { id: 'j6', name: 'Copper light', built: true },
  { id: 'j16', name: 'Cliff country at sunset', built: false },
  { id: 'j17', name: 'The wind change', built: true },
  { id: 'g6', name: 'Hot air', built: true },
  { id: 'g20', name: 'Film camera', built: true },
  { id: 'h20', name: 'Heat camera', built: true },
  { id: 'j18', name: 'From the helicopter', built: true },
  { id: 'j19', name: 'Heat lens', built: true },
  { id: 'j20', name: 'Real picture with training lines', built: true },
];

/** Other ways to look at the map: opened on the map, one at a time. They are in no quality and in no "everything". */
export const VIEWS: ReadonlySet<LookId> = new Set<LookId>(['h20', 'j18', 'j19', 'j20']);

/** The known, built looks of a list, each once, in the order of the list; of two styles of one thing, the first. Anything else (an old preference) is left out. */
export function cleanLooks(ids: readonly unknown[] | null | undefined, list: readonly LookEntry[] = LOOKS): LookId[] {
  if (!Array.isArray(ids)) return [];
  const styles = new Set<string>();
  return list.filter((l) => {
    if (!l.built || !ids.includes(l.id) || (l.style && styles.has(l.style))) return false;
    if (l.style) styles.add(l.style);
    return true;
  }).map((l) => l.id);
}

/** One of the looks that draw the flames, or the smoke, in place of today's is on. */
export const hasStyle = (on: ReadonlySet<LookId>, style: 'flames' | 'smoke'): boolean => LOOKS.some((l) => l.style === style && on.has(l.id));
