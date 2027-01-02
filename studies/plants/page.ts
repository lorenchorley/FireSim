/** The page: a large view of one plant, the plants together, 20 cards with marks. One WebGL context; a picture is drawn only when something changed. */
import { formOf, limitOf, SPECIES, speciesMesh, speciesOf, wideOf, type PlantState } from '../../dotnet/Fs.Map/bridge/looks/land/species/speciesModels';
import { embersText, heightText, honest, lookOf, widthText, type Facts, type Reserve } from './looks';
import { PLACES, placeScene, rowScene, type PlaceName } from './places';
import { poleStep } from './things';
import { FOV, Viewer, type Eye, type Light, type Scene } from './viewer';

declare const __FACTS__: { species: Facts[]; reserve: Reserve[] };
type Props = Record<string, unknown>;
type V = [number, number, number];
const $ = <T extends HTMLElement = HTMLElement>(id: string): T => document.getElementById(id) as T;
const el = <K extends keyof HTMLElementTagNameMap>(tag: K, props: Props = {}, ...kids: (Node | string)[]): HTMLElementTagNameMap[K] => {
  const e = Object.assign(document.createElement(tag), props) as HTMLElementTagNameMap[K];
  e.append(...kids);
  return e;
};
const all = <T extends HTMLElement = HTMLElement>(query: string): NodeListOf<T> => document.querySelectorAll<T>(query);
const facts = __FACTS__.species.filter((f) => SPECIES.some((s) => s.id === f.id));
const byId = Object.fromEntries(facts.map((f) => [f.id, f]));
/** Everything that can be marked: the 20, then the reserve (R1 to R6). */
const marks = [...facts.map((f) => ({ id: f.id, name: f.name })), ...__FACTS__.reserve.map((r, i) => ({ id: `R${i + 1}`, name: r.name }))];
const still = matchMedia('(prefers-reduced-motion: reduce)');

// ---- marks: the same words and the same text as on the pages of the looks
const KEY = 'firesim-plants-choices';
const WORD = { keep: 'Keep', maybe: 'Maybe', no: 'No' } as const;
type Mark = keyof typeof WORD;
let choices: Record<string, Mark> = {};
try { choices = JSON.parse(localStorage.getItem(KEY) ?? '{}') ?? {}; } catch { /* no storage: the choices last as long as the page */ } // prettier-ignore
function paint(): void {
  const n = { keep: 0, maybe: 0, no: 0 };
  for (const f of facts) if (choices[f.id]! in n) n[choices[f.id]!]++;
  $('tally').textContent = `${n.keep} keep, ${n.maybe} maybe, ${n.no} no, ${facts.length - n.keep - n.maybe - n.no} still to choose`;
  all<HTMLInputElement>('.pick input').forEach((r) => (r.checked = choices[r.dataset.id!] === r.value));
  all('.card[data-id]').forEach((c) => (c.dataset.choice = choices[c.dataset.id!] ?? ''));
}
function save(): void {
  try { localStorage.setItem(KEY, JSON.stringify(choices)); } catch { /* see above */ } // prettier-ignore
  paint();
  if (mode === 'row' && $('only').ariaPressed === 'true') setMode('row');
}
let group = 0;
function picker(f: { id: string; name: string }): HTMLElement {
  const name = `c${group++}`;
  const set = el('fieldset', {}, el('legend', { textContent: `Your choice for ${f.name}` }));
  for (const v of Object.keys(WORD) as Mark[]) {
    const i = el('input', { type: 'radio', name, value: v });
    let was = false;
    i.dataset.id = f.id;
    i.addEventListener('change', () => { choices[f.id] = v; save(); }); // prettier-ignore
    i.addEventListener('pointerdown', () => { was = i.checked; }); // prettier-ignore
    i.addEventListener('keydown', () => { was = false; }); // prettier-ignore
    i.addEventListener('click', () => { if (was) { delete choices[f.id]; was = false; save(); } }); // a second press takes the choice away
    set.append(el('label', { className: 'pick' }, i, el('span', { textContent: WORD[v] })));
  }
  return set;
}
function asText(): string {
  const lines = ['My choices for the plants'];
  for (const v of ['keep', 'maybe', 'no', undefined] as const) {
    const l = marks.filter((f) => choices[f.id] === v);
    if (l.length) lines.push('', `${v ? WORD[v] : 'Not chosen yet'}:`, ...l.map((f) => `- ${f.id} ${f.name}`));
  }
  return lines.join('\n');
}
$('copy').addEventListener('click', async () => {
  const t = asText();
  const box = $<HTMLTextAreaElement>('text');
  $('copied').hidden = false;
  box.value = t;
  let ok = false;
  try { await navigator.clipboard.writeText(t); ok = true; } catch { box.select(); try { ok = document.execCommand('copy'); } catch { ok = false; } } // prettier-ignore
  $('note').textContent = ok ? 'Your choices are copied. Paste them where you want.' : 'The browser did not allow the copy. Take the text below.';
  $('note').scrollIntoView({ block: 'center' });
});

