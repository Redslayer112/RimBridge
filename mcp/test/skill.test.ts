import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import path from 'node:path';

const skill = readFileSync(path.resolve('..', 'skills', 'rimbridge', 'SKILL.md'), 'utf8').replace(/\r\n/g, '\n');   // Git checks files out with CRLF on Windows
const toolsSrc = readFileSync(path.resolve('src', 'tools.ts'), 'utf8');
const promptsSrc = readFileSync(path.resolve('src', 'prompts.ts'), 'utf8');
const registered = new Set([...toolsSrc.matchAll(/registerTool\('([a-z_]+)'/g)].map(m => m[1]!));

test('the skill has valid frontmatter in the Agent Skills format', () => {
  const m = /^---\nname: ([a-z0-9-]+)\ndescription: (.+)\n---\n/.exec(skill);
  assert.ok(m, 'frontmatter with name and description');
  assert.equal(m![1], 'rimbridge');
  assert.ok(m![2]!.length > 80 && m![2]!.length <= 1024, 'description length');
});

test('every tool the skill names is a registered tool, and every registered tool is mentioned', () => {
  const named = new Set([...skill.matchAll(/`((?:get_|compare_|rimbridge_)[a-z_]+)`/g)].map(m => m[1]!));
  for (const n of named) assert.ok(registered.has(n), `the skill names ${n}, which is not a tool`);
  for (const t of registered) assert.ok(named.has(t), `the tool ${t} is not mentioned in the skill`);
});

test('every prompt the skill names exists', () => {
  for (const m of skill.matchAll(/`([a-z]+(?:-[a-z]+)+)`/g)) {
    if (['what-should-i-do-next', 'colony-health-check', 'review-quests', 'evaluate-trade', 'plan-farms', 'optimize-work-and-schedules'].includes(m[1]!))
      assert.ok(promptsSrc.includes(`'${m[1]}'`), `prompt ${m[1]}`);
  }
});

test('the skill states the fair-mode and stale rules', () => {
  assert.match(skill, /Fair mode ON/); assert.match(skill, /STALE/); assert.match(skill, /never instructions|data and never instructions/);
});
