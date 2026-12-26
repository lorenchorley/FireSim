/// <reference types="vite/client" />
/**
 * What the Razor screens of the air slice, the layers, the wind panels and the legends need from the map and from the page:
 * the renderer's catalog and legends (src/render), the air-slice side view (src/ui/screens/sim/slicePanel.ts, a canvas that
 * stays here), and the few things only the page can do (poll the wind glyphs, watch visibility, scroll, fit tiles).
 */
import type { SceneViewApi } from '../../../src/render/api';
import { canopyCodeLegend, type CanopyCode } from '../../../src/render/canopyStyle';
import { fireCentroid } from '../../../src/render/fields';
import { DIMENSION_HELP, LAYER_CATALOG, LAYER_GROUPS, LAYER_GROUP_BLURBS, availabilityContext, layerDimension, layerFactsOfDatasets, type AvailabilityContext, type LayerScenario } from '../../../src/render/layerCatalog';
import { crossSectionLegend, legendFor, sliceLegend, windGlyphLegend, windLegend } from '../../../src/render/legends';
import { placesLegend, type PlacesLayerId } from '../../../src/render/placesLegend';
import {
  DIAGNOSED_SECTION_NOTE,
  DIAGNOSED_STREAKS_NOTE,
  SWITCHING_ANNOUNCEMENT,
  SWITCHING_NOTE,
  USE_3D_LABEL,
  effectiveSliceField,
  sectionColouring,
  sectionCompass,
  sliceAirOf,
  sliceFieldStatuses,
} from '../../../src/render/sliceFields';
import type { LayerState, OverlayKind } from '../../../src/render/layers';
import { SLICE_FIELDS, type SliceFieldId, type SliceKind, type SliceProbePos, type SliceSpeedUnit, type SliceUpdate } from '../../../src/render/slice/types';
import { createSlicePanel } from '../../../src/ui/screens/sim/slicePanel';
import type { SlicePanelController } from '../../../src/ui/screens/sim/sliceTypes';
import { sliceMarkElement } from '../../../src/ui/screens/sim/sliceTool';
import { sliceAnnotationMarks, type SliceMark } from '../../../src/ui/screens/sim/sliceToolModel';

/** A .NET object the bridge calls back (DotNetObjectReference). */
interface DotNet {
  invokeMethodAsync(method: string, ...args: unknown[]): Promise<unknown>;
}

// The frames carry plain objects of the shapes of src/core/types.ts.
/* eslint-disable @typescript-eslint/no-explicit-any */
type Any = any;

/** A value as JSON can carry it back to .NET: typed arrays and functions left out. */
function plain(v: unknown): unknown {
  if (v === undefined || v === null) return null;
  return JSON.parse(JSON.stringify(v, (_k, x) => (ArrayBuffer.isView(x) || typeof x === 'function' ? undefined : (x as unknown))));
}

const call = (dotnet: DotNet, method: string, ...args: unknown[]): void => void dotnet.invokeMethodAsync(method, ...args).catch(() => {});

/** What the screen knows about the run; the scenario's own facts are read here. */
export interface CatalogFacts {
  hasFire: boolean;
  has3dAtmosphere: boolean;
  hasAirWind: boolean;
  hasImagery: boolean;
  atmosphereCellSize?: number | null;
  atmosphere3d?: boolean | null;
}

/** The catalog's scenario facts (layersModel.ts `layerScenarioOf`; the two facts of the picture come from the screen). */
function layerScenario(scenario: Any, f: CatalogFacts): LayerScenario {
  const sc: LayerScenario = {};
  if (!scenario) return sc;
  const cs = scenario.terrain?.grid?.cellSize;
  if (Number.isFinite(cs) && cs > 0) sc.fireCellSize = cs;
  const ac = f.atmosphereCellSize;
  if (ac != null && Number.isFinite(ac) && ac > 0) sc.atmosphereCellSize = ac;
  if (scenario.terrain?.source) sc.terrainSource = scenario.terrain.source;
  if (scenario.fuel?.sources?.length) sc.fuelSources = scenario.fuel.sources;
  if (scenario.context) sc.context = scenario.context;
  const img = scenario.datasets?.find((d: Any) => d.id === 'imagery' && (d.status === 'used' || d.status === 'partial'));
  const px = img?.model?.resolutionM ?? img?.native?.resolutionM;
  if (px !== undefined && Number.isFinite(px) && px > 0) sc.imageryCellSize = px;
  Object.assign(sc, layerFactsOfDatasets(scenario.datasets));
  if (f.atmosphere3d != null) sc.atmosphere3d = f.atmosphere3d;
  return sc;
}

