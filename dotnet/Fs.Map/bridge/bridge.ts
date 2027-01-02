/**
 * The one door between the .NET screens and the JavaScript map: src/render (3-D), src/ui/mockScene (the 2-D map of
 * "?mock=1") and the canvas-2D helpers of src/ui. Data crosses as one binary frame of src/sim/remote/codec.ts; the
 * calls are coarse (never one for each animation frame).
 */
import type { SceneViewApi } from '../../../src/render/api';
import type { LayerState } from '../../../src/render/layers';
import { SceneView } from '../../../src/render/SceneView';
import { setAssetBase } from '../../../src/data/assets';
import { decodeValue } from '../../../src/sim/remote/codec';
import { loadScenarioImagery } from '../../../src/ui/imagery';
import { MockSceneView } from '../../../src/ui/mockScene';
import { drawWeatherChart, chartHeight, litterEstimate, type ChartInput } from '../../../src/ui/screens/sim/weatherChart';
import { iconGlyphUrl, Icon } from '../../../src/render/iconAtlas';
import { driverColour } from '../../../src/ui/legends';
import { heatPreview, heatPreviewData } from '../../../src/ui/screens/datasetViz';
import { attachAir, type AirViewHandle } from './air/airView';
import { attachCliff, type CliffHandle } from './cliff/cliffLayer';
import { drawSection, type SectionFrame, type SectionLook } from './air/sectionDraw';
import { showTargets } from '../../../src/ui/screens/datasetsModel';
import { availabilityContext } from '../../../src/render/layerCatalog';
import * as sliceDraw from '../../../src/ui/screens/sim/sliceDraw';
import * as slicePanelModel from '../../../src/ui/screens/sim/slicePanelModel';
import { panelsApi } from './panels';
import { insideOf } from './air/sceneInside';
import { LookHost } from './looks/lookHost';
import { cleanLooks, LOOKS, type LookId } from './looks/looks';
import { chipName, PictureDriver, type PictureRequest } from './looks/picture';
import { holdFirstPicture } from './firstPicture';
import { middleDrag } from './middleDrag';

export { sliceDraw, slicePanelModel, driverColour };
export { modelLayers, siteNames } from './modelLayers';
export * from './panels';

/** A .NET object the bridge calls back (DotNetObjectReference). */
interface DotNet {
  invokeMethodAsync(method: string, ...args: unknown[]): Promise<unknown>;
}

export interface MapOptions {
  kind: '3d' | '2d';
  quality?: 'low' | 'medium' | 'high' | null;
  /** Folder that holds demo/<site>/imagery.*, relative to the page. */
  assetBase: string;
  /** Put the view and the scenario on window.__firesim, as src/ui/app.ts does for the tests. */
  debug: boolean;
  /** The graphical looks to start with (looks/looks.ts); none: today's drawing. */
  looks?: string[] | null;
  /** How to draw: pictures per second, sharpness, detail of the looks (looks/picture.ts); none: today's drawing. */
  picture?: PictureRequest | null;
}

// The frames carry plain objects of the shapes of src/core/types.ts.
/* eslint-disable @typescript-eslint/no-explicit-any */
type Any = any;

/** A value as JSON can carry it back to .NET: typed arrays and functions left out. */
function plain(v: unknown): unknown {
  if (v === undefined || v === null) return null;
  return JSON.parse(JSON.stringify(v, (_k, x) => (ArrayBuffer.isView(x) || typeof x === 'function' ? undefined : (x as unknown))));
}

