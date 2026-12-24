# Fs.Scenario.Data: names (for the lanes that call it)

`src/data/x.ts` is `X.cs` here; its functions are static methods of a class named after the file, same name in PascalCase, same order of parameters.

| TypeScript | C# |
|---|---|
| `http.ts`, `cache.ts`, `ledger.ts`, `storage.ts`, `assets.ts` functions | `Http`, `Cache`, `Ledger`, `Storage`, `Assets` |
| `bundleManifest.ts`, `contextLayers.ts` functions | `BundleManifestExt`, `ContextLayersExt` |
| `terrainTiles.ts`, `canopy.ts`, `demoRasters.ts`, `syntheticTerrain.ts` | `TerrainTiles`, `Canopy`, `DemoRasters`, `SyntheticTerrain` |
| `nswContext.ts`, `nswContextCore.ts`, `fuel/demo.ts` | `NswContext`, `NswContextCore`, `FuelDemo` |
| `DEMO_SITES`, `zoneKind`, `ROAD_CLASS` | `DemoSites.All`, `NswContextCore.ZoneKindOf`, `NswContextCore.RoadClasses` |
| `KV`, `createIndexedDbKV` | `IKV`, `Cache.CreateFileKV(folder)` (the application calls `Cache.SetCacheFolder`) |
| `cache: null`, `manifest: null` | `NoCache = true`, `NoManifest = true` |
| `AbortSignal` | `CancellationToken` (`Signal`); HTTP gives `HttpError` of kind `Aborted`, elsewhere `OperationCanceledException` |
| `ArrayBuffer`, `Uint8Array` | `byte[]` |
| `traceFields(t)` spread | `Ledger.TraceFields(t, new RequestOptions { ... })` |
| `...options` of `cachedFetch` | `CachedFetchOptions : RequestOptions : TraceOptions` |
| GeoJSON documents | `JsonElement` |

`storage.report / clearCache / deleteAreaPack` are `Storage.StorageReport / ClearCacheKind / RemoveAreaPack`.
