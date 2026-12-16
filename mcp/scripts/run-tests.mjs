// Portable test runner: lists the compiled test files itself, so it works on Windows shells and Node 20 (no glob expansion needed).
import { readdirSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
const dir = 'dist-test/test';
const files = readdirSync(dir).filter(f => f.endsWith('.test.js')).sort().map(f => `${dir}/${f}`);
if (files.length === 0) { console.error('no compiled tests found; run tsc -p tsconfig.test.json first'); process.exit(1); }
const r = spawnSync(process.execPath, ['--test', '--test-reporter=spec', ...files], { stdio: 'inherit' });
process.exit(r.status ?? 1);