// ---- what is shown
type Mode = 'one' | 'row' | PlaceName;
type Part = 'whole' | 'bark' | 'leaves';
let mode: Mode = 'one';
let part: Part = 'whole';
let id = facts[0]!.id;
let shape = 0;
let state: PlantState = 'green';
let light: Light = 'day';
let scene: Scene;
let eye: Eye = { target: [0, 0, 0], yaw: 0, pitch: 0.06, dist: 10, turn: 0 };
/** Middle of the view in the plant, before it is turned. */
let local: V = [0, 0, 0];
let names: { id: string; x: number }[] = [];
let turning = !still.matches;
const canvas = $<HTMLCanvasElement>('stage');
let viewer: Viewer | null = null;
let sharp = Math.min(devicePixelRatio || 1, 1.5);

const sizeOf = (plant: string, sh: number): { wide: number; metres: number } => formOf(speciesOf(plant), sh);
function oneScene(plant: string, st: PlantState, sh: number): Scene {
  const s = sizeOf(plant, sh);
  const side = s.wide * 0.5 + Math.max(0.5, s.metres * 0.05);
  const step = poleStep(s.metres);
  return {
    plants: [{ id: plant, shape: sh, state: st, x: 0, y: -Math.min(0.09, s.metres * 0.006), z: 0, turn: 0, scale: 1, detail: 0 }],
    ground: { radius: Math.max(1.4, side + 0.9 + s.metres * 0.03), seed: speciesOf(plant).seed % 17, kind: 'slab', wet: /gull|moist|rainforest/i.test(byId[plant]!.where) ? 0.6 : 0 },
    person: [side + 0.1, 0, 0.2],
    pole: { at: [-side, 0, 0], high: Math.ceil(s.metres / step - 0.05) * step },
  };
}
/** Where to look for the bark and for the leaves: found in the mesh itself. */
function spot(plant: string, sh: number, st: PlantState, what: Part): { at: V; high: number } {
  const s = speciesOf(plant);
  const size = sizeOf(plant, sh);
  const m = speciesMesh(plant, { shape: sh, state: st });
  const wide = wideOf(s, sh, st);
  const p = (i: number): V => [m.pos[i * 3]! * wide, m.pos[i * 3 + 1]! * size.metres, m.pos[i * 3 + 2]! * wide];
  const count = m.pos.length / 3;
  let best = -1e9;
  let at: V = [0, size.metres * 0.5, 0];
  if (what === 'bark') {
    const border = s.bark.roughTo > 0 && s.bark.roughTo < 0.9;
    const y = border ? s.bark.roughTo * size.metres : Math.min(1.5, size.metres * 0.2);
    for (let i = 0; i < count; i++) if (m.mat[i * 4] === 0 && m.mat[i * 4 + 2]! < 0.24) {
      const q = p(i);
      const v = q[2] * 0.6 - Math.abs(q[1] - y) * 3 - Math.abs(q[0]) * 0.5;
      if (v > best) [best, at] = [v, q];
    } // prettier-ignore
    const thick = Math.max(0.1, formOf(s, sh).recipe.trunk * size.metres * 2);
    return { at: [at[0], Math.max(at[1], thick), at[2]], high: Math.min(4.5, Math.max(0.5, thick * (border ? 5.5 : 3.4))) };
  }
  const high = Math.min(2.8, Math.max(0.7, size.metres * 0.14));
  for (let i = 0; i < count; i++) if (m.mat[i * 4] === 1) {
    const q = p(i);
    const tile = Math.floor(m.uv[i * 2 + 1]! * 4) * 4 + Math.floor(m.uv[i * 2]! * 4);
    const flower = tile === 15 || (tile === 13 && s.recipe.maker === 'woody');
    const v = q[2] / size.wide - Math.abs(q[0]) / size.wide - 0.8 * Math.abs(q[1] / size.metres - 0.6) + (flower ? 0.5 : 0);
    if (v > best) [best, at] = [v, q];
  } // prettier-ignore
  return { at, high };
}
const back = (high: number): number => high / 2 / Math.tan(FOV / 2);
const shapeOfView = (): number => canvas.clientWidth / Math.max(1, canvas.clientHeight);
function aim(): void {
  const turn = eye.turn;
  if (mode === 'one') {
    const s = sizeOf(id, shape);
    if (part === 'whole') {
      const top = Math.max(s.metres, scene.pole!.high);
      local = [0, top * 0.47, 0];
      eye = { target: local, yaw: 0, pitch: 0.07, dist: back(Math.max(top * 1.2, ((scene.person![0] + 0.7) * 2.1) / shapeOfView())) + s.wide / 2, turn };
    } else {
      const x = spot(id, shape, state, part);
      local = x.at;
      eye = { target: local, yaw: 0, pitch: part === 'bark' ? 0.02 : 0.1, dist: back(Math.max(x.high, (x.high * 0.8) / shapeOfView())), turn: 0 };
    }
  } else if (mode !== 'row') {
    eye = { ...PLACES[mode].eye };
    local = [...eye.target];
    if (shapeOfView() < 1.1) eye.dist *= 1.15;
  }
}
function setMode(next: Mode): void {
  const same = next === mode;
  mode = next;
  names = [];
  if (mode === 'one') scene = oneScene(id, state, shape);
  else if (mode === 'row') {
    const marked = facts.filter((f) => choices[f.id] === 'keep' || choices[f.id] === 'maybe').map((f) => f.id);
    const only = $('only').ariaPressed === 'true' && marked.length > 0;
    const row = rowScene(only ? marked : facts.map((f) => f.id), state);
    scene = row.scene;
    names = row.at;
    if (!same || only) {
      const see = Math.max(row.high * 1.2, Math.min(row.wide / shapeOfView(), row.high * 1.7)) + row.high * 0.1;
      local = [Math.max(0, row.wide - see * shapeOfView()) / 2, see * 0.22, 0];
      eye = { target: local, yaw: 0, pitch: 0.045, dist: back(see), turn: 0 };
    }
  } else scene = placeScene(mode, state);
  if (mode !== 'row' && !same) aim();
  words();
  ask();
}
const SHOWN: Record<PlantState, (f: Facts) => string> = { green: (f) => f.tell, burnt: (f) => f.fire.after, brown: () => 'The fire stayed below the crown: its heat killed the leaves, they are brown and fall in the next weeks.', later: (f) => f.fire.after1year };
function words(): void {
  const f = byId[id]!;
  const one = mode === 'one';
  const label = formOf(speciesOf(id), shape).label;
  $('who').textContent = mode === 'one' ? `${f.id} ${f.name}${label ? `, ${label}` : ''}` : mode === 'row' ? 'All at true size, side by side' : PLACES[mode].title;
  $('whoLatin').textContent = one ? f.latin : '';
  $('whoText').textContent = one ? SHOWN[state](f) : mode === 'row' ? 'Smallest on the left. Pull the picture sideways to walk along the row. The person is 1.8 m.' : `In it: ${[...new Set(scene.plants.map((p) => byId[p.id]!.name))].join(', ')}. The places of the plants are decoration.`; // prettier-ignore
  $('whoHonest').textContent = one ? honest(f) : '';
  for (const [k, v] of Object.entries({ mode, part, shape: String(shape), state, light })) all(`[data-${k}]`).forEach((b) => (b.ariaPressed = String(b.dataset[k] === v)));
  for (const b of all('[data-shape]')) {
    const l = formOf(speciesOf(id), Number(b.dataset.shape)).label;
    b.textContent = `Shape ${Number(b.dataset.shape) + 1}${l ? `, ${l}` : ''}`;
  }
  $('turn').ariaPressed = String(turning);
  $('turn').textContent = turning ? 'Stop turning' : 'Turn slowly';
  all('.only-one').forEach((b) => (b.hidden = !one));
  $('only').hidden = mode !== 'row';
  $('turn').hidden = mode === 'row';
}

