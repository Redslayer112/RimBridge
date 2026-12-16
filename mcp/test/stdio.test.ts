import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFile } from 'node:child_process';
import { Client } from '@modelcontextprotocol/client';
import { StdioClientTransport } from '@modelcontextprotocol/client/stdio';
import { startFake, TOKEN, type Fake } from './fake-bridge.ts';

const entry = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', '..', 'dist', 'index.js');
let fake: Fake;
before(async () => { fake = await startFake(); });
after(async () => { await fake.close(); });

test('the built server speaks MCP over stdio and reads the game through the bridge', async () => {
  const transport = new StdioClientTransport({ command: process.execPath, args: [entry], env: { PATH: process.env.PATH ?? '', RIMBRIDGE_URL: fake.url, RIMBRIDGE_TOKEN: TOKEN }, stderr: 'pipe' });
  const client = new Client({ name: 'stdio-test', version: '1' });
  await client.connect(transport);
  try {
    assert.ok((await client.listTools()).tools.length >= 10);
    const r = await client.callTool({ name: 'get_alerts', arguments: {} });
    assert.match(JSON.stringify(r), /Need colonist beds/);
  } finally { await client.close(); }
});

test('--check reports connection state with exit codes; --version and --help work', async () => {
  // async on purpose: the fake game server lives in this process and must keep answering while the child runs
  const run = (args: string[], env: Record<string, string>) => new Promise<{ status: number; stdout: string; stderr: string }>(resolve =>
    execFile(process.execPath, [entry, ...args], { env: { PATH: process.env.PATH ?? '', ...env }, encoding: 'utf8' },
      (err, stdout, stderr) => resolve({ status: err ? Number((err as { code?: number }).code ?? 1) : 0, stdout, stderr })));
  const good = await run(['--check'], { RIMBRIDGE_URL: fake.url, RIMBRIDGE_TOKEN: TOKEN });
  assert.equal(good.status, 0, good.stderr); assert.match(good.stdout, /connected to .*game loaded: true.*fair mode ON/s); assert.ok(!good.stdout.includes(TOKEN));
  const bad = await run(['--check'], { RIMBRIDGE_URL: 'http://127.0.0.1:1', RIMBRIDGE_TOKEN: TOKEN });
  assert.equal(bad.status, 1); assert.match(bad.stderr, /Cannot reach RimBridge/);
  const remote = await run(['--check'], { RIMBRIDGE_URL: 'http://example.com', RIMBRIDGE_TOKEN: TOKEN });
  assert.equal(remote.status, 2); assert.match(remote.stderr, /non-loopback/);
  assert.match((await run(['--version'], {})).stdout, /^\d+\.\d+\.\d+/);
  assert.match((await run(['--help'], {})).stdout, /rimbridge-mcp .*MCP server/s);
});
