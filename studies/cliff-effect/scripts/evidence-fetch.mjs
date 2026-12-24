// Fetches the open data of the evidence study (EVIDENCE-METHOD.md) into a folder outside the repository. Nothing fetched is committed.
//
//   node studies/cliff-effect/scripts/evidence-fetch.mjs <folder>
//
// Sources, all from the services of the NSW Government, no account, CC BY:
//   Fire/FESM              fire extent and severity, 10 m, one raster per fire year (rendered with its own colours, one colour per class)
//   Fire/NPWS_Fire_History outlines of past fires
//   NSW_5M_Elevation       ground heights (for the 45 km region only; the nine sites use the heights bundled with the app)
// Writes manifest.json: address, date, size and SHA-256 of every file.
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { decode } from 'fast-png';
import { fromArrayBuffer } from 'geotiff';
import { demoSites, fetchRetry, mercX, mercY, projection, siteBox, today, DEG } from '../../../scripts/lib/demoSite.mjs';
import { queryPages } from '../../../scripts/fetch-demo-vegetation.mjs';

const out = process.argv[2];
if (!out) throw new Error('usage: evidence-fetch.mjs <folder>');
mkdirSync(out, { recursive: true });
const FIRE = 'https://mapprod3.environment.nsw.gov.au/arcgis/rest/services/Fire';
const DEM = /DEM_URL =\s*'([^']+)'/.exec(readFileSync(new URL('../../../scripts/fetch-demo-dem5m.mjs', import.meta.url), 'utf8'))[1];
/** The region: 5 x 5 tiles of 9 km. It holds the Megalong, Jamison, Kedumba and Grose valleys. */
const REGION = { lat: -33.68, lon: 150.35, tiles: 5, tileM: 9000 };
const MARGIN = 100;

const manifestFile = `${out}/manifest.json`;
const manifest = existsSync(manifestFile) ? JSON.parse(readFileSync(manifestFile, 'utf8')) : {};
const save = (name, buf, url, extra = {}) => {
  writeFileSync(`${out}/${name}`, buf);
  manifest[name] = { url, fetchedOn: today(), bytes: buf.length, sha256: createHash('sha256').update(buf).digest('hex'), ...extra };
  writeFileSync(manifestFile, `${JSON.stringify(manifest, null, 1)}\n`);
};
const have = (name) => existsSync(`${out}/${name}`) && manifest[name];

/** Mercator box and pixel size of a square of `extent` metres around a place, at `cell` metres of ground per pixel. */
function request(site, extent, cell) {
  const b = siteBox(site, extent, MARGIN);
  const bbox = [mercX(b.w), mercY(b.s), mercX(b.e), mercY(b.n)];
  const pix = cell / Math.cos(site.lat * DEG);
  return { bbox, size: [Math.ceil((bbox[2] - bbox[0]) / pix), Math.ceil((bbox[3] - bbox[1]) / pix)] };
}

async function fesm(place, year) {
  const name = `fesm-${place.id}-${year}.png`;
  if (have(name)) return;
  const { bbox, size } = request(place, place.extent, 10);
  const q = new URLSearchParams({ bbox: bbox.map((v) => v.toFixed(3)).join(','), bboxSR: '3857', imageSR: '3857', size: size.join(','), layers: `show:${year - 2015}`, format: 'png32', transparent: 'true', f: 'image' });
  const url = `${FIRE}/FESM/MapServer/export?${q}`;
  const buf = Buffer.from(await (await fetchRetry(url, { timeoutMs: 120_000, what: name })).arrayBuffer());
  const img = decode(buf);
  if (img.width !== size[0] || img.height !== size[1]) throw new Error(`${name}: ${img.width}x${img.height}, asked for ${size}`);
  save(name, buf, url, { bbox });
}

const { sites, extent } = demoSites();
const p = projection(REGION.lat, REGION.lon);
const tiles = [];
for (let r = 0; r < REGION.tiles; r++)
  for (let c = 0; c < REGION.tiles; c++) {
    const at = (q) => (q - (REGION.tiles - 1) / 2) * REGION.tileM;
    tiles.push({ id: `region-${c}-${r}`, lat: p.toLat(at(r)), lon: p.toLon(at(c)), extent: REGION.tileM });
  }

// The colour of each class, from the legend of the service.
const legendUrl = `${FIRE}/FESM/MapServer/legend?f=json`;
if (!have('fesm-legend.json')) save('fesm-legend.json', Buffer.from(await (await fetchRetry(legendUrl)).arrayBuffer()), legendUrl);

for (const s of sites) for (let year = 2016; year <= 2025; year++) await fesm({ ...s, extent }, year);
console.log('severity, sites: done');
for (const t of tiles) await fesm(t, 2019);
console.log('severity, region: done');

if (!have('history-region.geojson')) {
  const b = siteBox({ lat: REGION.lat, lon: REGION.lon }, REGION.tiles * REGION.tileM, 0);
  const url = `${FIRE}/NPWS_Fire_History/MapServer/0/query`;
  const features = await queryPages(url, { geometry: [b.w, b.s, b.e, b.n].join(','), geometryType: 'esriGeometryEnvelope', inSR: '4326', spatialRel: 'esriSpatialRelIntersects', where: 'FireType=1', outFields: 'OBJECTID,FireType,FireName,FireNo,FireYear,Label,StartDate,EndDate,AreaHa', returnGeometry: 'true', outSR: '4326', maxAllowableOffset: '0.00005', geometryPrecision: '6' }, { log: () => {} });
  save('history-region.geojson', Buffer.from(JSON.stringify({ type: 'FeatureCollection', features })), url);
}
console.log('fire outlines, region: done');

for (const t of tiles) {
  const name = `dem-${t.id}.tif`;
  if (have(name)) continue;
  const { bbox, size } = request(t, t.extent, 10);
  const q = new URLSearchParams({ bbox: bbox.map((v) => v.toFixed(3)).join(','), bboxSR: '3857', imageSR: '3857', size: size.join(','), format: 'tiff', pixelType: 'F32', noData: '-9999', noDataInterpretation: 'esriNoDataMatchAny', interpolation: 'RSP_BilinearInterpolation', f: 'image' });
  const url = `${DEM}?${q}`;
  const buf = Buffer.from(await (await fetchRetry(url, { timeoutMs: 600_000, delayMs: 5000, what: name })).arrayBuffer());
  const box = (await (await fromArrayBuffer(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.length))).getImage()).getBoundingBox();
  save(name, buf, url, { bbox: box });
}
console.log(`heights, region: done; ${(Object.values(manifest).reduce((a, m) => a + m.bytes, 0) / 1e6).toFixed(1)} MB in all`);