// ---- drawing on demand
let asked = false;
let seen = true;
let last = 0;
let slow = 0;
const ask = (): void => {
  if (asked || !viewer) return;
  asked = true;
  requestAnimationFrame(frame);
};
const move = (): boolean => turning && seen && !document.hidden && mode !== 'row' && (mode !== 'one' || part === 'whole');
function frame(now: number): void {
  asked = false;
  if (!viewer || !scene || viewer.gl.isContextLost()) return;
  const dt = Math.min(0.1, (now - last) / 1000);
  if (move() && !holding.size) {
    if (mode === 'one') eye.turn += dt * 0.22;
    else eye.yaw += dt * 0.05;
    // A slow computer gets a less sharp picture while it turns.
    slow = now - last > 45 ? slow + 1 : Math.max(0, slow - 1);
    if (slow > 12 && sharp > 0.7) { sharp *= 0.8; slow = 0; } // prettier-ignore
  }
  last = now;
  const w = Math.max(1, Math.round(canvas.clientWidth * sharp));
  const h = Math.max(1, Math.round(canvas.clientHeight * sharp));
  if (canvas.width !== w || canvas.height !== h) [canvas.width, canvas.height] = [w, h];
  const [c, s] = [Math.cos(eye.turn), Math.sin(eye.turn)];
  eye.target = [c * local[0] - s * local[2], local[1], s * local[0] + c * local[2]];
  viewer.draw(scene, eye, light, w, h);
  viewer.tidy();
  labels();
  document.documentElement.dataset.drawn = `${mode} ${id} ${viewer.drawn.triangles}`;
  $('cost').textContent = `${viewer.drawn.triangles.toLocaleString('en')} triangles`;
  if (move()) ask();
}
const tags = $('tags');
function labels(): void {
  const out: { t: string; at: [number, number] | null; c: string }[] = [];
  if (part === 'whole' || mode !== 'one') {
    const p = scene.pole;
    if (p) for (let y = poleStep(p.high); y <= p.high + 0.01; y += poleStep(p.high)) out.push({ t: `${y} m`, at: viewer!.onScreen([p.at[0], y, p.at[2]]), c: 'metre' });
    if (scene.person) out.push({ t: '1.8 m', at: viewer!.onScreen([scene.person[0], scene.person[1] + 1.95, scene.person[2]]), c: 'man' });
    for (const n of names) out.push({ t: byId[n.id]!.name, at: viewer!.onScreen([n.x, 0, 1.5]), c: 'plant' });
  }
  while (tags.children.length < out.length) tags.append(el('span'));
  while (tags.children.length > out.length) tags.lastChild!.remove();
  out.forEach((o, i) => {
    const s = tags.children[i] as HTMLElement;
    s.textContent = o.t;
    s.className = o.c;
    s.hidden = !o.at || o.at[0] < 0 || o.at[0] > 1 || o.at[1] < 0 || o.at[1] > 1;
    if (o.at) s.style.translate = `${o.at[0] * canvas.clientWidth}px ${o.at[1] * canvas.clientHeight}px`;
  });
}

