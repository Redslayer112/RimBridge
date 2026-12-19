import { test } from 'node:test';
import assert from 'node:assert/strict';
import { checkColony, checkupMd, type CheckupInput, type Finding } from '../src/checkup.ts';

type J = Record<string, unknown>;
const col = (name: string, o: J = {}): J => ({ name, location: 'map 0 (home)', health_pct: 1, downed: false, needs: { mood: 0.8, mood_break_min: 0.35, food: 0.8, rest: 0.8 },
  mood_thoughts: [], injuries: [], work: { manual_priorities: true, priorities: { Doctor: 1, Cooking: 1, Growing: 1, Hauling: 1, Cleaning: 1, Firefighter: 1 }, cannot_do: [] }, ...o });
const base = (c: J[] = [col('Ada'), col('Bo')], extra: Partial<CheckupInput> = {}): CheckupInput => ({ colonists: c, ...extra });
const ids = (f: Finding[]): string[] => f.map(x => x.id);
const find = (f: Finding[], id: string): Finding => { const x = f.find(y => y.id === id); assert.ok(x, `finding ${id} in ${ids(f).join(',')}`); return x!; };

test('a healthy colony has no findings', () => { assert.deepEqual(checkColony(base()), []); assert.match(checkupMd([], 2), /^No findings\./); });

test('mood: the break ranges follow the wiki (major = 4/7, extreme = 1/7 of the threshold) and traits move the threshold', () => {
  const at = (mood: number, brk = 0.35) => checkColony(base([col('Ada', { needs: { mood, mood_break_min: brk, food: 1, rest: 1 } })]));
  assert.equal(find(at(0.30), 'mood_minor').severity, 'warning');
  assert.equal(find(at(0.19), 'mood_major').severity, 'critical');          // 4/7 of 35% = 20%
  assert.equal(find(at(0.04), 'mood_extreme').severity, 'critical');        // 1/7 of 35% = 5%
  assert.equal(find(at(0.40), 'mood_margin').severity, 'warning');          // within 10 points
  assert.deepEqual(at(0.60), []);
  assert.ok(ids(at(0.60, 0.50)).includes('mood_margin'), 'a nervous colonist with a 50% threshold is close at 60%');
  assert.match(find(at(0.30), 'mood_minor').evidence, /minor break below 35%, major below 20%, extreme below 5%/);
});

test('mood: the estimated target flags a falling mood, thoughts are quoted, and an active break is reported on its own', () => {
  const thoughts = [{ label: 'Slept outside', mood_offset: -30 }, { label: 'Ate without table', mood_offset: -20 }];
  const f = checkColony(base([col('Ada', { needs: { mood: 0.70, mood_break_min: 0.35, food: 1, rest: 1 }, mood_thoughts: thoughts })]));
  assert.match(find(f, 'mood_falling').evidence, /estimated target 0%.*Slept outside \(-30\)/);
  const b = checkColony(base([col('Ada', { mental_state: 'Wander_Sad' })]));
  assert.equal(find(b, 'mental_break').severity, 'critical'); assert.ok(!ids(b).some(i => i.startsWith('mood_')));
});

test('people away from home are ignored; downed, bleeding, hunger and exhaustion are reported', () => {
  const away = checkColony(base([col('Ada'), col('Cy', { location: 'caravan Trade run', needs: { mood: 0.01, mood_break_min: 0.35, food: 0, rest: 0 }, downed: true })]));
  assert.deepEqual(away, []);
  const f = checkColony(base([col('Ada', { downed: true, health_pct: 0.4, needs: { mood: 0.8, mood_break_min: 0.35, food: 0.05, rest: 0.05 }, injuries: [{ label: 'Cut', bleeding: true, needs_treatment: true }] }), col('Bo')]));
  for (const id of ['downed', 'starving', 'exhausted', 'bleeding', 'needs_treatment']) find(f, id);
  assert.match(find(f, 'needs_treatment').evidence, /available doctors: Bo/);
});

