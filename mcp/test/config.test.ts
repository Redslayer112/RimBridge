import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { candidateDirs, loadConfig } from '../src/config.ts';

const tmp = () => mkdtempSync(path.join(tmpdir(), 'rbmcp-'));

test('environment token and port win', () => {
  const c = loadConfig({ RIMBRIDGE_TOKEN: ' abc ', RIMBRIDGE_PORT: '9000' }, 'linux', tmp());
  assert.equal(c.token, 'abc'); assert.equal(c.baseUrl, 'http://127.0.0.1:9000');
  assert.match(c.tokenSource, /RIMBRIDGE_TOKEN/);
});

test('finds token.txt and port.txt in the Linux game config folder', () => {
  const home = tmp(); const dir = path.posix.join(home.split(path.sep).join('/'), '.config', 'unity3d', 'Ludeon Studios', 'RimWorld by Ludeon Studios', 'Config', 'RimBridge');
  mkdirSync(dir, { recursive: true }); writeFileSync(path.join(dir, 'token.txt'), 'tok-from-file\n'); writeFileSync(path.join(dir, 'port.txt'), '18765');
  const c = loadConfig({}, 'linux', home);
  assert.equal(c.token, 'tok-from-file'); assert.equal(c.baseUrl, 'http://127.0.0.1:18765');
  assert.ok(c.tokenSource.includes('token.txt') && !c.tokenSource.includes('tok-from-file'), 'source names the file, never the secret');
});

test('macOS and Windows candidate folders', () => {
  assert.ok(candidateDirs({}, 'darwin', '/Users/x')[0]!.endsWith('Library/Application Support/RimWorld/Config/RimBridge'));
  const w = candidateDirs({ USERPROFILE: 'C:\\Users\\x' }, 'win32', 'C:\\Users\\x')[0]!;
  assert.ok(w.includes('LocalLow') && w.includes('RimWorld by Ludeon Studios') && w.endsWith('RimBridge'), w);
});

test('XDG_CONFIG_HOME and RIMBRIDGE_CONFIG_DIR are searched first', () => {
  const d = candidateDirs({ RIMBRIDGE_CONFIG_DIR: '/custom', XDG_CONFIG_HOME: '/xdg' }, 'linux', '/home/u');
  assert.equal(d[0], '/custom'); assert.ok(d[1]!.startsWith('/xdg/unity3d'));
});

test('no token found is reported, not thrown', () => {
  const c = loadConfig({}, 'linux', tmp());
  assert.equal(c.token, undefined); assert.equal(c.baseUrl, 'http://127.0.0.1:8765');
});

test('refuses to send the token to a non-loopback host', () => {
  assert.throws(() => loadConfig({ RIMBRIDGE_TOKEN: 't', RIMBRIDGE_URL: 'http://example.com:8765' }, 'linux', tmp()), /non-loopback/);
  assert.doesNotThrow(() => loadConfig({ RIMBRIDGE_TOKEN: 't', RIMBRIDGE_URL: 'http://example.com:8765', RIMBRIDGE_ALLOW_REMOTE: '1' }, 'linux', tmp()));
  assert.doesNotThrow(() => loadConfig({ RIMBRIDGE_TOKEN: 't', RIMBRIDGE_URL: 'http://localhost:1/' }, 'linux', tmp()));
});

test('invalid URL is a clear error', () => {
  assert.throws(() => loadConfig({ RIMBRIDGE_URL: 'not a url' }, 'linux', tmp()), /not a valid URL/);
});
