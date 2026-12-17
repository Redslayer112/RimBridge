import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import { createServer as createHttp, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Client, InMemoryTransport } from '@modelcontextprotocol/client';
import { BridgeClient } from '../src/client.ts';
import { createServer } from '../src/server.ts';
import { SECTIONS } from '../src/sections.ts';

/**
 * Regression tests over sanitized captures of a real RimWorld 1.6.4633 colony (tests/fixtures/real-1.6.4633, shared with the C# suite).
 * JSON endpoints replay the captured data inside the real envelope; markdown endpoints replay the C# golden output.
 * Tool output is pinned with golden files in test/golden/real (refresh with UPDATE_GOLDEN=1).
 */
const here = path.dirname(fileURLToPath(import.meta.url));
const FIX = path.resolve(here, '..', '..', '..', 'tests', 'fixtures', 'real-1.6.4633');
const GOLDEN = path.resolve(here, '..', '..', 'test', 'golden', 'real');
const TOKEN = 'real-data-token';
const fixture = (name: string): any => JSON.parse(readFileSync(path.join(FIX, `${name}.json`), 'utf8'));
const goldenMd = (name: string): string => readFileSync(path.join(FIX, 'golden', `${name}.md`), 'utf8');
const envelope = JSON.parse(readFileSync(path.join(FIX, '_envelope.json'), 'utf8'));

let srv: Server; let client: Client; let url: string;
const text = (r: unknown): string => ((r as { content: { text: string }[] }).content).map(c => c.text).join('\n');
const call = async (name: string, args: Record<string, unknown> = {}) => client.callTool({ name, arguments: args });

before(async () => {
  srv = createHttp((req, res) => {
    const u = new URL(req.url ?? '/', 'http://x');
    const send = (code: number, body: string, type = 'application/json') => { res.writeHead(code, { 'content-type': type }); res.end(body); };
    if (req.headers.authorization !== `Bearer ${TOKEN}`) return send(401, '{}');
    if (u.pathname === '/health') return send(200, JSON.stringify({ ok: true, mod_version: '0.7.0', game_loaded: true, stale: false, fair_mode: true, game_version: '1.6.4633', tick: envelope.tick, snapshot_age_ms: 10 }));
    const name = u.pathname.slice(1);
    const asMd = u.searchParams.get('format') === 'md';
    if (name === 'all-info' && asMd) {
      const wanted = (u.searchParams.get('sections') ?? '').split(',').filter(Boolean);
      return send(200, wanted.map(s => goldenMd(s)).join('\n'), 'text/markdown');
    }
    const file = name === 'trade' ? 'trade_open' : name;      // the real capture has the trade window open
    if (!existsSync(path.join(FIX, `${file}.json`))) return send(404, '{"error":"unknown endpoint"}');
    if (asMd) return send(200, goldenMd(file), 'text/markdown');
    send(200, JSON.stringify({ ...envelope, data: fixture(file) }));
  });
  await new Promise<void>(r => srv.listen(0, '127.0.0.1', r));
  url = `http://127.0.0.1:${(srv.address() as AddressInfo).port}`;
  const server = createServer(new BridgeClient({ baseUrl: url, token: TOKEN, tokenSource: 'test' }));
  const [ct, st] = InMemoryTransport.createLinkedPair();
  client = new Client({ name: 'real-data', version: '1' });
  await server.connect(st); await client.connect(ct);
});
after(async () => { await client.close(); await new Promise<void>(r => srv.close(() => r())); });

function golden(name: string, actual: string): void {
  mkdirSync(GOLDEN, { recursive: true });
  const file = path.join(GOLDEN, `${name}.md`);
  if (process.env.UPDATE_GOLDEN === '1' || !existsSync(file)) { writeFileSync(file, actual); return; }
  assert.equal(actual.replace(/\r\n/g, '\n'), readFileSync(file, 'utf8').replace(/\r\n/g, '\n'), `tool output changed for ${name} (UPDATE_GOLDEN=1 if intended)`);
}

