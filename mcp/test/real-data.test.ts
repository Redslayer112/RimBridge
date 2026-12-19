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
    if (name === 'snapshot' && asMd) {
      const wanted = (u.searchParams.get('sections') ?? '').split(',').filter(Boolean);
      return send(200, wanted.map(s => goldenMd(s)).join('\n'), 'text/markdown');
    }
    if (name === 'snapshot' && !asMd) {
      const data: Record<string, unknown> = {};
      for (const s of (u.searchParams.get('sections') ?? '').split(',').filter(Boolean)) if (existsSync(path.join(FIX, `${s}.json`))) data[s] = fixture(s);
      return send(200, JSON.stringify({ ...envelope, data }));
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

test('colonist summary has one row per person (prisoners in their own table) and the work/schedule tables list every colonist', async () => {
  const people = fixture('colonists'); const workers = people.filter((c: any) => c.kind !== 'prisoner'), prisoners = people.filter((c: any) => c.kind === 'prisoner');
  const summary = text(await call('get_colonists'));
  for (const c of people) assert.ok(summary.includes(`| ${c.name} |`), `summary lacks ${c.name}`);
  assert.equal(summary.split('\n').filter(l => /^\| (Colonist|Slave|Prisoner)\d+ \|/.test(l)).length, people.length);
  if (prisoners.length) { assert.ok(summary.includes('### Prisoners')); for (const p of prisoners) assert.ok(summary.split('### Prisoners')[1]!.includes(`| ${p.name} |`) && !summary.split('### Prisoners')[0]!.includes(`| ${p.name} |`), p.name); }
  const work = text(await call('get_colonists', { view: 'work' }));
  assert.match(work, /Manual priorities/);
  for (const c of workers) assert.ok(work.includes(`| ${c.name} |`) && work.includes(c.schedule), `work table lacks ${c.name}`);
  for (const p of prisoners) assert.ok(!work.includes(`| ${p.name} |`), 'prisoners have no work table row');
  const gear = text(await call('get_colonists', { view: 'gear' }));
  for (const c of people) assert.ok(gear.includes(`| ${c.name} |`), `gear table lacks ${c.name}`);
  for (const c of people.filter((x: any) => x.gear.weapon)) assert.ok(gear.includes(c.gear.weapon), `weapon of ${c.name}`);
  golden('get_colonists', summary); golden('get_colonists_work', work); golden('get_colonists_gear', gear);
});

test('assignments, bills and animals list every real row; people are not in the animal list', async () => {
  const a = fixture('assignments'), b = fixture('bills'), an = fixture('animals');
  const asg = text(await call('get_colonists', { view: 'assignments' }));
  for (const c of a.colonists) assert.ok(asg.includes(`| ${c.name} |`), `assignments lack ${c.name}`);
  for (const p of a.outfits) assert.ok(asg.includes(`${p.name} (${p.colonists})`), `outfit ${p.name}`);
  const bills = text(await call('get_base_status', { topics: ['production'] }));
  assert.match(bills, new RegExp(`${b.total_bills} bills on ${b.workbenches.length} workbenches`));
  for (const bench of b.workbenches) assert.ok(bills.includes(`### ${bench.bench}`), `bench ${bench.bench}`);
  const animals = text(await call('get_animals'));
  for (const t of an.training) assert.ok(animals.includes(`| ${t.name} |`), `animal ${t.name}`);
  assert.ok(!/Prisoners:|Slaves:/.test(animals));
  assert.ok(!/undefined|\[object Object\]|NaN/.test(asg + bills + animals), 'no unrendered values');
  golden('get_colonists_assignments', asg); golden('get_base_status_production', bills); golden('get_animals', animals);
});

test('research lists the finished projects and what can be started', async () => {
  const r = fixture('infrastructure').research; const t = text(await call('get_base_status', { topics: ['research'] }));
  assert.match(t, new RegExp(`Finished: ${r.finished} of ${r.total} projects`)); assert.match(t, new RegExp(`Finished projects \\(${r.finished_projects.length}\\)`));
  for (const a of r.available) assert.ok(t.includes(`| ${a.label} |`), `available ${a.label}`);
  golden('get_base_status_research', t);
});

test('rooms, logistics, dlc and conditions render every real row without unresolved values', async () => {
  const ro = fixture('rooms'), lo = fixture('logistics'), dl = fixture('dlc');
  const rooms = text(await call('get_rooms'));
  assert.match(rooms, new RegExp(`${ro.room_count} rooms; ${ro.beds.length} beds for people`));
  assert.equal(rooms.split('\n').filter(l => /^\| .* \| \d+ \| /.test(l)).length >= ro.rooms.length, true);
  for (const b of ro.beds.filter((x: any) => x.owners.length)) assert.ok(rooms.includes(b.owners[0]), `bed owner ${b.owners[0]}`);
  for (const r of ro.rooms.filter((x: any) => Object.keys(x.furniture ?? {}).length)) assert.ok(rooms.includes(Object.entries(r.furniture)[0]!.join(' ')), `furniture of the ${r.role}`);
  const logistics = text(await call('get_base_status', { topics: ['logistics'] }));
  assert.ok(logistics.includes(`Items waiting to be hauled: ${lo.backlogs.items_to_haul}.`)); for (const z of lo.storage.stockpiles) assert.ok(logistics.includes(`| ${z.name} |`), z.name);
  const dlc = text(await call('get_dlc'));
  assert.match(dlc, /Active: /); for (const x of dl.xenotypes) assert.ok(dlc.includes(`| ${x.name} |`), `xenotype ${x.name}`);
  const cond = text(await call('get_map_environment', { topics: ['conditions'] })); assert.match(cond, /conditions/);
  assert.ok(!/undefined|\[object Object\]|NaN/.test(rooms + logistics + dlc), 'no unrendered values');
  golden('get_rooms', rooms); golden('get_base_status_logistics', logistics); golden('get_dlc', dlc);
});

test('quests: the reward comparison adds split stacks and lists every option', async () => {
  const q = fixture('quests'); const full = text(await call('get_quests', { state: 'offered' }));
  const out = full.includes('## Reward options') ? full.split('## Reward options')[1]! : '';
  for (const quest of q.offered.filter((x: any) => x.reward_choices.length > 0)) {
    assert.ok(out.includes(`### ${quest.name}`), quest.name);
    assert.equal(out.split(`### ${quest.name}`)[1]!.split('\n### ')[0]!.split('\n').filter(l => /^\| #\d/.test(l)).length, quest.reward_choices.length);
  }
  assert.ok(!/([A-Za-z ]+) ×\d+, \1 ×\d+/.test(out), 'the same item appears twice in one option');
  golden('get_quests', text(await call('get_quests')));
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

test('world, alerts (with hostiles and events) and the colony header of the checkup', async () => {
  const wm = fixture('world_map'); const world = text(await call('get_world', { limit: 8 }));
  assert.match(world, /Settlements per faction/);
  for (const f of wm.settlements_by_faction) assert.ok(world.includes(`| ${f.faction} |`), f.faction);
  const alerts = text(await call('get_alerts', { message_limit: 5 }));
  for (const a of fixture('alerts')) assert.ok(alerts.includes(a.label), a.label);
  const header = text(await call('get_colony_checkup')).split('\n').find(l => l.startsWith('**Colony:**')) ?? '';
  assert.ok(header.includes(`${fixture('colony').population} colonists`) && header.includes(String(fixture('colony').wealth_total)), header);
  golden('get_world', world); golden('get_alerts', alerts);
});

test('colony checkup on the real colony: stable findings with evidence, no unresolved values', async () => {
  const t = text(await call('get_colony_checkup'));
  assert.match(t, /\d+ critical, \d+ warnings, \d+ notes\./); assert.match(t, /\(see get_[a-z_]+/);
  assert.ok(!/undefined|\[object Object\]|NaN/.test(t), 'no unresolved values');
  const food = fixture('resources').total_nutrition_days_approx;
  if (food < 5) assert.ok(t.includes(`${food} days of human-edible nutrition`), 'food finding quotes the real number');
  golden('get_colony_checkup', t);
});

// ---------------------------------------------------------------------------------------------------------------------------------
// Scenario checks. Each one is a question a player would ask, with the answer computed independently from the real capture, then
// checked against what the tools print. They show that the tool output is sufficient and correct for the question; they do not
// measure how well a language model reasons about it.

const homeColonists = () => fixture('colonists').filter((c: any) => String(c.location).startsWith('map') && c.kind !== 'prisoner');       // prisoners are in their own table

test('scenario: "who is closest to a mental break?" is answerable and correct from get_colonists', async () => {
  const rows = homeColonists().map((c: any) => ({ name: c.name, margin: Math.round((c.needs.mood - c.needs.mood_break_min) * 100) })).sort((a: any, b: any) => a.margin - b.margin);
  const t = text(await call('get_colonists'));
  const line = t.split('\n').find(l => l.startsWith(`| ${rows[0].name} |`))!;
  assert.ok(line.includes(`${rows[0].margin} pts above break`), `${rows[0].name}: ${line}`);
  const diag = text(await call('get_colony_checkup'));
  for (const r of rows.filter((x: any) => x.margin <= 10 && x.margin >= 0)) assert.ok(diag.includes(`**${r.name} is within 10 points of a mental break**`), `diagnostics miss ${r.name}`);
});

test('scenario: "how many days of food are left and is anything rotting?"', async () => {
  const days = fixture('resources').total_nutrition_days_approx, sp = fixture('logistics').spoilage;
  const base = text(await call('get_base_status', { topics: ['resources'] }));
  assert.ok(base.includes(String(days)), 'the resources topic prints the food days');
  const rotting = sp.already_rotting + sp.rotting_within_2_days;
  const log = text(await call('get_base_status', { topics: ['logistics'] })); assert.ok(log.includes(`${sp.rotting_within_2_days} rot within 2 days, ${sp.already_rotting} already rotting`));
  const diag = text(await call('get_colony_checkup')); assert.equal(diag.includes(`${rotting} food stacks are rotting or about to rot`), rotting > 0);
});

test('scenario: "which production is stuck?" lists exactly the suspended bills and unpowered benches', async () => {
  const b = fixture('bills');
  const suspended = b.workbenches.flatMap((w: any) => w.bills.filter((x: any) => x.suspended)).length;
  const t = text(await call('get_base_status', { topics: ['production'] }));
  assert.equal(t.split('\n').filter(l => l.includes('| SUSPENDED')).length, suspended);
  assert.equal(t.includes('(NO POWER)'), b.workbenches.some((w: any) => w.powered === false));
  const diag = text(await call('get_colony_checkup'));
  assert.equal(diag.includes(`${suspended} bill${suspended === 1 ? ' is' : 's are'} suspended`), suspended > 0);
});

test('scenario: "who has no bed?" matches the owners computed from the capture, colonists and slaves apart', async () => {
  const owners = new Set(fixture('rooms').beds.flatMap((x: any) => x.owners));
  const lacking = (kind: string) => homeColonists().filter((c: any) => c.kind === kind).map((c: any) => c.name).filter((n: string) => !owners.has(n));
  const t = text(await call('get_rooms'));
  const colonists = lacking('colonist'), slaves = lacking('slave');
  assert.equal(t.includes('Every colonist has an assigned bed.'), colonists.length === 0);
  if (colonists.length) assert.ok(t.includes(`Colonists without an assigned bed: ${colonists.join(', ')}.`));
  if (slaves.length) assert.ok(t.includes(`Slaves without an assigned bed: ${slaves.join(', ')}.`)); else assert.ok(!t.includes('Slaves without'));
  for (const p of fixture('colonists').filter((c: any) => c.kind === 'prisoner')) assert.ok(!t.includes(`without an assigned bed: ${p.name}`), 'prisoners are not listed as lacking a bed');
});

test('scenario: "who can cover which essential work?" is consistent between the work table and the checkup', async () => {
  const types = ['Doctor', 'Cooking', 'Hauling', 'Cleaning', 'Firefighter'];
  const diag = text(await call('get_colony_checkup')); const work = text(await call('get_colonists', { view: 'work' }));
  for (const type of types) {
    const covering = homeColonists().filter((c: any) => c.work.priorities[type] !== undefined && !c.work.cannot_do.includes(type) && !c.downed && !c.mental_state && (!c.work.manual_priorities || c.work.priorities[type] <= 2));
    assert.equal(diag.includes(`Nobody covers ${type} work`), covering.length === 0, type);
    for (const c of covering.slice(0, 2)) assert.ok(work.includes(`| ${c.name} |`), `work table lists ${c.name}`);
  }
});

test('scenario: "are there threats?" and "who can treat the wounded?"', async () => {
  const hostiles = fixture('threats').hostiles_visible.reduce((s: number, h: any) => s + h.count, 0);
  const diag = text(await call('get_colony_checkup'));
  assert.equal(diag.includes(`${hostiles} hostile${hostiles === 1 ? ' is' : 's are'} visible`), hostiles > 0);
  const patients = homeColonists().filter((c: any) => c.injuries.some((i: any) => i.needs_treatment)).map((c: any) => c.name);
  if (patients.length) { const line = diag.split('\n').find(l => /need(s)? treatment/.test(l))!; for (const p of patients) assert.ok(line.includes(p), `patient ${p}`); }
});

test('map environment: ore veins are listed from uncovered cells only and match the counts', async () => {
  const tile = fixture('tile'); const t = text(await call('get_map_environment', { topics: ['tile'] }));
  assert.match(t, /ore_veins|ore veins/i);
  for (const v of tile.ore_veins.slice(0, 3)) assert.ok(t.includes(v.direction), `vein direction ${v.direction}`);
  const perType: Record<string, number> = {}; for (const v of tile.ore_veins) perType[v.ore] = (perType[v.ore] ?? 0) + v.cells;
  for (const [ore, n] of Object.entries(perType)) assert.ok(n <= tile.ore_cells[ore], `${ore} veins ${n} <= counted ${tile.ore_cells[ore]}`);
});
