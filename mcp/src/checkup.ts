import { asArray, asObj, mdTable, num, pct, str, type Json } from './format.ts';
import { RULES } from './reference.ts';

/**
 * Deterministic colony checkup: every finding is computed from the bridge data by a fixed rule, so the same data always gives the
 * same findings and none of it depends on a language model. Each finding quotes its evidence and names the tool that shows more.
 * Rules and thresholds are documented in docs/CHECKUP.md; numbers marked "rule of thumb" are heuristics, not game mechanics.
 */

export type Severity = 'critical' | 'warning' | 'info';
export interface Finding { id: string; severity: Severity; area: string; title: string; evidence: string; tool: string; }

export interface CheckupInput {
  colonists: Json[];
  resources?: Json; power?: Json; rooms?: Json; logistics?: Json; bills?: Json; threats?: Json; conditions?: Json; infrastructure?: Json; farms?: Json;
  alerts?: Json[];
}

const lower = (s: unknown): string => str(s).toLowerCase();
const list = (names: string[], max = 6): string => (names.length <= max ? names.join(', ') : `${names.slice(0, max).join(', ')} and ${names.length - max} more`);
const pctN = (n: number): string => `${Math.round(n * 100)}%`;

/** Mood penalty of the worst room stages, from the RimWorld wiki (Thoughts: room stats). */
const AWFUL_ROOM_MOOD: Record<string, string> = Object.fromEntries(Object.entries(RULES.awfulRoomMood).map(([k, v]) => [k, String(v)]));
/** Work types that keep a colony alive. `need` is how bad it is when nobody covers one. */
const ESSENTIAL: Array<{ type: string; label: string; need: Severity }> = [
  { type: 'Doctor', label: 'Doctor', need: 'critical' }, { type: 'Cooking', label: 'Cooking', need: 'critical' }, { type: 'Growing', label: 'Growing', need: 'warning' },
  { type: 'Hauling', label: 'Hauling', need: 'warning' }, { type: 'Cleaning', label: 'Cleaning', need: 'warning' }, { type: 'Firefighter', label: 'Firefighter', need: 'warning' },
];

/** A colonist can take a work type when it is enabled for them and they are on their feet. In manual mode "covers" also needs priority 1 or 2. */
function capable(c: Json, type: string): boolean {
  const w = asObj(c.work);
  return asObj(w.priorities)[type] !== undefined && !(Array.isArray(w.cannot_do) && (w.cannot_do as unknown[]).includes(type)) && c.downed !== true && !c.mental_state;
}
function covers(c: Json, type: string): boolean {
  if (!capable(c, type)) return false;
  const w = asObj(c.work);
  return w.manual_priorities === true ? (num(asObj(w.priorities)[type]) ?? 9) <= 2 : true;
}

