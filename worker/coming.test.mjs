// "What is coming" in #why-quillion: one message in #plans is one plan, and a plugin that is online leaves the list.
import assert from 'node:assert/strict';
import { comingPlans, comingPanel } from './w.mjs'; // made by worker/test.mjs
const msgs = [ // Discord gives the newest first
  { content: 'Server picker\nFind the servers with the lowest ping.', flags: 0 },
  { content: '', flags: 1 << 15 }, // the panel of the bot itself
  { content: '**Aim lab**\nTrain your aim.\nWith advice on your sens.', flags: 0 },
  { content: '   ', flags: 0 },
];
assert.deepEqual(comingPlans(msgs, new Set()), [{ name: 'Aim lab', about: 'Train your aim. With advice on your sens.' }, { name: 'Server picker', about: 'Find the servers with the lowest ping.' }]);
assert.deepEqual(comingPlans(msgs, new Set(['aim lab'])).map((p) => p.name), ['Server picker']);
const panel = comingPanel(comingPlans(msgs, new Set()), { ideas: '1', plugins: '2', roles: '3' }), all = JSON.stringify(panel);
assert.ok(all.includes('**Aim lab** · Train your aim.') && all.includes('**Server picker** · '), 'each plan is one line: its name in bold, then its text');
const count = (cs) => cs.reduce((n, c) => n + 1 + count(c.components || []), 0);
assert.ok(count(comingPanel(comingPlans(Array.from({ length: 30 }, (_, i) => ({ content: `Plan ${i}\nText`, flags: 0 })), new Set()), {})) <= 40, 'at most 40 parts: the Discord limit');
assert.ok(JSON.stringify(comingPanel([], { ideas: '1' })).includes('Nothing announced'));
console.log('coming: ok');