// ---- hands
const holding = new Map<number, [number, number]>();
function zoom(f: number): void {
  eye.dist = Math.min(mode === 'one' ? sizeOf(id, shape).metres * 6 : 400, Math.max(0.35, eye.dist * f));
  ask();
}
function drag(dx: number, dy: number): void {
  if (mode === 'row') {
    const half = scene.ground.radius / 0.75 / 2;
    const metre = (eye.dist * 2 * Math.tan(FOV / 2)) / Math.max(1, canvas.clientHeight);
    local = [Math.min(half, Math.max(-half, local[0] - dx * metre)), local[1], 0];
  } else if (mode === 'one') eye.turn -= dx * 0.009;
  else eye.yaw -= dx * 0.006;
  eye.pitch = Math.min(1.2, Math.max(mode === 'one' ? -0.12 : 0.02, eye.pitch + dy * 0.005));
  ask();
}
canvas.addEventListener('pointerdown', (e) => {
  canvas.setPointerCapture(e.pointerId);
  holding.set(e.pointerId, [e.clientX, e.clientY]);
});
canvas.addEventListener('pointermove', (e) => {
  const p = holding.get(e.pointerId);
  if (!p) return;
  if (holding.size === 2) {
    const o = [...holding].find(([k]) => k !== e.pointerId)![1];
    zoom(Math.hypot(p[0] - o[0], p[1] - o[1]) / Math.max(10, Math.hypot(e.clientX - o[0], e.clientY - o[1])));
  } else drag(e.clientX - p[0], e.clientY - p[1]);
  holding.set(e.pointerId, [e.clientX, e.clientY]);
});
for (const t of ['pointerup', 'pointercancel', 'lostpointercapture'] as const) canvas.addEventListener(t, (e) => { holding.delete(e.pointerId); last = performance.now(); ask(); }); // prettier-ignore
// The wheel moves the page until the picture was pressed once.
canvas.addEventListener('wheel', (e) => { if (document.activeElement !== canvas) return; e.preventDefault(); zoom(Math.exp(e.deltaY * 0.0012)); }, { passive: false }); // prettier-ignore
canvas.addEventListener('keydown', (e) => {
  const k = { ArrowLeft: [-24, 0], ArrowRight: [24, 0], ArrowUp: [0, 24], ArrowDown: [0, -24] }[e.key];
  if (k) drag(k[0]!, k[1]!);
  else if (e.key === '+' || e.key === '=') zoom(0.85);
  else if (e.key === '-') zoom(1.18);
  else return;
  e.preventDefault();
});
const press = (button: HTMLElement, f: () => void): void => button.addEventListener('click', f);
const again = (): void => { scene = oneScene(id, state, shape); aim(); words(); ask(); }; // prettier-ignore
press($('near'), () => zoom(0.8));
press($('away'), () => zoom(1.25));
press($('turn'), () => { turning = !turning; last = performance.now(); words(); ask(); }); // prettier-ignore
press($('only'), () => { $('only').ariaPressed = String($('only').ariaPressed !== 'true'); setMode('row'); }); // prettier-ignore
const step = (n: number): void => show(facts[(facts.findIndex((f) => f.id === id) + n + facts.length) % facts.length]!.id);
press($('prev'), () => step(-1));
press($('next'), () => step(1));
all('[data-mode]').forEach((b) => press(b, () => setMode(b.dataset.mode as Mode)));
all('[data-part]').forEach((b) => press(b, () => { part = b.dataset.part as Part; if (part === 'leaves' && state === 'burnt') state = 'green'; again(); })); // prettier-ignore
all('[data-shape]').forEach((b) => press(b, () => { shape = Number(b.dataset.shape); again(); })); // prettier-ignore
all('[data-state]').forEach((b) => press(b, () => {
  state = b.dataset.state as PlantState;
  if (state === 'burnt' && part === 'leaves' && mode === 'one') { part = 'whole'; again(); } // prettier-ignore
  else setMode(mode);
})); // prettier-ignore
all('[data-light]').forEach((b) => press(b, () => { light = b.dataset.light as Light; words(); ask(); })); // prettier-ignore
function show(plant: string, to = false): void {
  id = plant;
  mode = 'one';
  names = [];
  again();
  $('whoPick').replaceChildren(picker(byId[id]!));
  paint();
  if (to) $('top').scrollIntoView({ behavior: still.matches ? 'auto' : 'smooth' });
}