export function checkColony(input: CheckupInput): Finding[] {
  const out: Finding[] = [];
  const add = (f: Finding): void => { out.push(f); };
  const home = input.colonists.filter(c => str(c.location).startsWith('map') && str(c.kind) !== 'prisoner');       // slaves count (they work and have moods), prisoners do not

  // ---- people: breaks, mood, hunger, rest, injuries ---------------------------------
  for (const c of home) {
    const name = str(c.name) + (str(c.kind) === 'slave' ? ' (slave)' : ''), needs = asObj(c.needs);
    const mood = num(needs.mood), brk = num(needs.mood_break_min);
    const worst = asArray(c.mood_thoughts).filter(t => (num(t.mood_offset) ?? 0) < 0).sort((a, b) => (num(a.mood_offset) ?? 0) - (num(b.mood_offset) ?? 0)).slice(0, 2)
      .map(t => `${str(t.label)} (${str(t.mood_offset)})`).join(', ');
    if (c.mental_state) add({ id: 'mental_break', severity: 'critical', area: 'mood', title: `${name} is in a mental break`, evidence: `state ${str(c.mental_state)}${mood !== undefined ? `, mood ${pctN(mood)}` : ''}`, tool: 'get_colonists' });
    else if (mood !== undefined && brk !== undefined) {
      const major = brk * RULES.majorBreakRatio, extreme = brk * RULES.extremeBreakRatio;          // wiki: major = 4/7 and extreme = 1/7 of the minor threshold
      const ev = `mood ${pctN(mood)}; minor break below ${pctN(brk)}, major below ${pctN(major)}, extreme below ${pctN(extreme)}${worst ? `; worst thoughts: ${worst}` : ''}`;
      if (mood < extreme) add({ id: 'mood_extreme', severity: 'critical', area: 'mood', title: `${name} is in the extreme mental-break range`, evidence: ev, tool: 'get_colonists' });
      else if (mood < major) add({ id: 'mood_major', severity: 'critical', area: 'mood', title: `${name} is in the major mental-break range`, evidence: ev, tool: 'get_colonists' });
      else if (mood < brk) add({ id: 'mood_minor', severity: 'warning', area: 'mood', title: `${name} is in the minor mental-break range`, evidence: ev, tool: 'get_colonists' });
      else if (mood - brk <= RULES.moodMarginWarning) add({ id: 'mood_margin', severity: 'warning', area: 'mood', title: `${name} is within 10 points of a mental break`, evidence: ev, tool: 'get_colonists' });
      else {
        // The mood moves toward a target made of all thoughts; 50% plus the thought offsets estimates it (rule of thumb, clamped to 0-100%).
        const offsets = asArray(c.mood_thoughts).reduce((s, t) => s + (num(t.mood_offset) ?? 0), 0);
        const target = Math.min(1, Math.max(0, 0.5 + offsets / 100));
        if (target < brk + 0.05 && target < mood - 0.1)
          add({ id: 'mood_falling', severity: 'info', area: 'mood', title: `${name}'s mood is heading toward the break range`, evidence: `mood ${pctN(mood)} now, estimated target ${pctN(target)} (50% plus thought offsets; rule of thumb); minor break below ${pctN(brk)}${worst ? `; worst thoughts: ${worst}` : ''}`, tool: 'get_colonists' });
      }
    }
    const food = num(needs.food), rest = num(needs.rest);
    if (food !== undefined && food < RULES.starvingFood) add({ id: 'starving', severity: 'critical', area: 'food', title: `${name} is starving`, evidence: `food need ${pctN(food)}`, tool: 'get_base_status' });
    else if (food !== undefined && food < RULES.hungryFood) add({ id: 'hungry', severity: 'warning', area: 'food', title: `${name} is very hungry`, evidence: `food need ${pctN(food)}`, tool: 'get_base_status' });
    if (rest !== undefined && rest < RULES.exhaustedRest) add({ id: 'exhausted', severity: 'warning', area: 'mood', title: `${name} is exhausted`, evidence: `rest need ${pctN(rest)}`, tool: 'get_colonists, view work' });
    if (c.downed === true && !c.mental_state) add({ id: 'downed', severity: 'critical', area: 'health', title: `${name} is downed`, evidence: `health ${pct(c.health_pct)}`, tool: 'get_colonists' });
  }

  const bleeding = home.filter(c => asArray(c.injuries).some(i => i.bleeding === true)).map(c => str(c.name));
  const treat = home.filter(c => asArray(c.injuries).some(i => i.needs_treatment === true)).map(c => str(c.name));
  if (bleeding.length) add({ id: 'bleeding', severity: 'critical', area: 'health', title: `${bleeding.length} colonist${bleeding.length === 1 ? ' is' : 's are'} bleeding`, evidence: list(bleeding), tool: 'get_colonists' });
  if (treat.length) {
    const docs = home.filter(c => capable(c, 'Doctor'));
    if (docs.length === 0) add({ id: 'no_doctor_patients', severity: 'critical', area: 'health', title: 'Colonists need treatment and nobody can doctor', evidence: `needing treatment: ${list(treat)}; no colonist who is up and has Doctor enabled`, tool: 'get_colonists, view work' });
    else add({ id: 'needs_treatment', severity: 'warning', area: 'health', title: `${treat.length} colonist${treat.length === 1 ? ' needs' : 's need'} treatment`, evidence: `${list(treat)}; available doctors: ${list(docs.map(d => str(d.name)))}`, tool: 'get_colonists' });
  }

  // ---- work coverage -------------------------------------------------------------
  const farms = asArray(asObj(input.farms).growing_zones).length > 0 || asArray(asObj(input.farms).hydroponics).length > 0;
  for (const e of ESSENTIAL) {
    if (e.type === 'Growing' && input.farms && !farms) continue;       // no crops, no need
    const cover = home.filter(c => covers(c, e.type)), able = home.filter(c => capable(c, e.type));
    if (home.length === 0) break;
    if (cover.length === 0)
      add({ id: `no_${e.type.toLowerCase()}`, severity: e.need, area: 'work', title: `Nobody covers ${e.label} work`, evidence: able.length ? `${able.length} colonist${able.length === 1 ? ' can' : 's can'} do it, but only at priority 3 or 4: ${list(able.map(c => str(c.name)))}` : 'every colonist is incapable of it, downed or in a break', tool: 'get_colonists, view work' });
    else if (cover.length === 1 && home.length >= 4 && (e.type === 'Doctor' || e.type === 'Cooking'))
      add({ id: `single_${e.type.toLowerCase()}`, severity: 'info', area: 'work', title: `Only ${str(cover[0]!.name)} covers ${e.label} work`, evidence: 'a single point of failure: if this colonist is downed or breaks, nobody takes over', tool: 'get_colonists, view work' });
  }

  // ---- food, spoilage, medicine ----------------------------------------------------
  const days = num(asObj(input.resources).total_nutrition_days_approx);
  if (days !== undefined) {
    const fed = num(asObj(input.resources).people_fed);      // colonists, slaves and prisoners all eat
    const ev = `${days} days of human-edible nutrition for ${fed !== undefined ? `${fed} people (colonists, slaves and prisoners)` : `${home.length} colonists`} (${RULES.nutritionPerAdultPerDay} nutrition per adult per day)`;
    if (days < RULES.foodDaysCritical) add({ id: 'food_critical', severity: 'critical', area: 'food', title: 'Food will run out within two days', evidence: ev, tool: 'get_base_status' });
    else if (days < RULES.foodDaysLow) add({ id: 'food_low', severity: 'warning', area: 'food', title: 'Food stock is low', evidence: `${ev}; rule of thumb: under ${RULES.foodDaysLow} days is risky`, tool: 'get_base_status' });
    else if (days < RULES.foodDaysWatch) add({ id: 'food_watch', severity: 'info', area: 'food', title: 'Food stock is moderate', evidence: ev, tool: 'get_base_status' });
  }
  const sp = asObj(asObj(input.logistics).spoilage), perishable = num(sp.perishable_stacks) ?? 0, rotting = (num(sp.rotting_within_2_days) ?? 0) + (num(sp.already_rotting) ?? 0);
  if (rotting > 0) add({ id: 'food_rotting', severity: rotting >= Math.max(5, perishable * 0.2) ? 'warning' : 'info', area: 'food', title: `${rotting} food stacks are rotting or about to rot`, evidence: `${str(sp.already_rotting)} already rotting, ${str(sp.rotting_within_2_days)} rot within 2 days, of ${perishable} perishable stacks`, tool: 'get_base_status, topic logistics' });
  const counted = asObj(asObj(input.resources).counted);
  const med = ['MedicineHerbal', 'MedicineIndustrial', 'MedicineUltratech'].map(k => num(counted[k]) ?? 0).reduce((a, b) => a + b, 0);
  if (Object.keys(counted).some(k => k.startsWith('Medicine')) && med < home.length)
    add({ id: 'medicine_low', severity: 'warning', area: 'health', title: 'Medicine stock is low', evidence: `${med} medicine for ${home.length} colonists (rule of thumb: at least one per colonist)`, tool: 'get_base_status' });
  else if (!Object.keys(counted).some(k => k.startsWith('Medicine')) && asArray(input.alerts).some(a => lower(a.label).includes('medicine')))
    add({ id: 'medicine_alert', severity: 'warning', area: 'health', title: 'The game warns about medicine', evidence: asArray(input.alerts).filter(a => lower(a.label).includes('medicine')).map(a => str(a.label)).join(', '), tool: 'get_alerts' });

  // ---- power -----------------------------------------------------------------------
  const pw = asObj(input.power), net = num(pw.net_w), stored = num(pw.battery_stored_wd);
  if (net !== undefined && net < 0)
    add({ id: 'power_deficit', severity: (stored ?? 0) < 50 ? 'critical' : 'warning', area: 'power', title: 'Power consumption exceeds generation', evidence: `net ${net} W (generation ${str(pw.generation_w)} W, consumption ${str(pw.consumption_w)} W), batteries hold ${str(stored)} Wd`, tool: 'get_base_status' });
  const unpowered = num(pw.unpowered_consumers) ?? 0;
  if (unpowered > 0) add({ id: 'unpowered', severity: 'info', area: 'power', title: `${unpowered} power consumers have no power`, evidence: 'buildings that need power but are not supplied (disconnected, switched off or short of power)', tool: 'get_base_status' });

  // ---- rooms and beds -----------------------------------------------------------------
  const rooms = asArray(asObj(input.rooms).rooms), beds = asArray(asObj(input.rooms).beds);
  if (input.rooms) {
    const owners = new Set(beds.flatMap(b => (Array.isArray(b.owners) ? (b.owners as unknown[]).map(x => str(x)) : [])));
    const noBed = home.map(c => str(c.name)).filter(n => !owners.has(n));
    if (noBed.length) add({ id: 'no_bed', severity: 'warning', area: 'rooms', title: `${noBed.length} colonist${noBed.length === 1 ? ' has' : 's have'} no assigned bed`, evidence: list(noBed), tool: 'get_rooms' });
    for (const r of rooms) {
      const role = lower(r.role), stage = lower(r.impressiveness_stage), own = Array.isArray(r.owners) ? (r.owners as unknown[]).map(x => str(x)) : [];
      if (stage === 'awful' && AWFUL_ROOM_MOOD[role] && own.length)
        add({ id: 'awful_room', severity: 'warning', area: 'rooms', title: `The ${role} of ${list(own, 3)} is awful`, evidence: `impressiveness ${str(r.impressiveness)} (awful): the sleeping thought is ${AWFUL_ROOM_MOOD[role]} mood; beauty ${str(r.beauty_stage ?? r.beauty)}, cleanliness ${str(r.cleanliness_stage ?? r.cleanliness)}, space ${str(r.space_stage ?? r.space)}`, tool: 'get_rooms' });
      const t = num(r.temperature_c);
      if (t !== undefined && ['bedroom', 'barracks', 'hospital', 'dining room', 'prison cell'].includes(role) && (t < RULES.unsafeRoomLowC || t > RULES.unsafeRoomHighC))
        add({ id: 'room_temperature', severity: 'warning', area: 'rooms', title: `The ${role}${own.length ? ` of ${list(own, 3)}` : ''} is ${t < RULES.unsafeRoomLowC ? 'cold' : 'hot'}`, evidence: `${t} C (an unprotected colonist is comfortable at roughly ${RULES.comfortLowC}-${RULES.comfortHighC} C; ${RULES.temperatureMarginC} C beyond that range causes hypothermia or heatstroke)`, tool: 'get_rooms' });
    }
  }

  // ---- production ------------------------------------------------------------------------
  const benches = asArray(asObj(input.bills).workbenches);
  const stalled = benches.filter(b => b.powered === false && asArray(b.bills).some(x => x.suspended !== true));
  if (stalled.length) add({ id: 'bench_unpowered', severity: 'warning', area: 'production', title: `${stalled.length} workbench${stalled.length === 1 ? '' : 'es'} with bills ${stalled.length === 1 ? 'has' : 'have'} no power`, evidence: stalled.map(b => str(b.bench)).join(', '), tool: 'get_base_status, topic production' });
  const suspended = benches.flatMap(b => asArray(b.bills).filter(x => x.suspended === true).map(x => `${str(x.label ?? x.recipe)} at ${str(b.bench)}`));
  if (suspended.length) add({ id: 'bills_suspended', severity: 'info', area: 'production', title: `${suspended.length} bill${suspended.length === 1 ? ' is' : 's are'} suspended`, evidence: list(suspended, 4), tool: 'get_base_status, topic production' });

  // ---- backlogs ------------------------------------------------------------------------------
  const bl = asObj(asObj(input.logistics).backlogs);
  const backlog = (key: string, id: string, label: string, warn: number, type: string): void => {
    const n = num(bl[key]) ?? 0; if (n < warn) return;
    const who = home.filter(c => covers(c, type)).length;
    add({ id, severity: who === 0 ? 'warning' : n >= warn * 2 ? 'warning' : 'info', area: 'work', title: `${n} ${label}`, evidence: `${who} colonist${who === 1 ? '' : 's'} cover${who === 1 ? 's' : ''} ${type} at priority 1-2 (rule of thumb: from ${warn} up is a backlog)`, tool: 'get_base_status, topic logistics' });
  };
  backlog('filth_to_clean', 'backlog_cleaning', 'pieces of filth to clean', RULES.backlogItems, 'Cleaning');
  backlog('items_to_haul', 'backlog_hauling', 'items waiting to be hauled', RULES.backlogItems, 'Hauling');
  const repairs = num(bl.buildings_to_repair) ?? 0;
  if (repairs >= RULES.backlogRepairs) add({ id: 'backlog_repair', severity: 'info', area: 'work', title: `${repairs} buildings need repair`, evidence: `${home.filter(c => covers(c, 'Construction')).length} colonists cover Construction at priority 1-2`, tool: 'get_base_status, topic logistics' });

  // ---- threats and conditions --------------------------------------------------------------------
  const hostiles = asArray(asObj(input.threats).hostiles_visible).reduce((s, h) => s + (num(h.count) ?? 1), 0);
  if (hostiles > 0) {
    const drafted = home.filter(c => c.drafted === true).length, turrets = Object.values(asObj(asObj(asObj(input.logistics).defense).turrets)).reduce<number>((s, v) => s + (num(v) ?? 0), 0);
    add({ id: 'hostiles', severity: 'critical', area: 'threats', title: `${hostiles} hostile${hostiles === 1 ? ' is' : 's are'} visible`, evidence: asArray(asObj(input.threats).hostiles_visible).map(h => `${str(h.count)} ${str(h.kind)} (${str(h.faction)})`).slice(0, 5).join(', ') + `; ${drafted} colonists drafted${input.logistics ? `, ${turrets} turrets` : ''}`, tool: 'get_alerts' });
  }
  for (const cnd of asArray(asObj(input.conditions).map))
    add({ id: 'condition', severity: 'warning', area: 'environment', title: `Active condition: ${str(cnd.label)}`, evidence: cnd.permanent === true ? 'permanent' : `${str(cnd.hours_left)} hours left`, tool: 'get_map_environment' });

  // ---- research --------------------------------------------------------------------------------------
  const rs = asObj(asObj(input.infrastructure).research);
  if (Object.keys(rs).length && rs.current === undefined && (asArray(rs.available).length || asArray(rs.available_now).length))
    add({ id: 'no_research', severity: 'info', area: 'research', title: 'No research project is selected', evidence: `${asArray(rs.available).length || asArray(rs.available_now).length} projects can be started`, tool: 'get_base_status, topic research' });

  const order: Record<Severity, number> = { critical: 0, warning: 1, info: 2 };
  return out.map((f, i) => ({ f, i })).sort((a, b) => order[a.f.severity] - order[b.f.severity] || a.i - b.i).map(x => x.f);
}

