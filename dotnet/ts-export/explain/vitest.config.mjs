// Records the TypeScript explain engine (run from the repository root):
//   FS_REC_DIR=/some/dir node node_modules/vitest/vitest.mjs run --config dotnet/ts-export/explain/vitest.config.mjs
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export default {
  root: resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', '..'),
  test: {
    include: ['src/explain/{engine,rules,explainCell,forecast,safety,text,util,perf}.test.ts', 'dotnet/ts-export/explain/*.test.ts'],
    setupFiles: ['dotnet/ts-export/explain/coverage.ts', 'dotnet/ts-export/explain/setup.ts'],
    environment: 'node',
    fileParallelism: false,
    testTimeout: 600000,
  },
};
