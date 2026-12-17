import { test } from 'node:test';
import assert from 'node:assert/strict';
import { RULES, TOPICS, referenceMd, topicIds } from '../src/reference.ts';
import { checkColony } from '../src/checkup.ts';

type J = Record<string, unknown>;
const colonist = (mood: number, brk: number): J => ({ name: 'Ada', location: 'map 0 (home)', needs: { mood, mood_break_min: brk, food: 1, rest: 1 }, mood_thoughts: [], injuries: [],
  work: { manual_priorities: true, priorities: { Doctor: 1, Cooking: 1, Growing: 1, Hauling: 1, Cleaning: 1, Firefighter: 1 }, cannot_do: [] } });

test('every topic has a body and at least one wiki or forum source', () => {
  for (const t of TOPICS) { assert.ok(t.body.length > 120, t.id); assert.ok(t.sources.length >= 1 && t.sources.every(s => s.startsWith('https://')), t.id); assert.ok(t.summary.length > 10, t.id); }
  assert.equal(new Set(topicIds()).size, TOPICS.length, 'unique ids');
});

test('the reference text is generated from the constants the checkup uses', () => {
  const mood = referenceMd('mood');
  assert.ok(mood.includes(`default threshold is ${Math.round(RULES.defaultBreakThreshold * 100)}%`));
  // the checkup prints the same three thresholds for a default colonist
  const f = checkColony({ colonists: [colonist(0.30, RULES.defaultBreakThreshold)] })[0]!;
  assert.match(f.evidence, /minor break below 35%, major below 20%, extreme below 5%/);
  assert.match(mood, /minor breaks start below it, major breaks below 20% \(4\/7 of the threshold\), extreme breaks below 5% \(1\/7 of the threshold\)/i);
  const rooms = referenceMd('rooms');
  for (const [role, v] of Object.entries(RULES.awfulRoomMood)) assert.ok(rooms.includes(`awful ${v}`), `${role} ${v}`);
  assert.ok(referenceMd('food').includes(String(RULES.nutritionPerAdultPerDay)));
  assert.ok(referenceMd('temperature').includes(`${RULES.unsafeRoomLowC} C`) && referenceMd('temperature').includes(`${RULES.unsafeRoomHighC} C`));
});

test('the heuristics topic says it is opinion, and an unknown topic lists the valid ones', () => {
  assert.match(referenceMd('heuristics'), /not game rules|not rules/); assert.match(referenceMd('nope'), /Unknown topic "nope"\. Topics: mood, rooms/);
  assert.match(referenceMd(), /Ask for one topic/);
});