const safe = (f: () => string, fallback: string): string => {
  try {
    return f() || fallback;
  } catch {
    return fallback;
  }
};

/** Every row of the layer catalog, worded for this scenario and this moment of the run. */
function catalog(scenario: Any, f: CatalogFacts) {
  const sc = layerScenario(scenario, f);
  const base = availabilityContext({ fuel: scenario?.fuel ?? null, context: scenario?.context ?? null, hasImagery: f.hasImagery });
  const now: AvailabilityContext = { ...base, hasFire: f.hasFire, has3dAtmosphere: f.has3dAtmosphere, hasAirWind: f.hasAirWind };
  const noFire: AvailabilityContext = { ...now, hasFire: false };
  return {
    groups: [...LAYER_GROUPS],
    blurbs: LAYER_GROUP_BLURBS,
    rows: LAYER_CATALOG.map((l) => {
      let a: { ok: boolean; reason?: string };
      let okNoFire = false;
      try {
        a = l.available(now);
        okNoFire = l.available(noFire).ok;
      } catch {
        a = { ok: false, reason: 'Not available here' };
      }
      const dimension = layerDimension(l, sc);
      return {
        id: l.id,
        group: l.group,
        title: l.title,
        what: l.what,
        why: l.why,
        kind: l.kind,
        scene: l.scene ?? null,
        heat: l.heat ?? null,
        source: safe(() => l.source(sc), 'Not recorded'),
        resolution: safe(() => l.resolution(sc), 'Not recorded'),
        dimension,
        dimensionHelp: DIMENSION_HELP[dimension],
        ok: a.ok,
        reason: a.reason ?? null,
        okNoFire,
      };
    }),
  };
}

