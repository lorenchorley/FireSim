// The tests of the map code that is new in .NET (bridge/air). Run from the repository root:
//   node node_modules/vitest/vitest.mjs run --config dotnet/Fs.Map/vitest.config.ts
import { defineConfig } from 'vitest/config';

export default defineConfig({
  root: import.meta.dirname,
  test: { include: ['bridge/**/*.test.ts'], environment: 'node', testTimeout: 60_000 },
});
