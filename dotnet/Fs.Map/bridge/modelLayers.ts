/**
 * The layer catalog of src/render worded for one run, for the model card (src/ui/modelInfo.ts `layersBlock`). The screen
 * gives the facts of the run; the catalog's own functions give the words.
 */
import { DEMO_SITES } from '../../../src/data/demoSites';
import {
  DIMENSION_HELP,
  LAYER_CATALOG,
  LAYER_GROUPS,
  LAYER_GROUP_BLURBS,
  layerDimension,
  type AvailabilityContext,
  type LayerDimension,
  type LayerScenario,
} from '../../../src/render/layerCatalog';

export interface ModelLayerFacts extends Partial<Record<keyof LayerScenario, unknown>> {
  available?: AvailabilityContext | null;
}

export function modelLayers(facts: ModelLayerFacts) {
  const { available, ...rest } = facts;
  // C# sends null for what is not known; the catalog expects the key to be absent.
  const ls = Object.fromEntries(Object.entries(rest).filter(([, v]) => v !== null && v !== undefined)) as LayerScenario;
  const groups = LAYER_GROUPS.map((g) => ({
    title: g,
    blurb: LAYER_GROUP_BLURBS[g],
    layers: LAYER_CATALOG.filter((l) => l.group === g).map((l) => {
      const a = available ? l.available(available) : null;
      return {
        id: l.id,
        title: l.title,
        kind: l.kind,
        dimension: layerDimension(l, ls),
        resolution: l.resolution(ls),
        what: l.what,
        unavailable: a && !a.ok && a.reason ? a.reason : null,
      };
    }),
  }));
  const used = new Set(groups.flatMap((g) => g.layers.map((l) => l.dimension)));
  const dimensions = (Object.keys(DIMENSION_HELP) as LayerDimension[]).filter((d) => used.has(d)).map((d) => ({ dimension: d, help: DIMENSION_HELP[d] }));
  return { dimensions, groups };
}

/** The bundled sites by id (the statistics name a bundled place and no other). */
export const siteNames = (): Record<string, string> => Object.fromEntries(DEMO_SITES.map((s) => [s.id, s.name]));
