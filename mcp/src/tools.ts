import type { McpServer } from '@modelcontextprotocol/server';
import * as z from 'zod/v4';
import type { BridgeClient } from './client.ts';
import { BridgeError } from './client.ts';
import { SECTIONS, SECTION_HELP } from './sections.ts';
import { checkColony, checkupMd } from './checkup.ts';
import { referenceMd, topicIds } from './reference.ts';
import { asArray, asObj, banner, fail, mdTable, num, ok, pct, str, ticksToDays, type Json, type ToolResult } from './format.ts';

const READ_ONLY = { readOnlyHint: true, idempotentHint: true, destructiveHint: false, openWorldHint: false } as const;
const guard = async (fn: () => Promise<string>): Promise<ToolResult> => { try { return ok(await fn()); } catch (e) { return fail(e); } };
const clip = (s: string, n: number): string => (s.length > n ? s.slice(0, n - 1) + '…' : s);
const lower = (s: unknown): string => str(s).toLowerCase();

// ---------- pure formatters (exported for tests) ----------

/** Compact one-row-per-colonist table: the cheapest way to see who needs attention. */
export function colonistSummary(people: Json[], names?: string[]): string {
  const want = (names ?? []).map(n => n.toLowerCase());
  const pick = (l: Json[]): Json[] => (want.length ? l.filter(c => want.some(w => lower(c.name).includes(w) || lower(c.full_name).includes(w))) : l);
  const kindOf = (c: Json): string => str(c.kind) || 'colonist';
  const colonists = pick(people.filter(c => kindOf(c) === 'colonist')), slaves = pick(people.filter(c => kindOf(c) === 'slave')), prisoners = pick(people.filter(c => kindOf(c) === 'prisoner'));
  const worstThoughts = (c: Json): string => asArray(c.mood_thoughts).filter(t => (num(t.mood_offset) ?? 0) < 0)
    .sort((a, b) => (num(a.mood_offset) ?? 0) - (num(b.mood_offset) ?? 0)).slice(0, 2).map(t => `${str(t.label)} (${t.mood_offset})`).join('; ');
  const healthNote = (c: Json): string => {
    const conds = asArray(c.injuries);   // visible health conditions: fresh wounds, but also old scars and chronic issues
    const treat = conds.filter(i => i.needs_treatment === true).length, bleeding = conds.filter(i => i.bleeding === true).length;
    const perm = conds.filter(i => i.permanent === true).length;
    return [treat ? `${treat} ${treat === 1 ? 'needs' : 'need'} treatment` : '', bleeding ? `${bleeding} bleeding` : '',
      // older mod versions do not report "permanent": fall back to the plain count
      conds.length && !treat && !bleeding ? `${conds.length} condition${conds.length === 1 ? '' : 's'}${perm ? `, ${perm} permanent` : ''}` : ''].filter(Boolean).join(', ');
  };
  const workerTable = (list: Json[]): string => mdTable(['colonist', 'mood', 'health', 'state', 'doing', 'best skills', 'traits', 'worst thoughts', 'where'], list.map(c => {
    const needs = asObj(c.needs);
    const mood = num(needs.mood), brk = num(needs.mood_break_min);
    const margin = mood !== undefined && brk !== undefined ? `${Math.round((mood - brk) * 100)} pts above break` : '';
    const state = [c.downed ? 'DOWNED' : '', c.drafted ? 'drafted' : '', c.mental_state ? `MENTAL: ${str(c.mental_state)}` : ''].filter(Boolean).join(', ');
    const skills = Object.entries(asObj(c.skills))
      .map(([k, v]) => ({ k, v: str(v), lvl: parseInt(str(v), 10) }))
      .filter(s => Number.isFinite(s.lvl) && s.lvl >= 8)
      .sort((a, b) => b.lvl - a.lvl).slice(0, 3).map(s => `${s.k} ${s.v}`).join(', ');
    const hn = healthNote(c);
    return [c.name, `${pct(mood)} (${margin})`, pct(c.health_pct) + (hn ? ` (${hn})` : ''), state, c.job, skills, Array.isArray(c.traits) ? (c.traits as unknown[]).join(', ') : '', worstThoughts(c), c.location];
  }));
  const parts: string[] = [];
  const grouped = (slaves.length > 0 ? 1 : 0) + (prisoners.length > 0 ? 1 : 0) > 0;     // headings only when more than one kind of person is listed
  if (colonists.length || !grouped) parts.push((grouped ? '### Colonists (free)\n\n' : '') + (colonists.length ? workerTable(colonists) : 'No colonist matches.'));
  if (slaves.length) parts.push(`### Slaves (work for the colony, can rebel)\n\n${workerTable(slaves).replace('| colonist |', '| slave |')}`);
  if (prisoners.length) {
    const prows = prisoners.map(c => {
      const pr = asObj(c.prisoner), needs = asObj(c.needs), hn = healthNote(c);
      return [c.name, pct(c.health_pct) + (hn ? ` (${hn})` : ''), pr.mode ?? '', pr.resistance ?? '', needs.mood !== undefined ? pct(needs.mood) : '', worstThoughts(c)];
    });
    parts.push(`### Prisoners (captives; they do not work)\n\n${mdTable(['prisoner', 'health', 'interaction mode', 'resistance', 'mood', 'worst thoughts'], prows)}`);
  }
  return parts.join('\n\n');
}

/** What each person wears and wields, with the worst apparel condition. */
export function gearMd(people: Json[], names?: string[]): string {
  const want = (names ?? []).map(n => n.toLowerCase());
  const list = want.length ? people.filter(c => want.some(w => lower(c.name).includes(w))) : people;
  if (list.length === 0) return 'No colonist matches.';
  const rows = list.map(c => {
    const g = asObj(c.gear), apparel = Array.isArray(g.apparel) ? (g.apparel as unknown[]).map(x => str(x)) : [];
    const cond = apparel.map(a => ({ a, p: /(\d+)%\)/.exec(a)?.[1] })).filter(x => x.p !== undefined).map(x => ({ a: x.a.replace(/\s*\(.*$/, ''), p: Number(x.p) }));
    const worn = cond.filter(x => x.p < 50).map(x => `${x.a} ${x.p}%`).join(', ');
    return [c.name, str(c.kind) || 'colonist', g.weapon ?? '(unarmed)', apparel.join('; ') || '(no apparel)', worn || ''];
  });
  return mdTable(['person', 'role', 'weapon', 'apparel (quality, condition)', 'worn out (under 50%)'], rows);
}