// ---- cards
const BACK = { stem: 'green shoots from the trunk', base: 'shoots from the foot', crown: 'a new crown from the top', dead: 'it dies, seedlings follow' };
/** From the triangles of the close mesh, not measured. */
function cost(plant: string): string {
  const n = speciesMesh(plant).idx.length / 3;
  const word = (a: number, b: number): string => (n < a ? 'light' : n < b ? 'medium' : 'heavy');
  return `${word(1800, 3000)} on the computer, ${word(1000, 2300)} on the phone (${n.toLocaleString('en')} triangles near, ${(speciesMesh(plant, { detail: 1 }).idx.length / 3).toLocaleString('en')} farther away)`;
}
const links = (list: string[]): HTMLElement =>
  el('ul', {}, ...list.map((u) => {
    const m = /https?:\/\/\S+/.exec(u);
    return el('li', {}, m ? el('a', { href: m[0], target: '_blank', rel: 'noreferrer', textContent: u }) : u);
  })); // prettier-ignore
const line = (k: string, v: string): HTMLElement => el('div', {}, el('dt', { textContent: k }), el('dd', { textContent: v }));
const pictures = new Map<string, HTMLCanvasElement>();
function card(f: Facts): HTMLElement {
  const s = speciesOf(f.id);
  const picture = el('canvas', { width: 360, height: 400 });
  pictures.set(f.id, picture);
  const view = el('button', { type: 'button', className: 'view' }, picture, el('span', { className: 'tag', textContent: 'See it in 3-D' }));
  view.setAttribute('aria-label', `${f.name}: see it in 3-D`);
  press(view, () => show(f.id, true));
  const more = [
    f.bark && `Bark: ${f.bark.text}`,
    f.trunk && `Form: ${f.trunk.form}`,
    f.leaves && `Leaves: ${f.leaves.arrangement}.`,
    f.flowers && `Flowers: ${f.flowers.what} (${f.flowers.months}).`,
    `Embers: ${f.fire.embersWhy}`,
    `Return after fire: ${f.fire.return}`,
    `One year later: ${f.fire.after1year} (${f.fire.after1yearFrom ?? 'deduced'})`,
  ].filter((t): t is string => !!t);
  const c = el('article', { className: 'card' }, view, el('div', { className: 'body' },
    el('h3', {}, el('span', { className: 'num', textContent: f.id }), f.name),
    el('p', { className: 'latin', textContent: f.latin }),
    el('p', { className: 'tell', textContent: f.tell }),
    el('dl', {}, line('Height', heightText(f)), line('Crown', widthText(f)), line('Grows', `${f.areas?.length ? `${f.areas.join(', ')}. ` : ''}${f.where}`), line('Fire', `Embers: ${embersText(f)}. Afterwards: ${s.id === 'T8' ? 'shoots from the foot, thin ones on the trunk' : BACK[s.back]}.`), line('Cost', cost(f.id))),
    el('details', {}, el('summary', { textContent: 'More, and sources' }), ...more.map((t) => el('p', { textContent: t })), links(f.sources)),
    picker(f))); // prettier-ignore
  c.dataset.id = f.id;
  return c;
}
$('cards').append(...facts.map(card));
$('reserve').append(...__FACTS__.reserve.map((r, i) => el('li', {}, el('div', {}, el('h3', {}, el('span', { className: 'num', textContent: `R${i + 1}` }), r.name), el('p', { className: 'latin', textContent: r.latin }), el('p', { textContent: r.text }), el('p', { className: 'soft', textContent: `Grows: ${r.areas.join(', ')}.` }), el('details', {}, el('summary', { textContent: 'Sources' }), links(r.sources))), picker({ id: `R${i + 1}`, name: r.name })))); // prettier-ignore