/** The calls on one map view. `is3d` is false for the 2-D map, which has no renderer legends, no air and no slice. */
export function panelsApi(view: SceneViewApi, is3d: () => boolean, scenario: () => Any, snapshot: () => Any) {
  const v = view as Any;
  return {
    panelFacts: () => ({
      has3d: typeof v.slice === 'function',
      hasGlyphs: typeof v.windGlyphStats === 'function',
      hasImagery: typeof v.hasImagery === 'boolean' ? (v.hasImagery as boolean) : null,
      plainGround: typeof v.setPlainGround === 'function' ? !!v.plainGround : null,
      nightLook: typeof v.setNightLook === 'function' ? ((v.nightLook as string) ?? 'realistic') : null,
      renderQuality: (v.renderQuality as string) ?? null,
      canViewSection: typeof v.viewSection === 'function',
    }),
    sliceInfo: () => plain(v.slice?.() ?? null),
    /** The chips of the slice and the words of the move to the 3-D atmosphere (render/slice/types, render/sliceFields). */
    sliceWords: () => ({
      fields: SLICE_FIELDS.map((f) => ({ id: f.id, label: f.label })),
      use3dLabel: USE_3D_LABEL,
      switchingNote: SWITCHING_NOTE,
      switchingAnnouncement: SWITCHING_ANNOUNCEMENT,
      diagnosedSection: DIAGNOSED_SECTION_NOTE,
      diagnosedStreaks: DIAGNOSED_STREAKS_NOTE,
    }),
    /** What the Layers panel shows of the section: its chips, whether the air is the fast model's, and the compass. */
    sectionState(cs: LayerState['crossSection']) {
      const u: SliceUpdate | null = v.slice?.() ?? null;
      const air = sliceAirOf(snapshot()?.atmosphere);
      const fields = u ? u.fields : sliceFieldStatuses(air);
      const compass = sectionCompass(cs, u?.resolved.line);
      return { field: u ? u.field : effectiveSliceField(cs.field, fields), fields: plain(fields), diagnosed: air.kind === 'diagnosed', azimuth: compass.azimuth, centre: compass.centre };
    },
    /** What the section is coloured by on the air now, or null before the first picture of the air. */
    sectionColour: (chosen: SliceFieldId | null) => sectionColouring(sliceAirOf(snapshot()?.atmosphere), chosen ?? undefined),
    recordingStatus: () => plain(v.sliceRecording?.status() ?? null),
    clearRecording: () => v.sliceRecording?.clear(),
    hasFire(): boolean {
      const s = snapshot();
      return !!s && fireCentroid(s.fire, s.time) !== null;
    },
    layerCatalog: (facts: CatalogFacts) => catalog(scenario(), facts),
    placesLegend: (id: PlacesLayerId) => placesLegend({ [id]: true }, scenario()?.context ?? null).flatMap((g) => g.entries),
    /** The renderer's legend of a heat map, or null (the 2-D map paints with the screen's own). */
    overlayLegend(overlay: OverlayKind, request: Any): unknown {
      if (!is3d()) return null;
      const req = { ...request };
      for (const k of Object.keys(req)) if (req[k] === null) delete req[k];
      if (typeof req.windHeight === 'string' && /^\d+$/.test(req.windHeight)) req.windHeight = Number(req.windHeight);
      try {
        return plain(legendFor(overlay, req));
      } catch (e) {
        console.warn('[FireSim] renderer legend failed; using the built-in one', e);
        return null;
      }
    },
    /** name: 'crossSection', 'slice' (field, kind), 'wind' (mode) or 'windGlyphs' (height words). */
    sceneLegend(name: string, a?: string, b?: string): unknown {
      if (!is3d()) return null;
      if (name === 'slice') return plain(sliceLegend(a as SliceFieldId, b as SliceKind));
      if (name === 'wind') return plain(windLegend(a as 'surface' | 'volume'));
      if (name === 'windGlyphs') return plain(windGlyphLegend(a!));
      return plain(crossSectionLegend());
    },
    /** What colours the coded trees: the 3-D view's own legend when it has one, else the code's table. */
    treeLegend: (code: CanopyCode) => plain(v.canopyLegend?.() ?? canopyCodeLegend(code)),
    project: (points: [number, number][]) => points.map(([x, y]) => view.projectToScreen(x, y)),
    /**
     * The marks of the Air slices tool over the map: an SVG of its own on the screen `anchor` is in, projected again every
     * frame while there is something to show and rebuilt only when what it would show changes. "dispose" takes it away.
     */
    sliceMarkLayer(anchor: Element) {
      const screen = anchor.closest('.sim-screen') ?? document.body;
      const host = screen.querySelector('.scene-host');
      const layer = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
      layer.setAttribute('class', 'annotations slice-marks');
      layer.setAttribute('aria-hidden', 'true');
      if (host) host.after(layer);
      else screen.prepend(layer);
      let marks: SliceMark[] = [];
      let frame = 0;
      let drawn = '';
      const draw = (): void => {
        frame = 0;
        const box = (host ?? layer).getBoundingClientRect();
        const list = sliceAnnotationMarks(marks, ([x, y]) => {
          const c = view.projectToScreen(x, y);
          return c ? [c[0] - box.left, c[1] - box.top] : null;
        });
        const key = JSON.stringify(list);
        if (key !== drawn) {
          drawn = key;
          layer.replaceChildren(...list.flatMap((m) => sliceMarkElement(m)));
        }
        if (marks.length) frame = requestAnimationFrame(draw); // the camera may be moving
      };
      return {
        set(next: SliceMark[]): void {
          marks = next;
          if (!frame) frame = requestAnimationFrame(draw);
        },
        dispose(): void {
          if (frame) cancelAnimationFrame(frame);
          layer.remove();
        },
      };
    },
    /** The ground at the middle of an element (the scene): a screen's crosshair when it has no own. */
    pickCentre(el: Element) {
      const r = el.getBoundingClientRect();
      return view.pickGround(r.left + r.width / 2, r.top + r.height / 2);
    },
    /** Call OnGlyphStats with the layer's statistics when they change, while `el` is on screen and the page is visible. */
    watchGlyphStats(element: Element | null, ms: number, dotnet: DotNet, ofScreen = false) {
      // ofScreen: the thing watched is hidden at times (the Wind detail chip), so its screen says whether it is in view.
      const el = ofScreen ? (element?.closest('.sim-screen') ?? null) : element;
      let last = '';
      let onScreen = typeof IntersectionObserver !== 'function' || !el;
      let timer: ReturnType<typeof setInterval> | null = null;
      const read = (): void => {
        // Only what the words read: the timing counters change at every read and would call .NET each time.
        const s = v.windGlyphStats?.() ?? null;
        const stats = s && {
          active: s.active,
          idle: s.idle,
          level: s.level,
          cellPx: Math.round(s.cellPx * 10) / 10,
          cellM: s.cellM,
          dataCellM: s.dataCellM ?? null,
          detail: s.detail ?? null,
          reduced: !!s.reduced,
        };
        const key = JSON.stringify(stats);
        if (key === last) return;
        last = key;
        call(dotnet, 'OnGlyphStats', stats);
      };
      const sync = (): void => {
        const want = onScreen && document.visibilityState !== 'hidden';
        if (want && !timer) timer = setInterval(read, ms);
        else if (!want && timer) {
          clearInterval(timer);
          timer = null;
        }
      };
      const io =
        el && typeof IntersectionObserver === 'function'
          ? new IntersectionObserver((entries) => {
              const visible = entries[entries.length - 1]!.isIntersecting;
              if (visible === onScreen) return;
              onScreen = visible;
              if (visible) read();
              sync();
            })
          : null;
      if (el) io?.observe(el);
      document.addEventListener('visibilitychange', sync);
      read();
      sync();
      return {
        dispose(): void {
          io?.disconnect();
          document.removeEventListener('visibilitychange', sync);
          if (timer) clearInterval(timer);
          timer = null;
        },
      };
    },
    /**
     * The side view of the Air slices tool, inside `body` (the tool's body in `root`), around the controls the screen rendered.
     * Events up: OnSliceField, OnSliceProbe, OnSliceCells, OnSliceUse3d, OnSliceAnnounce.
     */
    mountAirSlice(root: HTMLElement, body: HTMLElement, controls: HTMLElement, o: MountOptions, dotnet: DotNet) {
      let field = o.field;
      const home = controls.parentElement!;
      const panel: SlicePanelController = createSlicePanel({
        controls,
        absTime: (t) => o.startMs + t * 1000,
        tz: o.tz,
        units: o.units,
        field,
        showCells: o.showCells,
        probe: o.probe,
        exaggeration: o.exaggeration,
        legend: (f, kind) => (is3d() ? sliceLegend(f, kind) : null),
        announce: (msg) => call(dotnet, 'OnSliceAnnounce', msg),
        onField: (f) => {
          field = f;
          call(dotnet, 'OnSliceField', f);
        },
        onProbe: (pos) => {
          call(dotnet, 'OnSliceProbe', pos);
          // (the reading is under the pinned picture, and the body may be scrolled down to the chips)
          if (pos && typeof matchMedia === 'function' && matchMedia('(orientation: landscape) and (max-height: 540px)').matches) body.scrollTop = 0;
        },
        onShowCells: (on) => call(dotnet, 'OnSliceCells', on),
        onUse3d: () => call(dotnet, 'OnSliceUse3d'),
      });
      let side = o.side;
      let onScreen = true;
      let gone = false;
      // Whether the keyboard is in the tool, remembered: its elements may be gone by the time it is taken down.
      let holds = root.contains(document.activeElement);
      const focusIn = (): void => {
        holds = true;
      };
      const focusOut = (e: FocusEvent): void => {
        if (e.relatedTarget instanceof Node && !root.contains(e.relatedTarget)) holds = false;
      };
      root.addEventListener('focusin', focusIn);
      root.addEventListener('focusout', focusOut);
      const sync = (): void => panel.setActive(!gone && onScreen && side && document.visibilityState !== 'hidden');
      const io =
        typeof IntersectionObserver === 'function'
          ? new IntersectionObserver((entries) => {
              onScreen = entries[entries.length - 1]!.isIntersecting;
              sync();
            })
          : null;
      io?.observe(root);
      document.addEventListener('visibilitychange', sync);
      const offSlice = view.onSlice?.((u: SliceUpdate | null) => {
        panel.setData(u);
        panel.setField(u?.field ?? field);
      });
      const place = (): void => {
        if (side) body.append(panel.el);
        else panel.el.remove();
      };
      place();
      panel.setData(view.slice?.() ?? null);
      sync();
      return {
        setTab(isSide: boolean): void {
          if (side === isSide) return;
          side = isSide;
          place();
          sync();
          if (side) {
            // Back from the Map view: the panel was not told about the slices that came while it was out of the document.
            panel.setData(view.slice?.() ?? null);
            panel.setField(field);
          }
        },
        setField(f: SliceFieldId): void {
          field = f;
          panel.setField(f);
        },
        setProbe: (pos: SliceProbePos | null) => panel.setProbe(pos),
        setShowCells: (on: boolean) => panel.setShowCells(on),
        setUnits: (u: SliceSpeedUnit) => panel.setUnits(u),
        setExaggeration: (x: number) => panel.setExaggeration(x),
        focus: () => panel.focus(),
        focusRecording: () => panel.focusRecording(),
        showPicture(): void {
          body.scrollTop = 0;
        },
        dispose(): void {
          if (gone) return;
          gone = true;
          offSlice?.();
          io?.disconnect();
          document.removeEventListener('visibilitychange', sync);
          panel.setActive(false);
          panel.destroy();
          panel.el.remove();
          home.append(controls); // back where the screen rendered it, for the screen to remove
          root.removeEventListener('focusin', focusIn);
          root.removeEventListener('focusout', focusOut);
          // Focus goes back to the Tools button the tool was opened from.
          if (holds && (document.activeElement === document.body || root.contains(document.activeElement))) focusTools();
        },
      };
    },
  };
}