/** Split the bridge's colonists markdown into the header and one block per colonist ("### Name"). */
export function splitColonistsMd(md: string): { head: string; blocks: { name: string; text: string }[] } {
  const parts = md.split(/\n(?=### )/);
  const head = parts.shift() ?? '';
  return { head, blocks: parts.map(p => ({ name: p.split('\n', 1)[0]!.replace(/^###\s*/, '').trim(), text: p.trimEnd() })) };
}


/** Assign tab: policies in use, allowed areas and each colonist's assignments. */
export function assignmentsMd(data: Json, names?: string[]): string {
  const want = (names ?? []).map(n => n.toLowerCase());
  const all = asArray(data.colonists);
  const list = want.length ? all.filter(c => want.some(w => lower(c.name).includes(w))) : all;
  if (list.length === 0) return 'No colonist matches.';
  const policyLine = (label: string, items: Json[]) => `${label}: ${items.map(p => `${str(p.name)} (${num(p.colonists) ?? 0})`).join(', ') || '(none)'}`;
  const areas = asArray(data.areas).map(a => `${str(a.name)} (${num(a.cells) ?? 0} cells)`).join(', ') || '(none)';
  const head = [policyLine('Outfits', asArray(data.outfits)), policyLine('Drug policies', asArray(data.drug_policies)), policyLine('Food policies', asArray(data.food_policies)),
    asArray(data.reading_policies).length ? policyLine('Reading policies', asArray(data.reading_policies)) : '', `Areas: ${areas}`].filter(Boolean).join('\n');
  const mixed = list.some(c => (str(c.kind) || 'colonist') !== 'colonist');
  const rows = list.map(c => (mixed ? [c.name, str(c.kind) || 'colonist'] : [c.name]).concat([c.outfit, c.drug_policy, c.food_policy, c.reading_policy, c.allowed_area, c.hostility_response] as never[]));
  return `${head}\n(The number after a policy is how many colonists use it.)\n\n${mdTable([...(mixed ? ['person', 'role'] : ['colonist']), 'outfit', 'drugs', 'food', 'reading', 'allowed area', 'when threatened'], rows)}`;
}

/** Bills on workbenches, one table per bench. */
export function billsMd(data: Json): string {
  const benches = asArray(data.workbenches);
  if (benches.length === 0) return 'No workbench has bills.';
  const mode = (b: Json): string => {
    const m = str(b.repeat_mode);
    if (m === 'RepeatCount') return `make ${num(b.remaining) ?? '?'}`;
    if (m === 'TargetCount') return `keep ${num(b.target) ?? '?'} in stock${b.pause_when_satisfied === true ? `, resume below ${num(b.unpause_below) ?? '?'}` : ''}`;
    if (m === 'Forever') return 'repeat forever';
    return m || '';
  };
  const out = benches.map(bench => {
    const bills = asArray(bench.bills);
    const rows = bills.map(b => [b.label ?? b.recipe, mode(b),
      [b.suspended === true ? 'SUSPENDED' : '', b.paused === true ? 'paused' : '', b.should_do_now === false && b.suspended !== true && b.paused !== true ? 'not due now' : ''].filter(Boolean).join(', ') || 'active',
      b.ingredient_radius !== undefined ? `${str(b.ingredient_radius)} cells` : 'anywhere', `${str(b.skill_min)}-${str(b.skill_max)}`]);
    return `### ${str(bench.bench)}${bench.powered === false ? ' (NO POWER)' : ''}\n\n${mdTable(['bill', 'amount', 'state', 'ingredient range', 'skill range'], rows)}`;
  });
  return `${num(data.total_bills) ?? 0} bills on ${benches.length} workbenches.\n\n${out.join('\n\n')}`;
}

/** Colony animals with training state per animal (prisoners and slaves are listed by get_colonists). */
export function animalsMd(data: Json, names?: string[]): string {
  const want = (names ?? []).map(n => n.toLowerCase());
  const training = asArray(data.training);
  const list = want.length ? training.filter(a => want.some(w => lower(a.name).includes(w) || lower(a.kind).includes(w))) : training;
  const species = Object.entries(asObj(data.colony_animals)).map(([k, v]) => `${k} ${str(v)}`).join(', ') || '(none)';
  const join = (v: unknown): string => (Array.isArray(v) ? (v as unknown[]).join(', ') : '');
  const rows = list.map(a => [a.name, a.kind, a.life_stage, a.master ?? '', a.allowed_area, join(a.learned), join(a.can_learn)]);
  const more = training.length >= 80 ? '\nThe list is limited to the first 80 animals.' : '';
  return `Colony animals: ${species}\n\n${list.length ? mdTable(['animal', 'kind', 'stage', 'master', 'allowed area', 'trained', 'can still learn'], rows) : 'No animal matches.'}${more}`;
}

/** Research: current project, what can be started now and what is finished. */
export function researchMd(infrastructure: Json): string {
  const r = asObj(infrastructure.research);
  if (Object.keys(r).length === 0) return 'No research data.';
  const cur = r.current_label !== undefined ? `${str(r.current_label)}: ${pct(r.progress_pct)} done, cost ${str(r.cost)}` : 'none selected';
  const available = asArray(r.available);
  // older mod versions report only def names
  const rows = available.length ? available.map(a => [a.label ?? a.def, a.cost, a.tech_level]) : asArray(r.available_now).map(n => [n, '', '']);
  const finished = Array.isArray(r.finished_projects) ? (r.finished_projects as unknown[]).map(x => str(x)) : [];
  return [`Current project: ${cur}`, `Finished: ${str(r.finished)} of ${str(r.total)} projects.`, '',
    rows.length ? `Can be started now:\n\n${mdTable(['project', 'cost', 'tech level'], rows)}` : 'No project can be started now.', '',
    finished.length ? `Finished projects (${finished.length}): ${finished.join(', ')}.` : 'The list of finished projects is not available (older mod version).'].join('\n');
}

/** Rooms with their quality stats and every bed with its owners. `colonistNames` (optional) adds the colonists who own no bed. */
export function roomsMd(data: Json, people?: Json[]): string {
  const rooms = asArray(data.rooms), beds = asArray(data.beds);
  if (rooms.length === 0 && beds.length === 0) return 'No rooms.';
  const join = (v: unknown): string => (Array.isArray(v) ? (v as unknown[]).join(', ') : '');
  const stat = (r: Json, k: string): string => (r[k] === undefined ? '' : `${str(r[k])}${r[`${k}_stage`] ? ` (${str(r[`${k}_stage`])})` : ''}`);
  const furn = (r: Json): string => Object.entries(asObj(r.furniture)).map(([k, v]) => `${k} ${str(v)}`).join(', ');
  const rows = rooms.map(r => [r.role ?? '(none)', r.cells, stat(r, 'impressiveness'), stat(r, 'beauty'), stat(r, 'cleanliness'), stat(r, 'space'), `${str(r.temperature_c)} C`, join(r.owners), furn(r), r.prison_cell === true ? 'prison cell' : '']);
  const owned = new Set(beds.flatMap(b => (Array.isArray(b.owners) ? (b.owners as unknown[]).map(x => str(x)) : [])));
  const without = (kind: string): string[] => (people ?? []).filter(c => (str(c.kind) || 'colonist') === kind).map(c => str(c.name)).filter(n => !owned.has(n));
  const noBed = without('colonist'), noBedSlaves = without('slave');
  const bedRows = beds.map(b => [b.bed, join(b.owners) || '(unassigned)', b.room_role ?? '', b.room_impressiveness ?? '', [b.medical === true ? 'medical' : '', b.for_prisoners === true ? 'prisoners' : '', b.for_slaves === true ? 'slaves' : ''].filter(Boolean).join(', ')]);
  const free = beds.filter(b => (Array.isArray(b.owners) ? b.owners.length : 0) === 0 && b.medical !== true && b.for_prisoners !== true).length;
  const notes = [`${num(data.room_count) ?? rooms.length} rooms; ${beds.length} beds for people${num(data.animal_sleeping_spots) ? ` (${num(data.animal_sleeping_spots)} animal sleeping spots not listed)` : ''}; ${free} ordinary beds without an owner.`,
    noBed.length ? `Colonists without an assigned bed: ${noBed.join(', ')}.` : people ? 'Every colonist has an assigned bed.' : '',
    noBedSlaves.length ? `Slaves without an assigned bed: ${noBedSlaves.join(', ')}.` : ''].filter(Boolean).join('\n');
  return `${notes}\n\n${mdTable(['room', 'cells', 'impressiveness', 'beauty', 'cleanliness', 'space', 'temperature', 'owners', 'furniture', 'note'], rows)}\n\n### Beds\n\n${mdTable(['bed', 'owners', 'room', 'room impressiveness', 'type'], bedRows)}`;
}

/** Defense, storage, work backlogs and food spoilage. */
export function logisticsMd(data: Json): string {
  const d = asObj(data.defense), st = asObj(data.storage), bl = asObj(data.backlogs), sp = asObj(data.spoilage);
  const kv = (o: unknown): string => Object.entries(asObj(o)).map(([k, v]) => `${k} ${str(v)}`).join(', ') || 'none';
  const stock = asArray(st.stockpiles).map(z => [z.name, z.cells, z.priority, z.allows, z.stored_stacks]);
  const shelves = asArray(st.shelves).map(z => [z.storage, z.priority, z.allows, z.stored_stacks]);
  return [`## Defense\nTurrets: ${kv(d.turrets)}. Traps: ${str(d.traps)}. Walls and barricades: ${kv(d.walls_and_barricades)}.`,
    `## Work backlogs\nItems waiting to be hauled: ${str(bl.items_to_haul)}. Filth to clean: ${str(bl.filth_to_clean)}. Buildings to repair: ${str(bl.buildings_to_repair)}. Blueprints waiting: ${str(bl.blueprints_waiting)}. Construction frames: ${str(bl.construction_frames)}.\nOrders (designations): ${kv(bl.designations)}.`,
    `## Food spoilage\n${str(sp.perishable_stacks)} perishable stacks: ${str(sp.rotting_within_2_days)} rot within 2 days, ${str(sp.already_rotting)} already rotting.`,
    `## Stockpile zones\n\n${stock.length ? mdTable(['zone', 'cells', 'priority', 'allows', 'stacks stored'], stock) : 'none'}`,
    `## Shelves and other storage buildings\n\n${shelves.length ? mdTable(['building', 'priority', 'allows', 'stacks stored'], shelves) : 'none'}`].join('\n\n');
}

/** Biotech, Ideology and Royalty data; sections of inactive DLCs are skipped. */
export function dlcMd(data: Json): string {
  const out: string[] = [];
  const list = (v: unknown): string => (Array.isArray(v) ? (v as unknown[]).map(x => str(x)).join(', ') : '');
  out.push(`Active: ${['biotech', 'ideology', 'royalty'].filter(k => data[k] === true).join(', ') || 'none of Biotech, Ideology and Royalty'}.`);
  if (data.biotech === true) {
    const xs = asArray(data.xenotypes).map(x => [x.name, x.xenotype, list(x.genes)]);
    out.push(`## Biotech\n\n${xs.length ? mdTable(['colonist', 'xenotype', 'active genes'], xs) : 'No colonist has genes.'}`);
    const ms = asArray(data.mechanitors).map(m => [m.name, `${str(m.bandwidth_used)} / ${str(m.bandwidth_total)}`, list(m.controlled_mechs)]);
    out.push(ms.length ? `Mechanitors:\n\n${mdTable(['mechanitor', 'bandwidth used / total', 'controlled mechs'], ms)}` : 'No mechanitor.');
    const mechs = list(data.colony_mechs); out.push(`Colony mechs: ${mechs || 'none'}.`);
  }
  const ideo = asObj(data.ideoligion);
  if (data.ideology === true && Object.keys(ideo).length) {
    const roles = asArray(ideo.roles).map(r => `${str(r.role)}: ${list(r.pawns) || '(vacant)'}`).join('; ');
    out.push(`## Ideology\n\nIdeoligion ${str(ideo.name)} (culture ${str(ideo.culture)}). Memes: ${list(ideo.memes) || 'none'}.\nRoles: ${roles || 'none'}.\nPrecepts: ${list(ideo.precepts) || 'none'}.`);
  }
  if (data.royalty === true) {
    const rs = asArray(data.royalty_colonists).map(r => [r.name, r.title ?? '', r.faction ?? '', r.favor ?? '', r.psylink_level ?? '', list(r.permits)]);
    out.push(`## Royalty\n\n${rs.length ? mdTable(['colonist', 'title', 'faction', 'favor', 'psylink level', 'permits'], rs) : 'No colonist has a title, a psylink or a permit.'}`);
  }
  return out.join('\n\n');
}

/** Building inventory: counts by type, beds, turrets and zones. Research and rooms have their own views. */
export function buildingsMd(infra: Json): string {
  const b = Object.entries(asObj(infra.buildings)).map(([k, v]) => [k, v]);
  const zones = asArray(infra.zones).map(z => [z.type, z.name, z.cells]);
  return `Beds: ${str(infra.beds)}. Turrets: ${str(infra.turrets)}. Rooms: ${str(infra.rooms)} (details: get_rooms).\n\n### Buildings by type\n\n${b.length ? mdTable(['building', 'count'], b.slice(0, 40)) : 'none'}\n\n### Zones\n\n${zones.length ? mdTable(['type', 'name', 'cells'], zones) : 'none'}`;
}

/** One header line for the checkup: the state of the colony in a few facts. */
export function colonyHeaderMd(colony: Json, world: Json, map: Json, people: Json[] = []): string {
  const t = asObj(world.time);
  const count = (k: string): number => people.filter(c => (str(c.kind) || 'colonist') === k).length;
  const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;
  const folks = people.length
    ? [plural(count('colonist'), 'colonist', 'colonists'), count('slave') ? plural(count('slave'), 'slave', 'slaves') : '', count('prisoner') ? plural(count('prisoner'), 'prisoner', 'prisoners') : ''].filter(Boolean).join(', ')
    : (colony.population !== undefined ? `${str(colony.population)} colonists` : '');
  const parts = [t.season !== undefined ? `${str(t.season)} of year ${str(t.year)}, hour ${str(t.hour)}${t.is_night === true ? ' (night)' : ''}` : '',
    colony.days_passed !== undefined ? `day ${str(colony.days_passed)} of the colony` : '', folks,
    colony.wealth_total !== undefined ? `wealth ${str(colony.wealth_total)}` : '', colony.storyteller !== undefined ? `${str(colony.storyteller)}, ${str(colony.difficulty)}` : '',
    map.weather !== undefined ? `${str(map.weather)}, ${str(map.outdoor_temp_c)} C outdoors` : ''].filter(Boolean);
  return parts.length ? `**Colony:** ${parts.join('; ')}.` : '';
}

/** Work-tab priorities and schedules, one row per colonist. */
export function workSchedulesMd(people: Json[], names?: string[]): string {
  const colonists = people.filter(c => str(c.kind) !== 'prisoner');       // prisoners have no work or schedule tab
  const want = (names ?? []).map(n => n.toLowerCase());
  const list = want.length ? colonists.filter(c => want.some(w => lower(c.name).includes(w))) : colonists;
  if (list.length === 0) return 'No colonist matches.';
  const manual = list.some(c => asObj(c.work).manual_priorities === true);
  const rows = list.map(c => {
    const work = asObj(c.work);
    const byPriority = new Map<number, string[]>();
    for (const [k, v] of Object.entries(asObj(work.priorities))) { const n = Number(v); if (Number.isFinite(n)) byPriority.set(n, [...(byPriority.get(n) ?? []), k]); }
    const pr = [...byPriority.entries()].sort((a, b) => a[0] - b[0]).map(([n, ks]) => manual ? `${n}: ${ks.join(', ')}` : ks.join(', ')).join('; ');
    return [c.name, str(c.kind) || 'colonist', c.schedule_now, c.schedule, pr || '(none)', Array.isArray(work.cannot_do) ? (work.cannot_do as unknown[]).join(', ') : ''];
  });
  const mixed = list.some(c => (str(c.kind) || 'colonist') !== 'colonist');                      // a role column only when slaves are listed
  const strip = (r: unknown[]): unknown[] => (mixed ? r : r.filter((_, i) => i !== 1));
  const mode = manual ? 'Manual priorities (1 = highest, 4 = lowest).' : 'Simple mode: work types are enabled or disabled; there are no numeric priorities.';
  const same = new Set(rows.map(r => String(r[3]))).size === 1 && list.length > 1 ? `\nAll listed people share the same schedule: ${rows[0]![3]}.` : '';
  return `${mode}${same}\n\n${mdTable(mixed ? ['person', 'role', 'now', 'schedule (hours 0-23)', 'work priorities', 'cannot do'] : ['colonist', 'now', 'schedule (hours 0-23)', 'work priorities', 'cannot do'], rows.map(strip))}`;
}

export function questsMd(data: Json, which: 'offered' | 'active' | 'all'): string {
  const out: string[] = [];
  const one = (q: Json): string => {
    const reqs = asArray(q.requirements);
    const unmet = reqs.filter(r => r.met === false).map(r => str(r.reason) || str(r.type));
    const opts = asArray(q.reward_choices);
    const lines = [`### ${str(q.name)} (id ${str(q.id)})`,
      `- state: ${str(q.state)}${q.ticks_until_expiry != null && num(q.ticks_until_expiry)! >= 0 ? ` | expires in ${ticksToDays(q.ticks_until_expiry)}` : ''}`,
      `- factions: ${asArray(q.factions).join(', ') || '(none)'}`];
    if (unmet.length) lines.push(`- CANNOT ACCEPT YET: ${unmet.join('; ')}`);
    else if (reqs.length) lines.push('- requirements: all met');
    if (opts.length) lines.push(`- reward options: ${opts.length} (compared in the Reward options section)`);
    lines.push(`- description: ${clip(str(q.description), 500)}`);
    return lines.join('\n');
  };
  if (which !== 'active') { out.push('## Offered quests'); const o = asArray(data.offered); out.push(o.length ? o.map(one).join('\n\n') : '_none_'); }
  if (which !== 'offered') { out.push('## Active quests'); const a = asArray(data.active); out.push(a.length ? a.map(one).join('\n\n') : '_none_'); }
  return out.join('\n\n');
}

export function compareRewardsMd(data: Json, query?: string): string {
  const q = lower(query);
  const quests = asArray(data.offered).filter(x => asArray(x.reward_choices).length > 0)
    .filter(x => !q || lower(x.name).includes(q) || str(x.id) === q);
  if (quests.length === 0) return q ? `No offered quest matching "${query}" has reward options.` : 'No offered quest has reward options right now.';
  return quests.map(x => {
    const opts = asArray(x.reward_choices);
    const best = Math.max(...opts.map(o => num(o.total_market_value) ?? 0));
    const rows = opts.map(o => {
      const rewards = asArray(o.rewards).map(r => {
        const totals = new Map<string, number>();            // the game splits big rewards into many stacks: add them up
        for (const i of asArray(r.items)) totals.set(str(i.label), (totals.get(str(i.label)) ?? 0) + (num(i.count) ?? 0));
        const items = [...totals].map(([label, n]) => `${label} ×${n}`).join(', ');
        return items || clip(str(r.description), 120) || str(r.type);
      }).join(' + ');
      const v = num(o.total_market_value) ?? 0;
      return [`#${str(o.option)}${v === best && opts.length > 1 ? ' ★' : ''}`, v, rewards];
    });
    return `### ${str(x.name)}\n${mdTable(['option', 'market value', 'rewards'], rows)}\n_(★ = highest market value; the value is the game's estimate and does not reflect the colony's needs.)_`;
  }).join('\n\n');
}

export function tradeMd(data: Json, side: 'buy' | 'sell' | 'both', search: string | undefined, max: number, sort: 'price' | 'name'): string {
  if (!data.window_open) {
    const ships = asArray(data.orbital_traders).map(s => `${str(s.name)}${s.faction ? ` (${str(s.faction)})` : ''}`);
    return `No trade window is open: offers and prices are known only while trading.${ships.length ? `\nTraders contactable now: ${ships.join('; ')}.` : ''}`;
  }
  const t = asObj(data.trader);
  const q = lower(search);
  const pick = (rows: Json[]): Json[] => {
    let r = q ? rows.filter(x => lower(x.label).includes(q) || lower(x.item).includes(q)) : rows;
    r = [...r].sort((a, b) => sort === 'name' ? str(a.label).localeCompare(str(b.label)) : (num(b.price_each) ?? 0) - (num(a.price_each) ?? 0));
    return r;
  };
  const section = (title: string, all: Json[]): string => {
    const r = pick(all);
    const shown = r.slice(0, max).map(x => [x.label, x.count, x.price_each]);
    return `## ${title} (${shown.length} of ${r.length}${r.length < all.length ? `, filtered from ${all.length}` : ''})\n${mdTable(['item', 'count', 'price each'], shown)}`;
  };
  const head = `Trading with **${str(t.name)}** (${str(t.kind)}, ${str(t.faction)}); negotiator ${str(t.negotiator)}; their ${str(data.currency)}: ${str(data.trader_currency_amount)}.${t.gift_mode ? ' GIFT MODE.' : ''}`;
  const parts = [head];
  if (side !== 'sell') parts.push(section('Available to buy', asArray(data.player_can_buy)));
  if (side !== 'buy') parts.push(section('Available to sell', asArray(data.player_can_sell)));
  return parts.join('\n\n');
}

export function worldMd(world: Json, map: Json, opts: { faction?: string; hostileOnly?: boolean; limit: number }): string {
  const f = lower(opts.faction);
  const factions = asArray(world.factions).filter(x => (!f || lower(x.name).includes(f) || lower(x.def).includes(f)) && (!opts.hostileOnly || x.relation_to_player === 'Hostile'));
  const byFaction = asArray(map.settlements_by_faction).filter(x => (!f || lower(x.faction).includes(f)) && (!opts.hostileOnly || x.hostile === true));
  const parts = ['## Factions', mdTable(['faction', 'relation', 'goodwill', 'tech', 'leader', 'hostile to'],
    factions.map(x => [x.name, x.relation_to_player, x.goodwill, x.tech_level, x.leader, asArray(x.hostile_to).join(', ')]))];
  if (byFaction.length) parts.push('## Settlements per faction (all of them, nearest first)', mdTable(['faction', 'relation', 'settlements', 'nearest (tiles)'], byFaction.map(x => [x.faction, x.relation, x.settlements, x.nearest_distance_tiles])));
  const settlements = asArray(map.settlements).filter(s => (!f || lower(s.faction).includes(f)) && (!opts.hostileOnly || s.hostile === true));
  parts.push(`## Nearest settlements (${Math.min(opts.limit, settlements.length)} of ${settlements.length}; total on the world map: ${str(map.settlements_total)})`,
    mdTable(['name', 'faction', 'relation', 'distance (tiles)', 'tile'], settlements.slice(0, opts.limit).map(s => [s.name, s.faction, s.relation, s.distance_tiles, s.tile])));
  const car = asArray(map.caravans);
  if (car.length) parts.push('## Caravans', mdTable(['name', 'mine', 'tile', 'distance', 'moving', 'pawns'], car.map(c => [c.name, c.player_controlled, c.tile, c.distance_tiles, c.moving, asArray(c.pawns).join(', ') || c.pawn_count])));
  const sites = asArray(map.sites);
  if (sites.length) parts.push('## Sites', mdTable(['site', 'faction', 'distance', 'tile'], sites.map(s => [s.label, s.faction, s.distance_tiles, s.tile])));
  const mine = asArray(map.player_settlements);
  if (mine.length) parts.push('## Other player bases', mdTable(['name', 'distance', 'tile'], mine.map(s => [s.name, s.distance_tiles, s.tile])));
  return parts.join('\n\n');
}

// ---------- registration ----------

const BASE_TOPICS = ['resources', 'power', 'farms', 'buildings', 'production', 'research', 'logistics'] as const;
const MAP_TOPICS = ['map', 'conditions', 'environment', 'tile', 'access', 'growth'] as const;

export function registerTools(server: McpServer, client: BridgeClient): void {
  server.registerTool('rimbridge_status', {
    title: 'RimBridge connection status',
    description: 'Check that RimBridge is reachable and what state it is in: game loaded, stale (game not updating), fair mode, tick, and per-frame cost. Diagnostic entry point when another tool fails.',
    inputSchema: z.object({ include_perf: z.boolean().optional().describe('also show bridge timing stats (ms)') }),
    annotations: READ_ONLY,
  }, async ({ include_perf }) => {
    try {
      const h = await client.health();
      const lines = [`- connected: yes (${client.baseUrl})`, `- mod version: ${h.mod_version ?? '?'}`, `- game loaded: ${h.game_loaded ? 'yes' : 'no (main menu or loading)'}`];
      if (h.game_loaded) {
        lines.push(`- game version: ${h.game_version}`, `- tick: ${h.tick}`, `- fair mode: ${h.fair_mode ? 'ON (player-visible info only)' : 'OFF (reveals hidden info)'}`,
          `- stale: ${h.stale ? 'YES, the game is not updating (window unfocused with Run in background off, or hung); data is its last known state' : 'no'}`,
          `- snapshot age: ${((h.snapshot_age_ms ?? 0) / 1000).toFixed(1)} s`);
        if (h.capture_ms_avg !== undefined) lines.push(`- capture cost: avg ${h.capture_ms_avg} ms, max ${h.capture_ms_max} ms (spread over frames)`);
      }
      if (include_perf) {
        const perf = await client.getJson<{ timers?: Json[] }>('/perf');
        lines.push('', '## timers (ms)', mdTable(['name', 'avg', 'p95', 'max recent'], asArray(perf.data.timers).map(t => [t.name, t.avg, t.p95, t.max_recent])));
      }
      return ok(lines.join('\n'));
    } catch (e) {
      if (e instanceof BridgeError) return ok(`- connected: no\n- problem: ${e.message}`);
      return fail(e);
    }
  });

  server.registerTool('get_colony_checkup', {
    title: 'Colony checkup',
    description: "The entry point for 'what is wrong?' and 'what should I do next?'. Opens with the state of the colony (time, population, wealth, weather), then findings computed by fixed rules from one consistent snapshot (no guessing): colonists near or in a mental break, downed or bleeding colonists, work types nobody covers (doctor, cooking, growing, hauling, cleaning, firefighting), low food and rotting food, power deficits, colonists without a bed, awful bedrooms, unpowered workbenches, hauling and cleaning backlogs, hostiles, active conditions. Each finding has a severity, the numbers it is based on and the tool that shows more. Start here for 'what is wrong?' and 'what should I do next?'.",
    inputSchema: z.object({}),
    annotations: READ_ONLY,
  }, () => guard(async () => {
    const e = await client.getJson<Json>('/snapshot?sections=colony,world,map,colonists,resources,power,rooms,logistics,bills,threats,conditions,infrastructure,farms,alerts');
    const d = asObj(e.data);
    const colonists = asArray(d.colonists);
    return `${banner(e)}\n\n${checkupMd(checkColony({ colonists, resources: asObj(d.resources), power: asObj(d.power), rooms: d.rooms ? asObj(d.rooms) : undefined, logistics: d.logistics ? asObj(d.logistics) : undefined,
      bills: d.bills ? asObj(d.bills) : undefined, threats: asObj(d.threats), conditions: asObj(d.conditions), infrastructure: asObj(d.infrastructure), farms: d.farms ? asObj(d.farms) : undefined, alerts: asArray(d.alerts) }), colonists.filter(c => str(c.kind) !== 'prisoner').length, colonyHeaderMd(asObj(d.colony), asObj(d.world), asObj(d.map), colonists))}`;
  }));

  server.registerTool('get_colonists', {
    title: 'Colonists and other people',
    description: "Everything about the people of the colony: colonists, slaves and prisoners. Pick a view. summary (default): one compact row each (mood against break point, health, state, job, best skills, worst mood thoughts) with prisoners in their own table. work: the Work and Schedule tabs (priorities, work they cannot do, hourly assignment, 24-hour schedule). assignments: the Assign tab (outfit, drug, food and reading policy, allowed area, response to threats, plus the policies and areas that exist). gear: weapon and apparel with quality and condition, worn-out pieces flagged. full: every field (needs, all mood thoughts, skills with passions, traits, injuries, relationships). Filter with names and with kinds (colonist = free colonist, slave = enslaved and working, prisoner = captive and not working).",
    inputSchema: z.object({
      names: z.array(z.string()).optional().describe('only people whose name contains one of these (case-insensitive)'),
      view: z.enum(['summary', 'work', 'assignments', 'gear', 'full']).optional().describe('default summary'),
      kinds: z.array(z.enum(['colonist', 'slave', 'prisoner'])).optional().describe('only these kinds of people; default all'),
    }),
    annotations: READ_ONLY,
  }, ({ names, view, kinds }) => guard(async () => {
    const ofKind = (l: Json[]): Json[] => (kinds?.length ? l.filter(c => kinds.includes((str(c.kind) || 'colonist') as 'colonist')) : l);
    if (view === 'full') {
      const { head, blocks } = splitColonistsMd(await client.getText('/colonists?format=md'));
      const want = (names ?? []).map(n => n.toLowerCase());
      const allowed = kinds?.length ? new Set(ofKind(asArray((await client.getJson<Json[]>('/colonists')).data)).map(c => str(c.name))) : undefined;
      const sel = blocks.filter(b => (!want.length || want.some(w => b.name.toLowerCase().includes(w))) && (!allowed || allowed.has(b.name)));
      return sel.length ? `${head}\n\n${sel.map(b => b.text).join('\n\n')}` : `No colonist matches ${JSON.stringify(names)}. Known: ${blocks.map(b => b.name).join(', ')}.`;
    }
    if (view === 'assignments') {
      const e = await client.getJson<Json>('/assignments');
      const d = asObj(e.data); const keep = kinds?.length ? { ...d, colonists: ofKind(asArray(d.colonists)) } : d;
      return `${banner(e)}\n\n${assignmentsMd(keep, names)}`;
    }
    const env = await client.getJson<Json[]>('/colonists');
    const people = ofKind(asArray(env.data));
    const body = view === 'gear' ? gearMd(people, names) : view === 'work' ? workSchedulesMd(people, names) : colonistSummary(people, names);
    return `${banner(env)}\n\n${body}`;
  }));

  server.registerTool('get_animals', {
    title: 'Animals and training',
    description: "Colony animals with training state: learned skills, what they can still learn, master and allowed area. Use it to plan training and find untrained or unassigned animals. Prisoners and slaves are people and appear in get_colonists.",
    inputSchema: z.object({ names: z.array(z.string()).optional().describe('only animals whose name or kind contains one of these') }),
    annotations: READ_ONLY,
  }, ({ names }) => guard(async () => {
    const e = await client.getJson<Json>('/animals');
    return `${banner(e)}\n\n${animalsMd(asObj(e.data), names)}`;
  }));

  server.registerTool('get_rooms', {
    title: 'Rooms and beds',
    description: "Every room with role, impressiveness, beauty, cleanliness, space and temperature (with the game's quality words), its owners, its furniture and decoration (end tables, dressers, lamps, plants, statues; what raises impressiveness), and every bed with its owner and room; also lists colonists and slaves without an assigned bed. Use it to find bedrooms that cause mood penalties, shared or missing beds and dirty or ugly rooms.",
    inputSchema: z.object({}),
    annotations: READ_ONLY,
  }, () => guard(async () => {
    const [r, c] = await Promise.all([client.getJson<Json>('/rooms'), client.getJson<Json[]>('/colonists')]);
    const home = asArray(c.data).filter(x => str(x.location).startsWith('map') && str(x.kind) !== 'prisoner');
    return `${banner(r)}\n\n${roomsMd(asObj(r.data), home)}`;
  }));

  server.registerTool('get_dlc', {
    title: 'Biotech, Ideology and Royalty',
    description: "Data of the active DLCs: xenotypes and genes, mechanitors and mechs (Biotech); the ideoligion with memes, precepts and roles (Ideology); titles, favor, permits and psylink level (Royalty). Sections of DLCs that are not active are omitted.",
    inputSchema: z.object({}),
    annotations: READ_ONLY,
  }, () => guard(async () => {
    const e = await client.getJson<Json>('/dlc');
    return `${banner(e)}\n\n${dlcMd(asObj(e.data))}`;
  }));

  server.registerTool('get_game_reference', {
    title: 'RimWorld game reference',
    description: "Sourced RimWorld 1.6 rules that explain the numbers in the other tools: mood and mental break thresholds, what rooms and bedrooms are worth in mood, food and nutrition, how work priorities run, temperature limits, plus community heuristics (labelled as opinions). Call it without a topic to list topics. The colony checkup uses these same rules.",
    inputSchema: z.object({ topic: z.enum(topicIds() as [string, ...string[]]).optional().describe('one topic id; omit to list the topics') }),
    annotations: READ_ONLY,
  }, ({ topic }) => guard(async () => referenceMd(topic)));

  server.registerTool('get_alerts', {
    title: 'Alerts, hostiles and recent events',
    description: "What is happening right now: the game's own alert list (what the player sees on the right of the screen, with explanations), hostiles the player can currently see, colonist mental breaks and letters since a game tick (collected by the mod since the game was loaded, last 500), and the most recent messages with their text (for example 'Hen died of malnutrition').",
    inputSchema: z.object({
      message_limit: z.number().int().min(0).max(100).optional().describe('how many recent messages, default 15'),
      since_tick: z.number().int().min(0).optional().describe('only events after this game tick; default: everything buffered'),
    }),
    annotations: READ_ONLY,
  }, ({ message_limit, since_tick }) => guard(async () => {
    const [al, log, th, ev] = await Promise.all([client.getJson<Json[]>('/alerts'), client.getJson<Json[]>('/message_log'), client.getJson<Json>('/threats'), client.getJson<Json[]>(`/events?since=${since_tick ?? 0}`)]);
    const alerts = asArray(al.data);
    const msgs = asArray(log.data).slice(-(message_limit ?? 15));
    const hostiles = asArray(asObj(th.data).hostiles_visible).map(h => `${str(h.count)} ${str(h.kind)} (${str(h.faction)})`);
    const events = asArray(ev.data).slice(-25);
    return [banner(al), '## Alerts', alerts.length ? alerts.map(a => `- **${str(a.label)}** [${str(a.priority)}]: ${clip(str(a.explanation).replace(/\s+/g, ' '), 400)}`).join('\n') : '_none_',
      '## Hostiles in view', hostiles.length ? hostiles.join('; ') : '_none visible_',
      `## Mental breaks and letters${since_tick ? ` since tick ${since_tick}` : ' (buffered, last 25)'}`, events.length ? mdTable(['tick', 'kind', 'label'], events.map(x => [x.tick, x.kind, x.label])) : '_none_',
      '## Recent messages (oldest first)', mdTable(['tick', 'message', 'text'], msgs.map(m => [m.tick, m.label, clip(str(m.text).replace(/\s+/g, ' '), 300)]))].join('\n\n');
  }));

  server.registerTool('get_quests', {
    title: 'Quests and their rewards',
    description: "Offered and active quests: description, expiry, factions, unmet requirements. For offered quests that let the player choose a reward, each option is listed with its items and the game's market value, the highest marked. Use quest (name part or id) to focus on one quest.",
    inputSchema: z.object({
      state: z.enum(['offered', 'active', 'all']).optional().describe('default all'),
      quest: z.string().optional().describe('quest name (part) or id'),
    }),
    annotations: READ_ONLY,
  }, ({ state, quest }) => guard(async () => {
    const e = await client.getJson<Json>('/quests');
    let d = asObj(e.data); const st = state ?? 'all';
    if (quest) { const q = quest.toLowerCase(), keep = (x: Json): boolean => lower(x.name).includes(q) || str(x.id) === quest; d = { ...d, offered: asArray(d.offered).filter(keep), active: asArray(d.active).filter(keep) }; }
    const rewards = st === 'active' ? '' : compareRewardsMd(d, quest);
    return `${banner(e)}\n\n${questsMd(d, st)}${rewards.includes('###') ? `\n\n## Reward options\n\n${rewards}` : ''}`;
  }));

  server.registerTool('get_trade', {
    title: 'Trade offers',
    description: 'What the player can buy and sell with prices, while a trade window is open (offers are only known then; otherwise lists contactable traders). Filter with search, side and max_items to keep it short.',
    inputSchema: z.object({
      side: z.enum(['buy', 'sell', 'both']).optional().describe('default both'),
      search: z.string().optional().describe('only items whose label/def contains this'),
      max_items: z.number().int().min(1).max(300).optional().describe('per side, default 40'),
      sort: z.enum(['price', 'name']).optional().describe('default price, highest first'),
    }),
    annotations: READ_ONLY,
  }, ({ side, search, max_items, sort }) => guard(async () => {
    const e = await client.getJson<Json>('/trade');
    return `${banner(e)}\n\n${tradeMd(asObj(e.data), side ?? 'both', search, max_items ?? 40, sort ?? 'price')}`;
  }));

  server.registerTool('get_world', {
    title: 'World map and factions',
    description: 'Factions with relation/goodwill, and what the world map shows: nearest settlements of other factions (raid or trade targets), caravans, sites and other bases of the player.',
    inputSchema: z.object({
      faction: z.string().optional().describe('only this faction (name part)'),
      hostile_only: z.boolean().optional(),
      limit: z.number().int().min(1).max(100).optional().describe('settlements to list, default 20'),
    }),
    annotations: READ_ONLY,
  }, ({ faction, hostile_only, limit }) => guard(async () => {
    const [w, m] = await Promise.all([client.getJson<Json>('/world'), client.getJson<Json>('/world_map')]);
    return `${banner(m)}\n\n${worldMd(asObj(w.data), asObj(m.data), { faction, hostileOnly: hostile_only, limit: limit ?? 20 })}`;
  }));

  server.registerTool('get_base_status', {
    title: 'Base status',
    description: "The base, by topic. resources: stored items and days of food. power: generation, consumption, batteries. farms: growing zones and hydroponics. buildings: building inventory, beds, turrets, zones. production: bills on every workbench (what is made, amount, suspended or paused, ingredient and skill range). research: current project, projects that can be started (cost, tech level), finished projects. logistics: turrets, traps and walls, stockpile zones and shelves with priority, work backlogs (haul, clean, repair, blueprints, orders) and rotting food. Rooms, animals and people have their own tools. Default: resources, power, farms, buildings.",
    inputSchema: z.object({ topics: z.array(z.enum(BASE_TOPICS)).optional().describe('default resources, power, farms, buildings') }),
    annotations: READ_ONLY,
  }, ({ topics }) => guard(async () => {
    const t: Array<(typeof BASE_TOPICS)[number]> = topics?.length ? topics : ['resources', 'power', 'farms', 'buildings'];
    const part = async (x: (typeof BASE_TOPICS)[number]): Promise<string> => {
      if (x === 'resources' || x === 'power' || x === 'farms') return client.getText(`/${x}?format=md`);
      if (x === 'buildings') { const e = await client.getJson<Json>('/infrastructure'); return `${banner(e)}\n\n# buildings\n\n${buildingsMd(asObj(e.data))}`; }
      if (x === 'research') { const e = await client.getJson<Json>('/infrastructure'); return `${banner(e)}\n\n# research\n\n${researchMd(asObj(e.data))}`; }
      if (x === 'production') { const e = await client.getJson<Json>('/bills'); return `${banner(e)}\n\n# production\n\n${billsMd(asObj(e.data))}`; }
      const e = await client.getJson<Json>('/logistics'); return `${banner(e)}\n\n# logistics\n\n${logisticsMd(asObj(e.data))}`;
    };
    return (await Promise.all(t.map(part))).join('\n\n');
  }));

  server.registerTool('get_map_environment', {
    title: 'Map and environment',
    description: 'Biome/weather (map), active game conditions such as toxic fallout or heat waves with time left, and the calendar (conditions), room temperatures and terrain/water (environment), visible ore/trees/animals/soil (tile), forbidden/reachable counts (access), crop growth map (growth). Slow sections refresh every 30-60 s; each shows when it was captured.',
    inputSchema: z.object({ topics: z.array(z.enum(MAP_TOPICS)).optional().describe('default map, conditions, environment, tile') }),
    annotations: READ_ONLY,
  }, ({ topics }) => guard(async () => {
    const t = topics?.length ? topics : ['map', 'conditions', 'environment', 'tile'];
    return (await Promise.all(t.map(x => client.getText(`/${x}?format=md`)))).join('\n\n');
  }));

  server.registerTool('get_section', {
    title: 'Any raw section',
    description: `Read one RimBridge data section as markdown or the raw JSON envelope. Sections: ${SECTIONS.map(s => `${s} (${SECTION_HELP[s]})`).join('; ')}.`,
    inputSchema: z.object({ section: z.enum(SECTIONS), format: z.enum(['md', 'json']).optional().describe('default md') }),
    annotations: READ_ONLY,
  }, ({ section, format }) => guard(async () => {
    if (format === 'json') return JSON.stringify(await client.getJson(`/${section}`));
    return client.getText(`/${section}?format=md`);
  }));

}
