import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import { BridgeClient, BridgeError } from '../src/client.ts';
import { startFake, TOKEN, type Fake } from './fake-bridge.ts';

let fake: Fake;
before(async () => { fake = await startFake(); });
after(async () => { await fake.close(); });
const mk = (over: Partial<{ token: string | undefined; baseUrl: string }> = {}) =>
  new BridgeClient({ baseUrl: fake.url, token: TOKEN, tokenSource: 'test', ...over });
const kind = async (p: Promise<unknown>) => { try { await p; return 'none'; } catch (e) { return (e as BridgeError).kind; } };

test('reads JSON and text with the bearer token', async () => {
  const c = mk();
  assert.equal((await c.getJson<unknown[]>('/colonists')).tick, 4242);
  assert.match(await c.getText('/colonists?format=md'), /### Ada/);
  assert.equal((await c.health()).game_loaded, true);
});

test('wrong or missing token', async () => {
  assert.equal(await kind(mk({ token: 'nope' }).getJson('/colonists')), 'unauthorized');
  assert.equal(await kind(mk({ token: undefined }).getJson('/colonists')), 'unauthorized');
});

test('no game loaded maps to no_game, and /health still answers', async () => {
  fake.setMode('no_game');
  assert.equal(await kind(mk().getJson('/colonists')), 'no_game');
  assert.equal((await mk().health()).game_loaded, false);
  fake.setMode('normal');
});

test('unknown endpoint, unreachable server and timeout', async () => {
  assert.equal(await kind(mk().getJson('/nope')), 'not_found');
  assert.equal(await kind(mk({ baseUrl: 'http://127.0.0.1:1' }).getJson('/colonists')), 'unreachable');
  const slow = new BridgeClient({ baseUrl: fake.url, token: TOKEN, tokenSource: 't' }, (() => new Promise((_, rej) => setTimeout(() => rej(Object.assign(new Error('x'), { name: 'TimeoutError' })), 5))) as unknown as typeof fetch, 50);
  assert.equal(await kind(slow.getJson('/colonists')), 'timeout');
});

test('the client moves on to the next candidate port and remembers the one that works', async () => {
  const c = new BridgeClient({ baseUrl: 'http://127.0.0.1:1', fallbackUrls: ['http://127.0.0.1:2', fake.url], token: TOKEN, tokenSource: 'test' });
  assert.equal((await c.getJson<unknown[]>('/colonists')).tick, 4242);
  assert.equal(c.baseUrl, fake.url);
  const before = fake.requests.length; await c.getJson('/colonists'); assert.equal(fake.requests.length, before + 1);   // straight to the working URL
  const dead = new BridgeClient({ baseUrl: 'http://127.0.0.1:1', fallbackUrls: ['http://127.0.0.1:2'], token: TOKEN, tokenSource: 'test' });
  try { await dead.getJson('/colonists'); assert.fail('expected an error'); } catch (e) { assert.equal((e as BridgeError).kind, 'unreachable'); assert.match((e as Error).message, /also tried http:\/\/127\.0\.0\.1:2/); }
});

test('error messages never contain the token', async () => {
  for (const c of [mk({ token: 'nope-secret-xyz' }), mk({ baseUrl: 'http://127.0.0.1:1' })]) {
    try { await c.getJson('/colonists'); } catch (e) { assert.ok(!(e as Error).message.includes('nope-secret-xyz') && !(e as Error).message.includes(TOKEN)); }
  }
});
