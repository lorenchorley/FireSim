// Bundles the TypeScript that the conformance run needs (the Node host, its command line, the codec and the test
// scenarios) into conformance/.build/, with the repository's own builder (desktop/build.mjs). Nothing in desktop/ changes.
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';
import { buildDesktop } from '../../desktop/build.mjs';

export const ROOT = fileURLToPath(new URL('../..', import.meta.url));
export const OUT = join(ROOT, 'dotnet/conformance/.build');

export const build = () =>
  buildDesktop({
    root: ROOT,
    outDir: OUT,
    logLevel: 'error',
    extra: {
      server: 'desktop/server.ts',
      engine: 'desktop/engine.ts',
      openToken: 'desktop/openToken.ts',
      throttle: 'desktop/throttle.ts',
      codec: 'src/sim/remote/codec.ts',
      scenarios: 'src/sim/testing/scenarios.ts',
      builder: 'src/scenario/index.ts',
      assets: 'src/data/assets.ts',
    },
  });
