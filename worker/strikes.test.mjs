// strikes for plugins, against a pretend Discord. Run all tests with: node worker/test.mjs
import { readdirSync } from 'node:fs'; import { DatabaseSync } from 'node:sqlite';
const W = await import('./w.mjs');
const { setV2Emojis } = await import('file:///' + process.cwd().replace(/\\/g, '/') + '/discord/v2.mjs');
const em = {}; for (const f of readdirSync('discord/icons')) em[f.slice(0, -4)] = { id: '1234567890123456789', name: 'q_' + f.slice(0, -4) }; setV2Emojis(em);
W.setOrigin('https://quillion-bot.example.workers.dev');
let ok = 0, bad = 0; const check = (w, v) => { if (v) ok++; else { bad++; console.log('FAIL', w); } };
// the real little database of the Worker, with SQLite like Cloudflare gives it
const db = new DatabaseSync(':memory:'), store = { sql: { exec: (q, ...v) => { const st = db.prepare(q), r = /^\s*SELECT/i.test(q) ? st.all(...v) : (st.run(...v), []); return { toArray: () => r }; } }, setAlarm: async () => {}, deleteAlarm: async () => {} };
const obj = new W.Clicks({ storage: store });
const env = { DISCORD_TOKEN: 'test.token.value', REPO: 'rhenoboy/quillion', CLICKS: { idFromName: (n) => n, get: () => ({ fetch: (u, o) => obj.fetch(new Request(u, o)) }) } };
const sent = []; let dmOpen = true;
globalThis.fetch = async (url, o = {}) => {
  const u = String(url), body = o.body && typeof o.body === 'string' ? JSON.parse(o.body) : o.body; sent.push([o.method || 'GET', u.replace('https://discord.com/api/v10', ''), body]);
  const res = (x, s = 200) => new Response(JSON.stringify(x), { status: s, headers: { 'Content-Type': 'application/json' } });
  if (/\/users\/\d{15,22}$/.test(u)) return res({ id: u.split('/').pop(), primary_guild: { identity_enabled: !globalThis.noTag, identity_guild_id: '1' } }); // everyone wears the tag in these tests
  if (u.endsWith('/users/@me/channels')) return dmOpen ? res({ id: '900' }) : res({ message: 'no' }, 403);
  if (/\/guilds\/1$/.test(u)) return res({ id: '1', owner_id: '999', roles: [{ id: '1', name: '@everyone', permissions: '0' }, { id: '44', name: '⏳ | Quarantine', permissions: '0' }, { id: '55', name: 'Moderator', permissions: '8192' }] });
  if (/\/guilds\/1\/members\/222/.test(u) && (o.method || 'GET') === 'GET') return res({ user: { id: '222222222222222222', username: 'kid' }, roles: [] });
  if (/\/guilds\/1\/members\/444/.test(u) && (o.method || 'GET') === 'GET') return res({ user: { id: '444444444444444444', username: 'mod' }, roles: ['55'] });
  if (/\/guilds\/1\/channels$/.test(u)) return res([]);
  if (u.includes('channels.json') || u.includes('raw.githubusercontent')) return res({ guild: '1', channels: { staff: '5', 'security-log': '6' } });
  return res({ id: '100' });
};
const panel = () => W.reviewPanel({ name: 'Aim Helper', stage: 'fix', summary: 'Reads game memory.', reasons: ['It reads the memory of a game.'] }, 'tok');
check('flagged panel has the strike button', JSON.stringify(panel()).includes('pl:strike'));
const click = async (msgId, perms = '8', p = panel(), uid = '222222222222222222') => { const waits = []; const i = { type: 3, id: 'i', guild_id: '1', data: { custom_id: 'pl:strike' }, member: { user: { id: '7' }, permissions: perms }, message: { id: msgId, components: p }, channel_id: '111111111111111111', channel: { topic: `🧩 Plugin ticket · opened by <@${uid}> · uid:${uid}` } };
  const r = await (await W.pluginButtons(i, env, { waitUntil: (x) => waits.push(x) })).json(); await Promise.all(waits); return { r, p: i.message.components }; };
