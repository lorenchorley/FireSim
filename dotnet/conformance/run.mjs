// The protocol conformance run of the desktop host, one functional test per guard, against either host:
//
//   node conformance/run.mjs node     the TypeScript host (desktop/)
//   node conformance/run.mjs cs       Fs.Host (build Fs.Host.Cli and conformance/Launcher in Release first)
//
// Run from dotnet/. The reports/6-host-parity.md table says which test covers which guard, and what is not tested.
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { build } from './build.mjs';

const host = process.argv[2] === 'cs' ? 'cs' : 'node';
await build();
const files = ['http.test.mjs', 'link.test.mjs', 'engine.test.mjs', 'cli.test.mjs'].map((f) => fileURLToPath(new URL(f, import.meta.url)));
console.log(`conformance: the ${host} host`);
const run = spawnSync(process.execPath, ['--test', '--test-concurrency=1', '--test-reporter=spec', ...process.argv.slice(3), ...files], { stdio: 'inherit', env: { ...process.env, HOST: host } });
process.exit(run.status ?? 1);