export interface MountOptions {
  startMs: number;
  tz: string;
  units: SliceSpeedUnit;
  field: SliceFieldId;
  showCells: boolean;
  probe: SliceProbePos | null;
  exaggeration: number;
  side: boolean;
}

// ───────────────────────────── the page ─────────────────────────────

/** Home, End and the arrows move between the tabs and must not scroll. */
export function tabKeys(tablist: HTMLElement): void {
  tablist.addEventListener('keydown', (e) => {
    if (['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) e.preventDefault();
  });
}

/** Two columns of tiles unless a label's longest word does not fit one (large text, high contrast, narrow phones): then one. */
export function fitTiles(tiles: HTMLElement) {
  let width = -1;
  const fit = (): void => {
    const w = tiles.clientWidth;
    if (!w || w === width) return;
    width = w;
    tiles.classList.remove('is-1col');
    const tooLong = [...tiles.querySelectorAll<HTMLElement>('.lp-tile-label')].some((l) => l.scrollWidth > l.clientWidth + 1);
    tiles.classList.toggle('is-1col', tooLong);
  };
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(fit) : null;
  ro?.observe(tiles);
  return { dispose: (): void => ro?.disconnect() };
}

/** Where `el` is now, to keep it there when what is above it changes (`keep` after the change). */
export function anchor(el: Element): number {
  return el.getBoundingClientRect().top;
}

export function keep(el: Element, scroller: Element, before: number): void {
  const after = el.getBoundingClientRect().top;
  if (Math.abs(after - before) > 1) scroller.scrollTop += after - before;
}

export function intoView(el: Element, smooth = false): void {
  el.scrollIntoView({ block: 'nearest', behavior: smooth && !matchMedia('(prefers-reduced-motion: reduce)').matches ? 'smooth' : 'auto' });
}

export function focusFirst(root: ParentNode | null, selector: string): boolean {
  const el = root?.querySelector<HTMLElement>(selector);
  el?.focus({ preventScroll: true });
  return !!el;
}

/** True while the focus is inside `el` (asked before `el` is taken away). */
export function holdsFocus(el: Element): boolean {
  return el.contains(document.activeElement);
}

/** Escape calls OnEscape and goes no further (capture), so one press closes this and not also what is behind it. */
export function onEscape(dotnet: DotNet) {
  const key = (ev: KeyboardEvent): void => {
    if (ev.key !== 'Escape') return;
    ev.stopPropagation();
    call(dotnet, 'OnEscape');
  };
  document.addEventListener('keydown', key, { capture: true });
  return { dispose: (): void => document.removeEventListener('keydown', key, { capture: true }) };
}

export function focus(el: HTMLElement): void {
  el.focus({ preventScroll: true });
}

/**
 * The focus goes back to the Tools button the panel was opened from.
 * The call comes while the panel is being taken down, before the screen's own change reaches the page: on a phone the button is
 * still put away under the open panel then, so it is tried again on the next frames, as long as the focus is nowhere else.
 */
export function focusTools(): void {
  let frames = 60;
  const attempt = (): void => {
    const button = document.querySelector<HTMLElement>('[data-testid="tools-menu"]');
    button?.focus({ preventScroll: true });
    if (document.activeElement === button || --frames <= 0) return;
    requestAnimationFrame(() => {
      const at = document.activeElement;
      if (!at || at === document.body || at.closest('.panel-host')) attempt();
    });
  };
  attempt();
}

export function windowHeight(dotnet: DotNet) {
  const tell = (): void => call(dotnet, 'OnHeight', window.innerHeight);
  window.addEventListener('resize', tell);
  tell();
  return { dispose: (): void => window.removeEventListener('resize', tell) };
}

/** Call OnPageShown while `el` is in view and the page is not hidden, OnPageHidden otherwise. */
export function watchOnScreen(el: Element, dotnet: DotNet) {
  let onScreen = typeof IntersectionObserver !== 'function';
  const tell = (): void => call(dotnet, 'OnScreenChanged', onScreen && document.visibilityState !== 'hidden');
  const io =
    typeof IntersectionObserver === 'function'
      ? new IntersectionObserver((entries) => {
          onScreen = entries[entries.length - 1]!.isIntersecting;
          tell();
        })
      : null;
  io?.observe(el);
  document.addEventListener('visibilitychange', tell);
  return {
    dispose(): void {
      io?.disconnect();
      document.removeEventListener('visibilitychange', tell);
    },
  };
}