export function createMap(container: HTMLElement, opts: MapOptions, dotnet: DotNet | null) {
  setAssetBase(new URL(opts.assetBase, document.baseURI).href);
  let kind = opts.kind;
  let view: SceneViewApi;
  if (kind === '3d') {
    try {
      view = new SceneView(container, opts.quality ? { quality: opts.quality } : {});
    } catch (e) {
      console.warn('[FireSim] 3-D view unavailable on this device — showing the 2-D map instead.', e);
      container.replaceChildren();
      kind = '2d';
      view = new MockSceneView(container);
    }
  } else view = new MockSceneView(container);

  // The first picture waits for its shader programs without stopping the page (firstPicture.ts).
  const first = kind === '3d' ? holdFirstPicture(container, view) : null;

  let scenario: Any = null;
  let snapshot: Any = null;
  let ignitions: Any = [];
  let insights: Any = [];
  const taps: ((snapshot: Any) => void)[] = [];
  let disposed = false;
  let air: AirViewHandle | null = null;
  let cliff: CliffHandle | null = null;
  let looks: LookHost | null = null;
  let picture: PictureDriver | null = null;
  let stopMeasuring = false;
  const lookHost = (): LookHost => {
    if (looks) return looks;
    looks = new LookHost(insideOf(view), view.renderQuality, () => (scenario?.weather ? { series: scenario.weather, start: scenario.startTime } : null));
    picture?.tellLooks();
    return looks;
  };
  /** The looks are made when the first one is switched on: without them nothing of the map changes. */
  const setLooks = (ids: readonly unknown[]): LookId[] => {
    if (kind !== '3d' || disposed) return [];
    if (!looks && cleanLooks(ids).length === 0) return [];
    const host = lookHost();
    if (opts.debug) (window as unknown as { __firesimLooks?: LookHost }).__firesimLooks = host;
    return host.setLooks(ids);
  };
  const setPicture = (request: PictureRequest): void => {
    if (kind !== '3d' || disposed) return;
    picture ??= new PictureDriver(view, () => looks, (what) => void dotnet?.invokeMethodAsync('OnPictureLowered', what).catch(() => undefined));
    picture.set(request);
    if (opts.debug) (window as unknown as { __firesimPicture?: PictureDriver }).__firesimPicture = picture;
  };
  if (opts.picture) setPicture(opts.picture);
  if (opts.looks?.length) setLooks(opts.looks);
  const expose = (): void => {
    if (!opts.debug) return;
    const w = window as unknown as { __firesim?: Record<string, unknown> };
    w.__firesim = { ...w.__firesim, view, scenario, snapshot, ignitions, insights };
  };

  const offMiddle = kind === '3d' ? middleDrag(insideOf(view).rig.controls) : null;

  const resizer = new ResizeObserver(() => view.resize());
  resizer.observe(container);
  // Also on the window event, as src/ui/screens/sim/simScreen.ts does: it comes before the next frame, the observer after it.
  // A frame drawn in between would read a dragging finger on a turned canvas with the old shape, and throw the view far away.
  const onWindowResize = (): void => view.resize();
  window.addEventListener('resize', onWindowResize);

  // A tap (no drag) on the map: report it once, with the ground point under it.
  let down: { x: number; y: number; id: number } | null = null;
  const onDown = (e: PointerEvent): void => void (down = { x: e.clientX, y: e.clientY, id: e.pointerId });
  const onUp = (e: PointerEvent): void => {
    if (!down || down.id !== e.pointerId) return;
    const moved = Math.hypot(e.clientX - down.x, e.clientY - down.y);
    down = null;
    if (moved > 8 || !dotnet) return;
    void dotnet.invokeMethodAsync('OnTap', e.clientX, e.clientY, view.pickGround(e.clientX, e.clientY));
  };
  container.addEventListener('pointerdown', onDown);
  container.addEventListener('pointerup', onUp);
  const offSlice = dotnet ? view.onSlice?.((u) => void dotnet.invokeMethodAsync('OnSlice', plain(u))) : undefined;

  return {
    ...panelsApi(view, () => kind === '3d', () => scenario, () => snapshot),
    kind: () => kind,

    /** frame: { scenario, demoSiteId?, photo? }. photo: look for an aerial photo of the ground, whatever the site (the ground is the real one). Returns the photo's attribution, or null without a photo. */
    async setScenario(frame: Uint8Array): Promise<string | null> {
      const m = decodeValue(frame) as Any;
      scenario = m.scenario;
      snapshot = null;
      const imagery = m.photo || m.demoSiteId ? await loadScenarioImagery(scenario.terrain.grid, m.demoSiteId).catch(() => null) : null;
      if (disposed) return null;
      view.setScenario(scenario.terrain, scenario.fuel, { imagery, context: scenario.context ?? null, hiRes: scenario.terrainHiRes });
      view.setStartTime?.(scenario.startTime); // after setScenario, which forgets the clock (src/ui/screens/sim/simScreen.ts)
      ignitions = scenario.ignitions ?? [];
      view.setIgnitions(ignitions, []);
      expose();
      void first?.ready();
      return imagery?.attribution ?? null;
    },
    refreshFuel(frame: Uint8Array): void {
      const fuel = decodeValue(frame) as Any;
      if (scenario) scenario.fuel = fuel;
      view.refreshFuel(fuel);
    },
    /** frame: a SimSnapshot. */
    update(frame: Uint8Array): void {
      snapshot = decodeValue(frame) as Any;
      view.update(snapshot);
      expose();
    },
    /** frame: what the Air slice recorder reads of one picture of the engine; sent while a line is held, also for pictures never drawn. */
    recordSlice(frame: Uint8Array): void {
      const made = decodeValue(frame) as Any;
      view.sliceRecording?.record(made);
      for (const tap of taps) tap(made);
    },
    truncateSliceRecording: (time: number) => view.sliceRecording?.truncateAfter(time),
    clearSliceRecording: () => view.sliceRecording?.clear(),
    setSliceRecordingBudget: (historyBytes: number) => view.sliceRecording?.setHistoryBudget?.(historyBytes),
    /** For the browser specs' hook: each picture that the recorder is given, and a frame's records. */
    tapSnapshots: (tap: (snapshot: Any) => void) => void taps.push(tap),
    decode: (frame: Uint8Array) => decodeValue(frame) as Any,

    setLayers(partial: Partial<LayerState>): void {
      // .NET says an end of a section line that is gone as null; in the layers of the view an end that is gone is undefined.
      const cs = partial.crossSection;
      view.setLayers(cs ? { ...partial, crossSection: { ...cs, ...(cs.a === null && { a: undefined }), ...(cs.b === null && { b: undefined }) } } : partial);
    },
    /** frame: { ignitions, spots }. */
    setIgnitions(frame: Uint8Array): void {
      const m = decodeValue(frame) as Any;
      ignitions = m.ignitions;
      view.setIgnitions(m.ignitions, m.spots);
      expose();
    },
    /** frame: { insights }. */
    setInsights(frame: Uint8Array): void {
      insights = (decodeValue(frame) as Any).insights;
      view.setInsights(insights);
      expose();
    },
    setContext: (frame: Uint8Array) => view.setContext(decodeValue(frame) as Any),
    /** frame: { insight }, the insight left out to clear. */
    focusInsight: (frame: Uint8Array, fly: boolean) => view.focusInsight((decodeValue(frame) as Any).insight ?? null, fly),
    pickGround: (x: number, y: number) => view.pickGround(x, y),
    projectToScreen: (x: number, y: number) => view.projectToScreen(x, y),
    flyTo: (x: number, y: number, distance?: number | null) => view.flyTo(x, y, distance ?? undefined),
    setViewMode: (mode: 'orbit' | 'top' | 'ground') => view.setViewMode(mode),
    setUserLocation: (x: number, y: number, heading?: number | null) => view.setUserLocation(x, y, heading ?? null),
    setViewInsets: (insets: Any) => view.setViewInsets(insets),
    zoomBy: (factor: number) => view.zoomBy(factor),
    heading: () => view.heading,
    setHeading: (deg: number) => view.setHeading(deg),
    cameraState: () => view.cameraState(),
    gliding: () => view.gliding,
    setBrushPreview: (brush: Any) => view.setBrushPreview(brush),
    setInteractionEnabled: (on: boolean) => view.setInteractionEnabled(on),
    canopyLegend: () => plain(view.canopyLegend?.()),
    setPlainGround: (on: boolean) => view.setPlainGround?.(on),
    plainGround: () => view.plainGround ?? null,
    hasImagery: () => view.hasImagery ?? false,
    setNightLook: (look: 'realistic' | 'brighter' | 'daylight') => view.setNightLook?.(look),
    nightLook: () => view.nightLook ?? null,
    renderQuality: () => view.renderQuality ?? null,
    qualityInfo: () => plain(view.qualityInfo),
    frameStats: () => plain(view.frameStats?.()),
    terrainStats: () => plain(view.terrainStats?.()),
    windGlyphStats: () => plain(view.windGlyphStats?.()),
    overlayStats: () => plain(view.overlayStats?.()),
    pickMarker: (x: number, y: number) => plain(view.pickMarker?.(x, y)),
    stats: () => plain(view.stats()),
    viewSection: (animate?: boolean) => view.viewSection?.(animate as Any),
    /** For the air-slice panel (kept in JavaScript: its arrays are drawn on a canvas, not sent to .NET). */
    slice: () => view.slice?.() ?? null,
    sliceRecording: () => view.sliceRecording ?? null,
    setCovered: (covered: boolean) => view.setCovered?.(covered),
    resize: () => view.resize(),

    /** The Data sets screen's "Show on map": the layers one record can be shown on, with the layer catalog's words. */
    datasetTargets(layerId: string | null, overlay: string | null, status: string, hasImagery: boolean) {
      if (!scenario) return [];
      const record = { status, layer: { layerId: layerId ?? undefined, overlay: overlay ?? undefined } } as Any;
      return showTargets(record, availabilityContext({ fuel: scenario.fuel, snapshot, context: scenario.context ?? null, hasImagery, fire: !!snapshot }));
    },

    /** datasetViz: the small north-up picture of one heat map of the current scenario, into `host`. */
    heatPreview(host: HTMLElement, overlay: string, title: string): boolean {
      const data = scenario ? heatPreviewData(overlay as Any, scenario, snapshot) : null;
      host.replaceChildren();
      if (!data) return false;
      host.appendChild(heatPreview(data, title).el);
      return true;
    },

    /** The air views, the difference of two runs and the playback of a stored run (air/airView.ts), made on first use. */
    airView(events: DotNet | null): AirViewHandle {
      air ??= attachAir(view, kind === '3d', events);
      if (opts.debug) (window as unknown as { __firesimAir?: AirViewHandle }).__firesimAir = air;
      return air;
    },

    /** The cliff surface from a photo (cliff/cliffLayer.ts), made on first use. */
    cliffView(): CliffHandle {
      cliff ??= attachCliff(view, kind === '3d', container);
      if (opts.debug) (window as unknown as { __firesimCliff?: CliffHandle }).__firesimCliff = cliff;
      return cliff;
    },
    /** Every look with its name, whether the application can draw it, and whether it is on. */
    looks: () => LOOKS.map((l) => ({ ...l, on: looks?.chosen.includes(l.id) ?? false })),
    /** Switch these looks on and all others off. Returns those that are on: a look that is not built is left out. */
    setLooks,
    /** What the looks do now: drawn or still being prepared, speed, time on the graphics card, level of detail. */
    lookStats: () => looks?.report() ?? null,
    /** 0 (finest) to 3, or null: chosen from the measured speed. */
    setLookDetail: (level: number | null) => looks?.setDetail(level),
    /** The cost of each look alone and of all together (ms for one frame). Takes some seconds; the picture changes meanwhile. */
    async measureLooks(frames?: number | null, sets?: LookId[][] | null, detail?: number | null, maxMs?: number | null) {
      if (kind !== '3d' || disposed) return [];
      stopMeasuring = false;
      return lookHost().measure(() => (view as unknown as SceneView).renderNow(), frames ?? undefined, sets ?? undefined, {
        detail: detail ?? undefined, maxMs: maxMs ?? undefined, stop: () => stopMeasuring || disposed,
        onStep: (done, of) => void dotnet?.invokeMethodAsync('OnMeasured', done, of).catch(() => undefined),
      }); // prettier-ignore
    },
    /** End measureLooks or testPicture now: it answers with an empty list. */
    stopMeasuring: () => void (stopMeasuring = true),
    /** How to draw from now on (looks/picture.ts). */
    setPicture,
    /** The time of one frame at each sharpness, `ms` long each. The picture is put back. */
    async testPicture(sharpness: number[], ms: number) {
      if (!picture || disposed) return [];
      stopMeasuring = false;
      return picture.test(() => (view as unknown as SceneView).renderNow(), sharpness, ms, () => stopMeasuring || disposed);
    },
    /** The name of the graphics chip, as the browser gives it. */
    graphicsChip: () => (kind === '3d' ? chipName((view as unknown as { renderer: { getContext(): unknown } }).renderer.getContext() as WebGL2RenderingContext) : null),

    dispose(): void {
      if (disposed) return;
      disposed = true;
      cliff?.dispose();
      picture?.dispose();
      looks?.dispose();
      first?.end();
      air?.dispose();
      offSlice?.();
      offMiddle?.();
      resizer.disconnect();
      window.removeEventListener('resize', onWindowResize);
      container.removeEventListener('pointerdown', onDown);
      container.removeEventListener('pointerup', onUp);
      view.dispose();
    },
  };
}

