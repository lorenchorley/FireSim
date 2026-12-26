// vitest setup file, on with FS_COVER=<dir>: V8 block coverage of src/explain, to see which branches the comparison
// with the C# engine never ran (read with coverage-report.mjs). First in setupFiles, before src/explain is loaded.
import { mkdirSync, writeFileSync } from 'node:fs';
import { Session } from 'node:inspector/promises';
import { basename, join } from 'node:path';
import { afterAll, expect } from 'vitest';

const dir = process.env.FS_COVER;
if (dir) {
  const session = new Session();
  session.connect();
  const urls = new Map<string, string>();
  session.on('Debugger.scriptParsed', ({ params }) => {
    if (/[\\/]src[\\/]explain[\\/]/.test(params.url) && !params.url.includes('.test.')) urls.set(params.scriptId, params.url);
  });
  await session.post('Debugger.enable');
  await session.post('Debugger.setSkipAllPauses', { skip: true });
  await session.post('Profiler.enable');
  await session.post('Profiler.startPreciseCoverage', { callCount: true, detailed: true });
  const name = basename(expect.getState().testPath ?? 'unknown', '.test.ts');

  afterAll(async () => {
    const { result } = await session.post('Profiler.takePreciseCoverage');
    const scripts = [];
    for (const s of result) {
      const url = urls.get(s.scriptId);
      if (!url) continue;
      const { scriptSource } = await session.post('Debugger.getScriptSource', { scriptId: s.scriptId });
      scripts.push({ url, source: scriptSource, ranges: s.functions.flatMap((f) => f.ranges) });
    }
    mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, `${name}.json`), JSON.stringify(scripts));
  });
}
