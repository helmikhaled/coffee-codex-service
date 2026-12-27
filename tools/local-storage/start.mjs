// Runs Azurite, Microsoft's local copy of Azure Storage. No Docker or Azure account needed.
// Data stays in tools/local-storage/data. Stop with Ctrl+C.
// The tests pass a port: then nothing is kept, and it stops as soon as they do.
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const path = (name) => fileURLToPath(new URL(name, import.meta.url));
const testPort = Number(process.argv[2]);
const port = testPort || 10000;
const azurite = spawn(
  process.execPath,
  [
    path('./node_modules/azurite/dist/src/azurite.js'),
    ...(testPort ? ['--inMemoryPersistence'] : ['--location', path('./data')]),
    '--blobPort', port,
    '--queuePort', port + 1,
    '--tablePort', port + 2,
    '--skipApiVersionCheck',
    '--disableTelemetry',
    '--silent',
  ].map(String),
  { stdio: ['ignore', 'inherit', 'inherit'] },
);

azurite.on('exit', (code) => process.exit(code ?? 0));
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => azurite.kill());
}

if (testPort) {
  process.stdin.on('end', () => azurite.kill()).resume();
} else {
  console.log('Local storage is starting on ports 10000 to 10002');
}