/** The pictures of the cards, one after the other, when nothing else is to do. */
function drawCards(list: string[]): void {
  const next = list.shift();
  if (!next || !viewer) return;
  const c = pictures.get(next)!;
  const s = speciesOf(next);
  const high = Math.max(s.metres * 1.12, ((s.wide + 1.7) * 400) / 360);
  const sc = oneScene(next, 'green', 0);
  sc.pole = null;
  sc.person = [s.wide / 2 + 0.35, 0, 0.3];
  c.getContext('2d')!.putImageData(viewer.picture(sc, { target: [0.3, high * 0.45, 0], yaw: 0, pitch: 0.06, dist: back(high) + s.wide / 2, turn: 0.4 }, 'day', 360, 400), 0, 0);
  c.classList.add('ready');
  document.documentElement.dataset.cards = String(list.length);
  setTimeout(() => ('requestIdleCallback' in window ? requestIdleCallback(() => drawCards(list), { timeout: 400 }) : drawCards(list)), 30);
}

// ---- start
paint();
try {
  viewer = new Viewer(canvas, Object.fromEntries(facts.map((f) => [f.id, lookOf(f)])));
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); $('note').textContent = 'The graphics card stopped the 3-D view. Load the page again to restart it.'; }); // prettier-ignore
  new IntersectionObserver((l) => { seen = l[0]!.isIntersecting; last = performance.now(); ask(); }).observe(canvas); // prettier-ignore
  document.addEventListener('visibilitychange', () => { last = performance.now(); ask(); }); // prettier-ignore
  new ResizeObserver(() => { if (scene && !holding.size) { if (mode === 'one' && part === 'whole') aim(); ask(); } }).observe(canvas); // prettier-ignore
  show(id);
  document.documentElement.dataset.ready = String(Math.round(performance.now()));
  if (!location.hash.includes('nocards')) setTimeout(() => drawCards(facts.map((f) => f.id)), 250);
} catch (e) {
  $('note').textContent = `This browser cannot draw the plants: ${(e as Error).message}`;
  console.error(e);
}
still.addEventListener('change', (e) => { turning = !e.matches; words(); ask(); }); // prettier-ignore

