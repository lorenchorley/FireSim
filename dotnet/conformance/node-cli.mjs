// The Node host's command line (desktop/main.ts), with the built app in argv[2].
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { OUT } from './build.mjs';

const { main } = await import(pathToFileURL(join(OUT, 'main.mjs')).href);
const [dist, ...argv] = process.argv.slice(2);
process.exit(await main(argv, { distDir: dist, workerFile: pathToFileURL(join(OUT, 'engineWorker.mjs')) }));
