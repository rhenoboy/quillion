// the AI helper, the team and the transcript in tickets, against a pretend Discord. Run all tests with: node worker/test.mjs
import { readdirSync } from 'node:fs';
const W = await import('./w.mjs');
const { setV2Emojis, toV2 } = await import('file:///' + process.cwd().replace(/\\/g, '/') + '/discord/v2.mjs');
const em = {}; for (const f of readdirSync('discord/icons')) em[f.slice(0, -4)] = { id: '1234567890123456789', name: 'q_' + f.slice(0, -4) }; setV2Emojis(em);
let ok = 0, bad = 0; const check = (w, v) => { if (v) ok++; else { bad++; console.log('FAIL', w); } };
const OWNER = '222222222222222222', CH = { id: '333333333333333333', name: 'help-kid', topic: `❓ Help ticket · opened by <@${OWNER}> · uid:${OWNER}`, last_message_id: '9' };
const intro = { id: '1', author: { id: 'bot', bot: true }, timestamp: new Date(Date.now() - 6e5).toISOString(), flags: 1 << 15, components: toV2({ embeds: [{ title: '❓ FPS overlay does not show', description: 'It only shows -- in Roblox' }] }).components };
let msgs = [], log = [], aiOut = { answer: 'Restart Quillion as admin and press Ctrl+Shift+F.', call_team: false }, aiSeen = [];
globalThis.fetch = async (url, o = {}) => {
  const u = String(url), m = o.method || 'GET', body = o.body && typeof o.body === 'string' ? JSON.parse(o.body) : o.body;
  const res = (x, s = 200) => new Response(JSON.stringify(x), { status: s, headers: { 'Content-Type': 'application/json' } });
  log.push({ m, u, body });
  if (/messages\?limit/.test(u)) return res([...msgs].reverse());
  if (/\/reactions\//.test(u)) { const id = u.split('/messages/')[1].split('/')[0]; const x = msgs.find((y) => y.id === id); if (x) x.reactions = [{ me: true }]; return new Response(null, { status: 204 }); }
  if (u.endsWith('/typing')) return new Response(null, { status: 204 });
  if (m === 'POST' && u.endsWith(`/channels/${CH.id}/messages`)) { const x = { id: String(100 + log.length), author: { id: 'bot', bot: true }, timestamp: new Date().toISOString(), flags: body.flags, components: body.components }; msgs.push(x); return res(x); }
  if (m === 'PATCH' && u.includes(`/channels/${CH.id}/messages/`)) { const x = msgs.find((y) => y.id === u.split('/').pop()); if (x) x.components = body.components; return res(x || {}); }
  if (m === 'DELETE') { msgs = msgs.filter((y) => y.id !== u.split('/').pop()); return new Response(null, { status: 204 }); }
  if (m === 'GET' && u.endsWith(`/channels/${CH.id}`)) return res({ ...CH, guild_id: '1' });
  if (/\/guilds\/1$/.test(u)) return res({ owner_id: '999', roles: [{ id: '55', name: 'Moderator', permissions: '8192' }, { id: '66', name: '🎫 | Team', permissions: '0' }] });
  if (u.includes('channels.json') || u.includes('raw.githubusercontent')) return res({ guild: '1', channels: { staff: '5' } });
  return res({});
};
const env = { DISCORD_TOKEN: 't', REPO: 'r', AI: { run: async (_, a) => { aiSeen.push(a.messages); return { response: aiOut }; } } };
const cfg = { guild: '1', channels: { staff: '5' } };
const answers = () => msgs.filter((x) => (JSON.stringify(x.components) || '').includes('"id":500'));
const J = (x) => JSON.stringify(x) || '';
// 1. a new ticket: typing line, a moving panel, which turns into the answer
msgs = [intro]; await W.helpOne(env, cfg, CH);
check('typing line sent', log.some((l) => l.u.endsWith('/typing')));
check('the typing panel became the answer (one message)', msgs.length === 2 && answers().length === 1 && J(answers()[0]).includes('Ctrl+Shift+F') && !J(answers()[0]).includes('load-think'));
check('answer says read and answered in', J(answers()[0]).includes('Read and answered in'));
check('answer has Ask the AI and Call the team', J(answers()[0]).includes('tk:ask') && J(answers()[0]).includes('tk:human'));
check('the typing panel used the moving picture', log.some((l) => l.m === 'POST' && J(l.body).includes('load-think')));
// 2. nothing new: nothing happens
const n0 = log.length; await W.helpOne(env, cfg, CH); check('nothing new: no extra answer', answers().length === 1 && !log.slice(n0).some((l) => l.m === 'POST'));
// 3. the member writes: seen at once, answer after the wait
msgs.push({ id: '20', author: { id: OWNER }, content: 'still -- in roblox', timestamp: new Date().toISOString() });
await W.helpOne(env, cfg, CH);
check('new message: seen mark at once', msgs.find((x) => x.id === '20').reactions && log.some((l) => l.m === 'PUT' && l.u.includes('q_check')));
check('still typing: no answer yet', answers().length === 1);
msgs.find((x) => x.id === '20').timestamp = new Date(Date.now() - 60000).toISOString();
aiOut = { answer: 'Which game mode do you play, borderless or fullscreen?', call_team: false };
await W.helpOne(env, cfg, CH); check('then a new answer', answers().length === 2);
check('the AI got the whole talk', J(aiSeen[aiSeen.length - 1]).includes('still -- in roblox') && J(aiSeen[aiSeen.length - 1]).includes('Restart Quillion as admin'));
// 4. a message without readable words (no Message Content): one clear note
msgs.push({ id: '25', author: { id: OWNER }, content: '', timestamp: new Date(Date.now() - 60000).toISOString() });
await W.helpOne(env, cfg, CH); await W.helpOne(env, cfg, CH);
check('cannot read: one note with Ask the AI', msgs.filter((x) => J(x.components).includes('"id":504')).length === 1 && J(msgs[msgs.length - 1].components).includes('tk:ask'));
msgs = msgs.filter((x) => x.id !== '25' && !J(x.components).includes('"id":504'));
// 5. Ask the AI button: a form, then the panel turns into the answer with the question on top
let r = await W.tickets({ type: 3, data: { custom_id: 'tk:ask' }, member: { user: { id: OWNER, username: 'kid' }, roles: [] }, channel: CH }, { waitUntil() {} }, env); let b = await r.json();
check('Ask the AI opens a form', b.type === 9 && b.data.custom_id === 'tk:askq');
r = await W.tickets({ type: 3, data: { custom_id: 'tk:ask' }, member: { user: { id: '777', username: 'other' }, roles: [] }, channel: CH }, { waitUntil() {} }, env); b = await r.json();
check('someone else can not ask', b.type === 4 && b.data.flags === 64);
let edited = null; const waits = [];
r = await W.tickets({ type: 5, data: { custom_id: 'tk:askq', components: [{ components: [{ custom_id: 'q', value: 'Borderless. And what now?' }] }] }, member: { user: { id: OWNER, username: 'kid', global_name: 'Kid' }, roles: [] }, channel: CH, reply: (d) => { edited = d; } }, { waitUntil(p) { waits.push(p); } }, env); b = await r.json();
check('the question shows at once with the typing panel', b.type === 4 && J(b.data).includes('load-think') && J(b.data).includes('Borderless. And what now?'));
aiOut = { answer: 'Then turn on the overlay in Quillion and restart the game.', call_team: false };
await Promise.all(waits);
check('then it becomes the answer with the question on top', edited && J(edited).includes('"id":503') && J(edited).includes('"id":500') && J(edited).includes('restart the game'));
check('the AI got the question and the talk', J(aiSeen[aiSeen.length - 1]).includes('Borderless. And what now?') && J(aiSeen[aiSeen.length - 1]).includes('still -- in roblox'));
// 6. the AI calls the team
msgs.push({ id: '30', author: { id: OWNER }, content: 'my pc crashes when i open it', timestamp: new Date(Date.now() - 60000).toISOString() });
aiOut = { answer: 'That sounds like a real bug. I call the team for you.', call_team: true };
await W.helpOne(env, cfg, CH);
const called = log.find((l) => l.m === 'POST' && J(l.body).includes('"id":501'));
check('the AI calls the team: owner and moderators pinged', called && called.body.allowed_mentions.users.includes('999') && called.body.allowed_mentions.roles.includes('55'));
check('when it calls, no Call button', !J(answers()[answers().length - 1]).includes('tk:human'));
const n = answers().length; msgs.push({ id: '40', author: { id: OWNER }, content: 'hello?', timestamp: new Date(Date.now() - 60000).toISOString() });
await W.helpOne(env, cfg, CH); check('team called: the AI stays quiet', answers().length === n);
// 7. a team answer also stops it
msgs = [intro, { id: '2', author: { id: 'bot', bot: true }, timestamp: new Date().toISOString(), flags: 1 << 15, components: W.teamAnswer({ id: '9', avatar: null }, 'SILENT', 'yooo whats the problem??') }, { id: '3', author: { id: OWNER }, content: 'it crashes', timestamp: new Date(Date.now() - 6e4).toISOString() }];
await W.helpOne(env, cfg, CH); check('the team answered: the AI stays out', answers().length === 0);
// 8. the AI fails: the typing panel goes away and the team is called
msgs = [intro]; env.AI.run = async () => { throw new Error('down'); };
await W.helpOne(env, cfg, CH); check('AI down: typing panel removed, team called', !msgs.some((x) => J(x.components).includes('load-think')) && msgs.some((x) => J(x.components).includes('"id":501')));
// 9. Team role pinged when called; the first team member who talks takes the ticket and the banner changes
msgs = [intro]; env.AI.run = async () => ({ response: { answer: 'I call the team.', call_team: true } });
await W.helpOne(env, cfg, CH);
const call = msgs.find((x) => J(x.components).includes('"id":501'));
check('Team role pinged too', J(call.components).includes('<@&66>') && log.some((l) => l.m === 'POST' && l.body && l.body.allowed_mentions && (l.body.allowed_mentions.roles || []).includes('66')));
msgs.push({ id: '50', author: { id: '444', username: 'helper', global_name: 'Helper' }, content: 'hey, I can help', timestamp: new Date(Date.now() - 30000).toISOString() });
await W.helpOne(env, cfg, CH);
const c2 = msgs.find((x) => x.id === call.id);
check('banner changes: who helps', J(c2.components).includes('"id":506') && J(c2.components).includes('<@444> is helping you') && J(c2.components).includes('load-here') && !J(c2.components).includes('wait-'));
check('the pings line stays', J(c2.components).includes('<@&55>'));
const n9 = log.filter((l) => l.m === 'PATCH').length; msgs.push({ id: '51', author: { id: '555', username: 'second' }, content: 'me too', timestamp: new Date().toISOString() });
await W.helpOne(env, cfg, CH); check('the first one keeps it', log.filter((l) => l.m === 'PATCH').length === n9);
// a team answer from the panel also takes it
msgs = [intro]; await W.helpOne(env, cfg, CH);
msgs.push({ id: '60', author: { id: 'bot', bot: true }, timestamp: new Date().toISOString(), components: W.teamAnswer({ id: '9', avatar: null }, 'SILENT', 'yo') });
await W.helpOne(env, cfg, CH);
check('an answer from the panel takes it too', J(msgs.find((x) => J(x.components).includes('"id":501')).components).includes('SILENT is helping you'));
// 10. answering from the panel or the app (same call), also by the one who opened the ticket
const boss = { member: { user: { id: OWNER, username: 'silent', global_name: 'SILENT', avatar: null } } }, say = (text) => W.panelTicketAct(env, cfg, boss, { act: 'ticket-reply', v: { id: CH.id, text } });
const helpers = () => msgs.filter((x) => J(x.components).includes('"id":506'));
msgs = [intro]; await W.helpOne(env, cfg, CH); await say('yo');
check('panel answer after a call: banner changes at once', helpers().length === 1 && J(helpers()[0]).includes('"id":501') && J(helpers()[0]).includes(`<@${OWNER}> is helping you`) && J(msgs[msgs.length - 1]).includes('yo'));
await say('again'); await W.helpOne(env, cfg, CH); check('a second answer: still one banner', helpers().length === 1);
msgs = [intro]; await say('hello'); check('panel answer without a call: banner comes first, then the answer', msgs.length === 3 && helpers().length === 1 && J(msgs[2]).includes('hello'));
await W.helpOne(env, cfg, CH); check('the AI stays quiet after it', answers().length === 0);
await W.callTeam(env, cfg, CH, OWNER, 'Asked for the team.'); check('the member can still call the team later', msgs.some((x) => J(x.components).includes('The team is called')));
await say('back'); check('and a new panel answer takes that call', !msgs.some((x) => J(x.components).includes('The team is called')));
// 11. a slow answer is not given twice, a broken one is cleaned up
const typing = (ago, q) => ({ id: 'ty' + ago, author: { id: 'bot', bot: true }, flags: 1 << 15, timestamp: new Date(Date.now() - ago).toISOString(), components: [{ type: 17, components: [...(q ? [{ type: 10, id: 503, content: '> ' + q }] : []), { type: 10, id: 505, content: 'x' }] }] });
env.AI.run = async (_, a) => { aiSeen.push(a.messages); return { response: { answer: 'Fine.', call_team: false } }; };
msgs = [intro, typing(30000)]; check('still writing: waits', (await W.helpOne(env, cfg, CH)) === false && answers().length === 0);
msgs = [intro, typing(200000)]; await W.helpOne(env, cfg, CH); check('broken off: removed and answered', !msgs.some((x) => x.id === 'ty200000') && answers().length === 1);
msgs = [intro, typing(200000, 'my question')]; await W.helpOne(env, cfg, CH); check('a broken question stays and the team is called', J(msgs).includes('my question') && J(msgs).includes('"id":501'));
// 12. the team can be called again after someone helped, not twice in a row
msgs = [intro]; check('call: yes', await W.callTeam(env, cfg, CH, OWNER, 'a') === true); check('call again: already known', !(await W.callTeam(env, cfg, CH, OWNER, 'b')));
await say('hi'); msgs.find((x) => J(x.components).includes('"id":506')).timestamp = new Date(Date.now() - 7e5).toISOString();
check('after help and 10 minutes: called again', await W.callTeam(env, cfg, CH, OWNER, 'c') === true); await say('back'); check('the newest call is taken', msgs.filter((x) => J(x.components).includes('"id":506')).length === 2);
// 13. the transcript has the words of the team and the AI
const pdf = (m) => Buffer.from(W.ticketPdf(CH, m, OWNER, { id: '1', username: 'x' })).toString('latin1');
const one = pdf([intro, { id: '7', author: { id: 'bot', bot: true, username: 'q' }, timestamp: new Date().toISOString(), flags: 1 << 15, components: W.teamAnswer({ id: '9' }, 'SILENT', 'Restart your pc please') }]);
check('transcript: team answer and the form', one.includes('Restart your pc please') && one.includes('SILENT') && one.includes('FPS overlay does not show') && !one.includes('0.87 0.13 0.25'));
// 14. more than ten tickets: every one gets its turn
const f0 = globalThis.fetch, asked = new Set(), many = Array.from({ length: 13 }, (_, n) => ({ ...CH, id: String(700000000000000000n + BigInt(n)), type: 0, last_message_id: String(800000000000000000n + BigInt(n)) }));
globalThis.fetch = async (u, o) => { const x = String(u); if (/\/guilds\/1\/channels$/.test(x)) return new Response(JSON.stringify(many)); const m = x.match(/channels\/(7\d{17})\/messages\?/); if (m) { asked.add(m[1]); return new Response(JSON.stringify([{ id: '2', author: { id: '444' }, content: 'x', timestamp: new Date().toISOString() }, intro])); } return f0(u, o); };
for (let n = 0; n < 4; n++) await W.ticketHelper(env); check('13 tickets: all looked at in 4 minutes', asked.size === 13); globalThis.fetch = f0;
// 15. a short punishment does not end a longer one
const now = Math.floor(Date.now() / 1000), del = []; let lines = [[now - 5, '11'], [now + 9999, '11'], [now - 5, '22']].map(([t, u], n) => ({ id: String(n), author: { bot: true }, content: `x\n-# release:${t} uid:${u}` }));
globalThis.fetch = async (u, o = {}) => { const x = String(u); if (o.method === 'DELETE') { del.push(x); return new Response(null, { status: 204 }); } if (/messages\?limit=100/.test(x)) return new Response(JSON.stringify(lines)); if (/roles$/.test(x)) return new Response(JSON.stringify([{ id: '3', name: '⏳ | Quarantine' }])); if (o.method === 'PATCH') return new Response('{}'); return f0(u, o); };
await W.releaseQuarantine(env); check('only the one without a longer time comes back', del.length === 1 && del[0].includes('/members/22/')); globalThis.fetch = f0;
// 16. a busy log: the end of a punishment is further back than 100 messages
const page = (n) => Array.from({ length: 100 }, (_, i) => ({ id: `${n}${i}`, author: { bot: true }, content: 'joined' })), asked2 = []; let old = [{ id: 'old', author: { bot: true }, content: `x\n-# release:${now - 5} uid:33` }], first = page(1); del.length = 0;
globalThis.fetch = async (u, o = {}) => { const x = String(u); if (o.method === 'DELETE') { del.push(x); return new Response(null, { status: 204 }); } if (/messages\?limit=100/.test(x)) { asked2.push(x); return new Response(JSON.stringify(/before=/.test(x) ? old : first)); } if (/roles$/.test(x)) return new Response(JSON.stringify([{ id: '3', name: '⏳ | Quarantine' }])); if (o.method === 'PATCH') return new Response('{}'); return f0(u, o); };
await W.releaseQuarantine(env); check('busy log: a normal minute asks for one page', asked2.length === 1 && !del.length);
await W.releaseQuarantine(env, true); check('busy log: the deep look finds and frees them', del.length === 1 && del[0].includes('/members/33/'));
first = [{ id: 'new', author: { bot: true }, content: `x\n-# release:${now - 5} uid:44` }, ...page(2).slice(1)]; old = [{ id: 'old', author: { bot: true }, content: `x\n-# release:${now + 9999} uid:44` }]; del.length = 0;
await W.releaseQuarantine(env); check('busy log: a longer punishment further back still counts', !del.length); globalThis.fetch = f0;
console.log('ok', ok, 'failed', bad);
process.exit(bad ? 1 : 0);