/** Markdown for the tool: counts, then findings grouped by severity. */
export function checkupMd(findings: Finding[], colonists: number, header = ''): string {
  const n = (s: Severity): number => findings.filter(f => f.severity === s).length;
  const head = `${findings.length === 0 ? 'No findings.' : `${n('critical')} critical, ${n('warning')} warnings, ${n('info')} notes.`} Computed by fixed rules from one snapshot of ${colonists} colonists and slaves (prisoners are not judged); evidence quotes the data. "Rule of thumb" marks a heuristic, not a game rule.`;
  const block = (s: Severity, title: string): string => {
    const items = findings.filter(f => f.severity === s);
    return items.length ? `## ${title} (${items.length})\n\n${items.map(f => `- **${f.title}** [${f.area}]: ${f.evidence} (see ${f.tool})`).join('\n')}` : '';
  };
  return [header, head, block('critical', 'Critical'), block('warning', 'Warnings'), block('info', 'Notes')].filter(Boolean).join('\n\n');
}

/** Per-area counts, for tests and summaries. */
export function summarize(findings: Finding[]): string {
  const areas = new Map<string, number>(); for (const f of findings) areas.set(f.area, (areas.get(f.area) ?? 0) + 1);
  return mdTable(['area', 'findings'], [...areas.entries()].map(([a, c]) => [a, c]));
}