let x = await click('m1', '0'); check('a member can not give a strike', x.r.type === 4 && x.r.data.flags === 64);
sent.length = 0; x = await click('m1');
const dm = sent.find(([m, p]) => m === 'POST' && p === '/channels/900/messages'), dmText = JSON.stringify(dm && dm[2]);
check('strike 1: private message with 1/3 and 2 chances', dm && dmText.includes('Strike 1/3') && dmText.includes('2 chances'));
check('strike 1: the button is gone and the panel says it', !JSON.stringify(x.p).includes('pl:strike') && JSON.stringify(x.p).includes('Strike 1/3'));
const mute = (h) => sent.some(([m, p, b]) => m === 'PATCH' && /members\/222/.test(p) && b && b.communication_disabled_until && Math.abs(Date.parse(b.communication_disabled_until) - Date.now() - h * 3600e3) < 60e3);
const hidden = () => sent.some(([m, p]) => m === 'PUT' && /members\/222222222222222222\/roles\/44/.test(p));
const release = (h) => sent.some(([m, p, b]) => p === '/channels/6/messages' && b && (b.content.match(/release:(\d+)/) || [])[1] && Math.abs(+b.content.match(/release:(\d+)/)[1] - Date.now() / 1000 - h * 3600) < 60);
check('strike 1: invisible 1 hour, not muted, back by itself', hidden() && release(1) && !sent.some(([m, p, b]) => m === 'PATCH' && b && b.communication_disabled_until) && dmText.includes('invisible') && dmText.includes('1 hour'));
check('the team hears it', sent.some(([m, p, b]) => p === '/channels/5/messages' && /strike 1\/3/i.test(b.content)));
sent.length = 0; x = await click('m1'); check('the same plugin gets no second strike', !sent.some(([m, p]) => p === '/channels/900/messages') && JSON.stringify(x.p).includes('already has its strike'));
sent.length = 0; await click('m2'); check('strike 2: 1 chance', JSON.stringify(sent).includes('Strike 2/3') && JSON.stringify(sent).includes('1 chance'));
check('strike 2: invisible 1 hour and muted 2 hours', hidden() && release(1) && mute(2) && JSON.stringify(sent).includes('muted'));
dmOpen = false; sent.length = 0; await click('m3');
const inTicket = sent.find(([m, p]) => m === 'POST' && p === '/channels/111111111111111111/messages');
check('strike 3: invisible 12 hours and muted 24 hours', hidden() && release(12) && mute(24));
check('strike 3 with closed private messages: told in the ticket, and no more plugins', inTicket && JSON.stringify(inTicket[2]).includes('Strike 3/3') && JSON.stringify(inTicket[2]).includes('can not send plugins any more') && !('content' in inTicket[2]));
// banned: no ticket, no upload
const open = await (await W.tickets({ type: 3, data: { custom_id: 'tk:open:plugin' }, member: { user: { id: '222222222222222222' }, permissions: '0' } }, { waitUntil: () => {} }, env)).json();
check('banned: no new plugin ticket', open.type === 4 && /can not send plugins/.test(open.data.content));
const other = await (await W.tickets({ type: 3, data: { custom_id: 'tk:open:plugin' }, member: { user: { id: '333333333333333333' }, permissions: '0' } }, { waitUntil: () => {} }, env)).json();
check('someone else still can', other.type === 9);
const tok = await W.pluginToken(env, '111111111111111111', '222222222222222222');
const up = await W.pluginApi(new Request('https://x/plugin/api', { method: 'POST', body: JSON.stringify({ token: tok, files: [{ name: 'plugin.json', text: '{}' }, { name: 'A.cs', text: 'x' }] }) }), env, { waitUntil: () => {} });
check('banned: upload refused', up.status === 403 && /can not send plugins/.test((await up.json()).error));
// a team member: shown, never kept, never punished
sent.length = 0; dmOpen = true; const tp = await click('t1', '8', panel(), '444444444444444444');
check('team: no punishment, and told so', !sent.some(([m, p]) => /members\/444.*roles|members\/444$/.test(p) && m !== 'GET') && JSON.stringify(sent).includes('no punishment'));
const again = await (await W.tickets({ type: 3, data: { custom_id: 'tk:open:plugin' }, member: { user: { id: '444444444444444444' }, permissions: '8' } }, { waitUntil: () => {} }, env)).json();
check('team: can still open plugin tickets', again.type === 9);
console.log('ok', ok, 'failed', bad);
process.exit(bad ? 1 : 0);