/** The weather chart of the timeline panel on a canvas; `timeAt` turns a pointer position into a time. */
export function weatherChart(canvas: HTMLCanvasElement, frame: Uint8Array) {
  const chart = drawWeatherChart(canvas, decodeValue(frame) as ChartInput);
  return { timeAt: (clientX: number) => chart.timeAt(clientX) };
}

export function weatherChartHeight(element?: Element): number {
  return chartHeight(element);
}

/** The section averaged along the fire front, drawn on a canvas. frame: a SectionFrame (air/sectionDraw.ts). */
export function frontSection(canvas: HTMLCanvasElement, frame: Uint8Array): void {
  const css = getComputedStyle(canvas);
  const v = (name: string, or: string): string => css.getPropertyValue(name).trim() || or;
  const look: SectionLook = {
    text: css.color,
    ground: v('--section-ground', '#6d5f50'),
    groundEdge: v('--section-ground-edge', '#3a3128'),
    arrow: '#1b1f24',
    halo: 'rgba(255,255,255,0.75)',
    font: `12px ${css.fontFamily}`,
  };
  drawSection(canvas, decodeValue(frame) as unknown as SectionFrame, look);
}

/** The modelled litter moisture of each weather hour (the Weather tab of the simulation screen). */
export function litterEstimates(hours: Parameters<typeof litterEstimate>[0][], tz: string): number[] {
  return hours.map((w) => litterEstimate(w, tz));
}

/** The picture of a map icon as the map draws it ("user", "ignition", "spot", "info", "watch" or "danger"). */
export function iconGlyph(name: string): string {
  const icons: Record<string, Icon> = { user: Icon.User, ignition: Icon.Ignition, spot: Icon.Spot, info: Icon.Info, watch: Icon.Watch, danger: Icon.Danger };
  return iconGlyphUrl(icons[name] ?? Icon.Info);
}
