import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';

const run = (args: string[], env: Record<string, string> = {}) =>
  spawnSync(process.execPath, ['dist/index.js', ...args], { encoding: 'utf8', env: { PATH: process.env.PATH ?? '', ...env }, timeout: 20000 });

test('--report prints a usable report when the game is not running and never leaks the token', () => {
  const r = run(['--report'], { RIMBRIDGE_TOKEN: 'super-secret-token-123', RIMBRIDGE_PORT: '1' });
  assert.equal(r.status, 0);
  assert.match(r.stdout, /### RimBridge report/); assert.match(r.stdout, /rimbridge-mcp \d+\.\d+\.\d+ on /); assert.match(r.stdout, /Bridge: not reachable \(Cannot reach RimBridge at http:\/\/127\.0\.0\.1:1\)/);
  assert.ok(!r.stdout.includes('super-secret-token-123') && !r.stderr.includes('super-secret-token-123'));
});

test('unknown init and update options exit with a usage error', () => {
  for (const sub of ['init', 'update']) { const r = run([sub, '--nope']); assert.equal(r.status, 2); assert.match(r.stderr, /unknown option --nope/); }
});