/** For shots.mjs: one picture of any plant, without the page. */
Object.assign(window, {
  plants: {
    list: facts.map((f) => [f.id, f.name]),
    triangles: () => facts.map((f) => [f.id, f.name, speciesMesh(f.id).idx.length / 3, limitOf(speciesOf(f.id), 0), speciesMesh(f.id, { detail: 1 }).idx.length / 3, limitOf(speciesOf(f.id), 1)]),
    shot(plant: string, what: Part, st: PlantState, sh: number, li: Light, w: number, h: number, detail: 0 | 1 = 0, turn = 0): string {
      const sc = oneScene(plant, st, sh);
      const s = sizeOf(plant, sh);
      const top = Math.max(s.metres * 1.12, ((s.wide + 1.7) * h) / w);
      const x = what === 'whole' ? { at: [0.3, top * 0.45, 0] as V, high: top } : spot(plant, sh, st, what);
      sc.pole = null;
      sc.person = what === 'whole' ? [s.wide / 2 + 0.35, 0, 0.3] : null;
      sc.plants[0]!.detail = detail;
      const c = el('canvas', { width: w, height: h });
      c.getContext('2d')!.putImageData(viewer!.picture(sc, { target: x.at, yaw: 0, pitch: 0.05, dist: back(x.high) + (what === 'whole' ? s.wide / 2 : 0), turn }, li, w, h), 0, 0);
      return c.toDataURL('image/jpeg', 0.9);
    },
    setMode, show,
  },
}); // prettier-ignore
