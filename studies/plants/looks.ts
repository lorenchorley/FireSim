/** From the facts of species.json to the colours of a drawing. What a fact does not say gets a neutral value here, and only here. */
import type { Look } from './viewer';

type Pair = [number | null, number | null];
export interface Facts {
  id: string; name: string; latin: string; kind: string; areas: string[] | null; where: string;
  height: { usual: Pair; most: number | null }; crownWidth: Pair | null;
  trunk: { diameter: Pair | null; stems: number | Pair; form: string } | null;
  bark: { type: string; new: string | null; old: string | null; rough: string | null; roughTo: number | string | Pair | null; ribbons: boolean | null; text: string } | null;
  crown: { shape: string; open: number | null; firstBranch: number | null } | null;
  leaves: { top: string | null; under: string | null; new: string | null; hanging: boolean | null; arrangement: string } | null;
  flowers: { what: string; colour: string | null; months: string } | null;
  fire: { embers: string; embersWhy: string; after: string; return: string; after1year: string; after1yearFrom?: string };
  tell: string; sources: string[]; estimated?: string[]; notFound?: Record<string, string>; ownEstimate?: { crownWidth?: Pair; trunkDiameter?: Pair };
} // prettier-ignore
export interface Reserve { name: string; latin: string; kind: string; areas: string[]; text: string; sources: string[] } // prettier-ignore

const parts = (hex: string): number[] => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const hexOf = (c: number[]): string => '#' + c.map((v) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('');
const times = (hex: string, f: number): string => hexOf(parts(hex).map((v) => v * f));
const blend = (a: string, b: string, t: number): string => hexOf(parts(a).map((v, i) => v * (1 - t) + parts(b)[i]! * t));

/** What the drawing needs and the facts do not hold as a number: how strong marks and relief are, how far up the wood is black. */
const EXTRA: Record<string, Partial<Look>> = {
  T1: { black: 0.2, shoot: '#7b978e', mark: '#d8c48e', marks: [0, 0.5], relief: [0.03, 0.004] },
  T2: { black: 0.72, shoot: '#6a8062', relief: [0.03, 0.004] },
  T3: { black: 0.72, shoot: '#5f7a50', relief: [0.09, 0.004], roughB: '#5a524c' },
  T4: { black: 0.4, shoot: '#566a49', smoothA: '#efe6cc', smoothB: '#aba99f', mark: '#54341f', marks: [0.95, 0.95] },
  T5: { black: 0.6, shoot: '#5f8240', young: '#b0392f', smoothA: '#cf9c88', smoothB: '#aba098', roughB: '#93857c', mark: '#a4684a', marks: [0.4, 0.4], relief: [0.012, 0.012] },
  T6: { black: 1, roughA: '#5f524a', roughB: '#927d6e', mark: '#45100c', marks: [0.9, 0.9], relief: [0.045, 0.045] },
  T7: { black: 1, relief: [0.06, 0.004], roughA: '#857c73', roughB: '#8a553e' },
  T8: { black: 0.3 },
  T9: { black: 0.25, smoothA: '#ebe3c8', smoothB: '#bcc0be', mark: '#e3cb84', marks: [0, 0.45] },
  T10: { black: 0.16, smoothB: '#92957c', mark: '#cf9a7c', marks: [0.6, 0.6] },
  T11: { black: 0.7, shoot: '#5d8540', young: '#6d8f4a', smoothA: '#787c75', smoothB: '#4e524c', fresh: '#b0565c', mark: '#a0a69a', marks: [0.7, 0.7], relief: [0.012, 0.012] },
  T12: { black: 1, roughB: '#5a4d43', shoot: '#2f4a2f', relief: [0.05, 0.05] },
  T13: { black: 1, shoot: '#5c6d53', relief: [0.1, 0.1], roughB: '#57504c', mark: '#5e1f16', marks: [0.5, 0.5] },
  T14: { black: 1, roughB: '#5a504a', relief: [0.05, 0.05], dead: '#6b5a4b' },
  T15: { black: 1, relief: [0.05, 0.05], dead: '#8f8a82', flower: '#cbc5a6', gloss: 0.24 },
  T16: { black: 1, roughB: '#46362b', relief: [0.04, 0.04], dead: '#6b4a33' },
  T17: { black: 1, relief: [0.03, 0.03], dead: '#b39a63', flower: '#cbb482', flowerB: '#735433' },
  T18: { black: 1, marks: [0, 0], gloss: 0.24 },
  T19: { black: 1, shoot: '#4b6a34', fresh: '#628a3f', mark: '#d8a48c', marks: [0.5, 0.5], gloss: 0.42 },
  T20: { black: 1, shoot: '#4c6836', fresh: '#6f8f3c', under: '#6f8260' },
};

export function lookOf(f: Facts): Look {
  const b = f.bark;
  const l = f.leaves;
  const rough = b?.rough ?? b?.old ?? '#6f655b';
  const top = l?.top ?? '#4f6f3a';
  const fresh = l?.new ?? blend(top, '#a8b070', 0.35);
  // Shoots after a fire: between the young leaf of the facts and the grown one, and dull.
  const shoot = blend(fresh, top, 0.5);
  const flower = f.flowers?.colour ?? '#efe6c4';
  return {
    roughA: rough, roughB: b?.rough && b.new && !b.type.includes('smooth') && /string|furrow|iron|fissur|wart|fern|packed/.test(b.type) ? b.new : times(rough, 1.3),
    smoothA: b?.new ?? '#cfc6b4', smoothB: b?.old ?? '#a79f92', mark: '#8d8a78', marks: [0, 0.1], relief: [0.03, 0.004],
    top, under: l?.under ?? top, fresh, shoot, young: blend(shoot, '#a8573f', 0.25), flower, flowerB: times(flower, 0.55), dead: '#a58a5c', gloss: 0.16, black: 1, ...EXTRA[f.id],
  }; // prettier-ignore
}

export const span = (p: Pair, u: string): string => (p[0] == null || p[0] === p[1] ? `${p[1]} ${u}` : p[1] == null ? `${p[0]} ${u}` : `${p[0]} to ${p[1]} ${u}`);

export function heightText(f: Facts): string {
  const h = f.height;
  const low = f.notFound?.height?.includes('my estimate') ? `; ${h.usual[0]} m is estimated` : '';
  const spear = f.id === 'T17' ? ' (the trunk alone; leaves and spear stand above it)' : '';
  return `${span(h.usual, 'm')}${spear}${h.most && h.most !== h.usual[1] ? `, at most ${h.most} m` : ''}${low}`;
}
/** Width of the crown: from a source, or the estimate that the model was built with. */
export function widthText(f: Facts): string {
  if (f.crownWidth && f.crownWidth[0] != null) return `${span(f.crownWidth, 'm')} wide`;
  const own = f.ownEstimate?.crownWidth;
  return own ? `${span(own, 'm')} wide, estimated` : f.id === 'T16' ? '4 to 7 m wide, estimated' : 'not known';
}
/** Embers for which no source on the species was found. */
const NO_SOURCE = ['T11', 'T14', 'T15', 'T16', 'T17', 'T18', 'T20'];
export const embersText = (f: Facts): string => `${f.fire.embers}${NO_SOURCE.includes(f.id) ? ' (estimated)' : ''}`;
export const honest = (f: Facts): string =>
  `${NO_SOURCE.includes(f.id) ? 'Embers: estimated, no source on this species. ' : ''}The look after one year is ${f.fire.after1yearFrom?.startsWith('read (') ? 'read in a study' : 'mostly deduced from how the plant comes back'}.`;