test('health: patients without any doctor are critical', () => {
  const noDoc = (o: J = {}) => col('Ada', { work: { manual_priorities: true, priorities: { Cooking: 1 }, cannot_do: ['Doctor'] }, ...o });
  const f = checkColony(base([noDoc({ injuries: [{ needs_treatment: true }] }), noDoc({ name: 'Bo' })]));
  assert.equal(find(f, 'no_doctor_patients').severity, 'critical');
});

test('work coverage: priority 3-4 does not cover, simple mode covers, single points of failure need a group of four', () => {
  const low = (n: string) => col(n, { work: { manual_priorities: true, priorities: { Doctor: 3, Cooking: 1, Growing: 1, Hauling: 1, Cleaning: 1, Firefighter: 1 }, cannot_do: [] } });
  const f = checkColony(base([low('Ada'), low('Bo')]));
  const nd = find(f, 'no_doctor'); assert.equal(nd.severity, 'critical'); assert.match(nd.evidence, /only at priority 3 or 4: Ada, Bo/);
  const simple = checkColony(base([col('Ada', { work: { manual_priorities: false, priorities: { Doctor: 3, Cooking: 3, Growing: 3, Hauling: 3, Cleaning: 3, Firefighter: 3 }, cannot_do: [] } })]));
  assert.deepEqual(simple, []);
  const four = ['A', 'B', 'C', 'D'].map((n, i) => col(n, { work: { manual_priorities: true, priorities: { Doctor: i === 0 ? 1 : 3, Cooking: 1, Growing: 1, Hauling: 1, Cleaning: 1, Firefighter: 1 }, cannot_do: [] } }));
  assert.equal(find(checkColony(base(four)), 'single_doctor').severity, 'info');
  assert.ok(!ids(checkColony(base([four[0]!, four[1]!]))).includes('single_doctor'), 'two colonists: no single-point note');
  assert.ok(!ids(checkColony(base([col('Ada')], { farms: { growing_zones: [], hydroponics: [] } }))).includes('no_growing'), 'no farms: growing is not required');
});

const diagnoseFood = (resources: J) => checkColony(base(undefined, { resources }));
test('food: thresholds, rotting stacks and medicine', () => {
  const food = (d: number) => checkColony(base(undefined, { resources: { total_nutrition_days_approx: d } }));
  assert.equal(find(food(1.5), 'food_critical').severity, 'critical'); assert.equal(find(food(3.4), 'food_low').severity, 'warning');
  assert.equal(find(food(7), 'food_watch').severity, 'info'); assert.deepEqual(food(12), []);
  assert.match(find(food(3.4), 'food_low').evidence, /3.4 days of human-edible nutrition for 2 colonists/);
  assert.match(find(diagnoseFood({ total_nutrition_days_approx: 3.4, people_fed: 20 }), 'food_low').evidence, /for 20 people \(colonists, slaves and prisoners\)/);
  const rot = checkColony(base(undefined, { logistics: { spoilage: { perishable_stacks: 20, rotting_within_2_days: 3, already_rotting: 2 } } }));
  assert.equal(find(rot, 'food_rotting').severity, 'warning'); assert.match(find(rot, 'food_rotting').title, /^5 food stacks/);
  assert.equal(find(checkColony(base(undefined, { logistics: { spoilage: { perishable_stacks: 100, rotting_within_2_days: 1, already_rotting: 0 } } })), 'food_rotting').severity, 'info');
  assert.equal(find(checkColony(base(undefined, { resources: { counted: { MedicineHerbal: 1 } } })), 'medicine_low').severity, 'warning');
  assert.ok(!ids(checkColony(base(undefined, { resources: { counted: { MedicineIndustrial: 5 } } }))).includes('medicine_low'));
  assert.ok(ids(checkColony(base(undefined, { resources: { counted: { Steel: 5 } }, alerts: [{ label: 'Low medicine' }] }))).includes('medicine_alert'));
});