test('every tool answers on real data without errors or unrendered values', async () => {
  const { tools } = await client.listTools();
  for (const t of tools) {
    const args = t.name === 'get_section' ? { section: 'colonists' } : {};
    const r = await call(t.name, args); const out = text(r);
    assert.ok(!(r as { isError?: boolean }).isError, `${t.name}: ${out.slice(0, 200)}`);
    assert.ok(out.length > 40, `${t.name} returned almost nothing`);
    assert.ok(!/\bNaN\b|\[object|\bundefined\b/.test(out), `${t.name} contains an unrendered value`);
  }
  for (const s of SECTIONS) assert.ok(text(await call('get_section', { section: s })).length > 20, s);
});

test('colonist summary has one row per colonist and the work/schedule tables list every colonist', async () => {
  const colonists = fixture('colonists');
  const summary = text(await call('get_colonists'));
  for (const c of colonists) assert.ok(summary.includes(`| ${c.name} |`), `summary lacks ${c.name}`);
  assert.equal(summary.split('\n').filter(l => /^\| Colonist\d+ \|/.test(l)).length, colonists.length);
  const work = text(await call('get_work_schedules'));
  assert.match(work, /Manual priorities/);
  for (const c of colonists) assert.ok(work.includes(`| ${c.name} |`) && work.includes(c.schedule), `work table lacks ${c.name}`);
  golden('get_colonists', summary); golden('get_work_schedules', work);
});

test('assignments, bills and animals list every real row', async () => {
  const a = fixture('assignments'), b = fixture('bills'), an = fixture('animals');
  const asg = text(await call('get_assignments'));
  for (const c of a.colonists) assert.ok(asg.includes(`| ${c.name} |`), `assignments lack ${c.name}`);
  for (const p of a.outfits) assert.ok(asg.includes(`${p.name} (${p.colonists})`), `outfit ${p.name}`);
  const bills = text(await call('get_bills'));
  assert.match(bills, new RegExp(`${b.total_bills} bills on ${b.workbenches.length} workbenches`));
  for (const bench of b.workbenches) assert.ok(bills.includes(`### ${bench.bench}`), `bench ${bench.bench}`);
  const animals = text(await call('get_animals'));
  for (const t of an.training) assert.ok(animals.includes(`| ${t.name} |`), `animal ${t.name}`);
  assert.ok(!/undefined|\[object Object\]|NaN/.test(asg + bills + animals), 'no unrendered values');
  golden('get_assignments', asg); golden('get_bills', bills); golden('get_animals', animals);
});

test('research lists the finished projects and what can be started', async () => {
  const r = fixture('infrastructure').research; const t = text(await call('get_research'));
  assert.match(t, new RegExp(`Finished: ${r.finished} of ${r.total} projects`)); assert.match(t, new RegExp(`Finished projects \\(${r.finished_projects.length}\\)`));
  for (const a of r.available) assert.ok(t.includes(`| ${a.label} |`), `available ${a.label}`);
  golden('get_research', t);
});

test('rooms, logistics, dlc and conditions render every real row without unresolved values', async () => {
  const ro = fixture('rooms'), lo = fixture('logistics'), dl = fixture('dlc');
  const rooms = text(await call('get_rooms'));
  assert.match(rooms, new RegExp(`${ro.room_count} rooms; ${ro.beds.length} beds for people`));
  assert.equal(rooms.split('\n').filter(l => /^\| .* \| \d+ \| /.test(l)).length >= ro.rooms.length, true);
  for (const b of ro.beds.filter((x: any) => x.owners.length)) assert.ok(rooms.includes(b.owners[0]), `bed owner ${b.owners[0]}`);
  const logistics = text(await call('get_logistics'));
  assert.ok(logistics.includes(`Items waiting to be hauled: ${lo.backlogs.items_to_haul}.`)); for (const z of lo.storage.stockpiles) assert.ok(logistics.includes(`| ${z.name} |`), z.name);
  const dlc = text(await call('get_dlc'));
  assert.match(dlc, /Active: /); for (const x of dl.xenotypes) assert.ok(dlc.includes(`| ${x.name} |`), `xenotype ${x.name}`);
  const cond = text(await call('get_map_environment', { topics: ['conditions'] })); assert.match(cond, /conditions/);
  assert.ok(!/undefined|\[object Object\]|NaN/.test(rooms + logistics + dlc), 'no unrendered values');
  golden('get_rooms', rooms); golden('get_logistics', logistics); golden('get_dlc', dlc);
});

test('quest reward comparison adds split stacks and lists every option', async () => {
  const q = fixture('quests'); const out = text(await call('compare_quest_rewards'));
  for (const quest of q.offered.filter((x: any) => x.reward_choices.length > 0)) {
    assert.ok(out.includes(`### ${quest.name}`));
    assert.equal(out.split(`### ${quest.name}`)[1]!.split('\n### ')[0]!.split('\n').filter(l => /^\| #\d/.test(l)).length, quest.reward_choices.length);
  }
  assert.ok(!/([A-Za-z ]+) ×\d+, \1 ×\d+/.test(out), 'the same item appears twice in one option');
  golden('get_quests', text(await call('get_quests'))); golden('compare_quest_rewards', out);
});

test('trade: the open window lists both sides with filters', async () => {
  const t = fixture('trade_open');
  const all = text(await call('get_trade', { max_items: 300 }));
  assert.match(all, new RegExp(`Available to buy \\(${t.player_can_buy.length} of ${t.player_can_buy.length}\\)`));
  assert.match(all, new RegExp(`Available to sell \\(${t.player_can_sell.length} of ${t.player_can_sell.length}\\)`));
  const some = text(await call('get_trade', { side: 'sell', search: t.player_can_sell[0].label.split(' ')[0] }));
  assert.ok(!some.includes('Available to buy'));
  golden('get_trade', text(await call('get_trade')));
});

test('world, alerts and colony overview', async () => {
  const wm = fixture('world_map'); const world = text(await call('get_world', { limit: 8 }));
  assert.match(world, /Settlements per faction/);
  for (const f of wm.settlements_by_faction) assert.ok(world.includes(`| ${f.faction} |`), f.faction);
  const alerts = text(await call('get_alerts', { message_limit: 5 }));
  for (const a of fixture('alerts')) assert.ok(alerts.includes(a.label), a.label);
  const overview = text(await call('get_colony_overview'));
  assert.match(overview, /colonist summary/); assert.ok(overview.includes('# colony'));
  golden('get_world', world); golden('get_alerts', alerts);
});
