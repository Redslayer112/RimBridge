import { test } from 'node:test';
import assert from 'node:assert/strict';
import { buildReport } from '../src/report.ts';

const base = { version: '0.7.0', platform: 'win32', arch: 'x64', node: 'v22.1.0', tokenFound: true, ports: ['8765', '8766'] };

test('report: versions, platform, connection state and timings', () => {
  const r = buildReport({ ...base, health: { mod_version: '0.7.0', game_version: '1.6.4633', game_loaded: true, tick: 100, fair_mode: true, stale: false, backend: 'tcp', port: 8766, capture_mode: 'live' },
    perf: { data: { timers: [{ name: 'frame_total', avg: 0.2, p95: 1.1, max_recent: 4.5 }, { name: 'capture_total', avg: 24, p95: 33, max_recent: 280 }, { name: 'section:rooms', max_recent: 22 }, { name: 'section:colony', max_recent: 1 }] } } });
  assert.match(r, /rimbridge-mcp 0.7.0 on win32 x64, Node v22.1.0/); assert.match(r, /ports tried: 8765, 8766/);
  assert.match(r, /Mod 0.7.0; game 1.6.4633; game loaded: true; tick 100/); assert.match(r, /server backend tcp on port 8766/);
  assert.match(r, /Cost per frame: avg 0.2 ms, 95th percentile 1.1 ms, max 4.5 ms/); assert.match(r, /Sections with a slow step \(over 10 ms\): rooms 22 ms/); assert.ok(!/colony 1 ms/.test(r));
});

test('report: an unreachable bridge still produces the platform part and no secrets', () => {
  const r = buildReport({ ...base, tokenFound: false, error: 'Cannot reach RimBridge' });
  assert.match(r, /Token: not found/); assert.match(r, /Bridge: not reachable \(Cannot reach RimBridge\)/); assert.ok(!/\/home|C:\\\\|token\.txt/.test(r));
});