test('power, rooms, production, backlogs, threats, conditions and research', () => {
  assert.equal(find(checkColony(base(undefined, { power: { net_w: -200, generation_w: 100, consumption_w: 300, battery_stored_wd: 10 } })), 'power_deficit').severity, 'critical');
  assert.equal(find(checkColony(base(undefined, { power: { net_w: -200, battery_stored_wd: 900 } })), 'power_deficit').severity, 'warning');
  assert.equal(find(checkColony(base(undefined, { power: { net_w: 5, unpowered_consumers: 3 } })), 'unpowered').severity, 'info');

  const rooms = { rooms: [{ role: 'bedroom', impressiveness: -5, impressiveness_stage: 'awful', owners: ['Ada'], temperature_c: 2, beauty_stage: 'ugly' }, { role: 'barracks', impressiveness_stage: 'awful', owners: ['Bo'], temperature_c: 21 }, { role: 'storeroom', impressiveness_stage: 'awful', owners: [], temperature_c: -20 }],
    beds: [{ bed: 'bed', owners: ['Ada'] }] };
  const f = checkColony(base(undefined, { rooms }));
  assert.match(find(f, 'awful_room').evidence, /-2 mood/); assert.equal(f.filter(x => x.id === 'awful_room').length, 2);
  assert.match(find(f, 'no_bed').evidence, /^Bo$/); assert.equal(f.filter(x => x.id === 'room_temperature').length, 1, 'a cold storeroom is not a risk to people');

  const bills = { workbenches: [{ bench: 'Stove', powered: false, bills: [{ label: 'Meal', suspended: false }] }, { bench: 'Bench', powered: true, bills: [{ label: 'Shirt', suspended: true }] }] };
  const p = checkColony(base(undefined, { bills }));
  assert.match(find(p, 'bench_unpowered').evidence, /Stove/); assert.match(find(p, 'bills_suspended').evidence, /Shirt at Bench/);

  const noClean = (n: string) => col(n, { work: { manual_priorities: true, priorities: { Doctor: 1, Cooking: 1, Growing: 1, Hauling: 1, Cleaning: 4, Firefighter: 1 }, cannot_do: [] } });
  const bl = checkColony(base([noClean('Ada'), noClean('Bo')], { logistics: { backlogs: { filth_to_clean: 70, items_to_haul: 10, buildings_to_repair: 80 } } }));
  assert.equal(find(bl, 'backlog_cleaning').severity, 'warning'); assert.match(find(bl, 'backlog_cleaning').evidence, /0 colonists cover Cleaning/);
  assert.ok(!ids(bl).includes('backlog_hauling')); assert.equal(find(bl, 'backlog_repair').severity, 'info');

  const th = checkColony(base([col('Ada', { drafted: true }), col('Bo')], { threats: { hostiles_visible: [{ faction: 'Pirates', kind: 'Raider', count: 4 }] }, logistics: { defense: { turrets: { 'mini-turret': 2 } } } }));
  assert.match(find(th, 'hostiles').title, /^4 hostiles are visible/); assert.match(find(th, 'hostiles').evidence, /1 colonists drafted, 2 turrets/);
  const cd = checkColony(base(undefined, { conditions: { map: [{ label: 'Toxic fallout', permanent: false, hours_left: 36 }] } }));
  assert.match(find(cd, 'condition').evidence, /36 hours left/);
  assert.equal(find(checkColony(base(undefined, { infrastructure: { research: { available: [{ label: 'x' }] } } })), 'no_research').severity, 'info');
  assert.ok(!ids(checkColony(base(undefined, { infrastructure: { research: { current: 'Smithing', available: [{ label: 'x' }] } } }))).includes('no_research'));
});

test('findings are sorted by severity and rendered grouped with evidence and the tool to look at', () => {
  const f = checkColony(base([col('Ada', { needs: { mood: 0.4, mood_break_min: 0.35, food: 0.05, rest: 1 } })], { resources: { total_nutrition_days_approx: 3 } }));
  const sev = f.map(x => x.severity); assert.deepEqual(sev, [...sev].sort((a, b) => ({ critical: 0, warning: 1, info: 2 }[a] - { critical: 0, warning: 1, info: 2 }[b])));
  const md = checkupMd(f, 1); assert.match(md, /## Critical \(1\)/); assert.match(md, /## Warnings \(2\)/); assert.match(md, /\(see get_base_status\)/);
});
