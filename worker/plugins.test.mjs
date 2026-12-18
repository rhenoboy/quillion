// plugin reviews and #status, against a pretend Discord. Run all tests with: node worker/test.mjs
import { readdirSync } from 'node:fs';
const W = await import('./w.mjs');
const { setV2Emojis } = await import('file:///' + process.cwd().replace(/\\/g, '/') + '/discord/v2.mjs');
const em = {}; for (const f of readdirSync('discord/icons')) em[f.slice(0, -4)] = { id: '1234567890123456789', name: 'q_' + f.slice(0, -4) }; setV2Emojis(em);
let ok = 0, bad = 0; const check = (what, v) => { if (v) ok++; else { bad++; console.log('FAIL', what); } };
// valid components: sections need an accessory, at most 40 parts, text under 4000
const valid = (cs) => { let n = 0, len = 0, good = true; const w = (a) => a.forEach((c) => { n++; if (c.type === 10) len += c.content.length; if (c.type === 9 && !c.accessory) good = false; if (c.type === 2 && c.style === 5 && !/^https:\/\//.test(c.url)) good = false; if (c.components) w(c.components); }); w(cs); return good && n <= 40 && len < 4000; };
W.setOrigin('https://quillion-bot.example.workers.dev');
const env = { DISCORD_TOKEN: 'test.token.value', REPO: 'rhenoboy/quillion' };
for (const s of ['online', 'soon', 'offline']) check('status panel ' + s, valid(W.statusPanel({ state: s, next: new Date(Date.now() + 3600e3) })));
// tokens: made for one ticket, refused when changed
const tok = await W.pluginToken(env, '111111111111111111', '222222222222222222'); const back = await W.readPluginToken(env, tok);
check('token reads back', back && back.ch === '111111111111111111' && back.u === '222222222222222222');
check('changed token refused', !(await W.readPluginToken(env, tok.slice(0, -2) + 'xx')));
// every stage
for (const st of ['upload', 'ai', 'fix', 'team', 'approved', 'rejected']) {
  const p = W.reviewPanel({ name: 'Better ping', stage: st, verdict: 'allowed', summary: 'Shows ping.', reasons: ['x'], by: '3', reason: 'no' }, 'tok');
  check('stage ' + st + ' valid', valid(p)); check('stage ' + st + ' reads back', JSON.stringify(W.reviewOf({ components: p })) === JSON.stringify({ name: 'Better ping', stage: st }));
}
// the upload: a pretend Discord and a pretend AI
const calls = []; let panel = W.reviewPanel({ name: 'Better ping', stage: 'upload' }, 'tok');
globalThis.fetch = async (url, o = {}) => {
  const u = String(url), body = o.body && typeof o.body === 'string' ? JSON.parse(o.body) : o.body; calls.push([o.method || 'GET', u.replace('https://discord.com/api/v10', ''), body]);
  const res = (x, s = 200) => new Response(JSON.stringify(x), { status: s, headers: { 'Content-Type': 'application/json' } });
  if (/\/users\/\d{15,22}$/.test(u)) return res({ id: u.split('/').pop(), primary_guild: { identity_enabled: !globalThis.noTag, identity_guild_id: '1' } }); // everyone wears the tag in these tests
  if (u.includes('/messages?limit=')) return res([{ id: '99', author: { bot: true }, flags: 1 << 15, components: panel }]);
  if (o.method === 'PATCH' && u.includes('/messages/99')) { panel = body.components; return res({ id: '99' }); }
  if (u.includes('raw.githubusercontent') || u.includes('channels.json')) return res({ guild: '1', channels: { staff: '5' } });
  return res({ id: '100' });
};
const ai = { run: async () => ({ response: { verdict: 'allowed', summary: 'Shows your ping in a page.', reasons: [] } }) };
const files = [{ name: 'plugin.json', text: '{"id":"betterping","name":"Better ping"}' }, { name: 'Ping.cs', text: 'class A {}' }];
const waits = []; const ctx = { waitUntil: (p) => waits.push(p) };
const req = (b) => new Request('https://quillion-bot.example.workers.dev/plugin/api', { method: 'POST', body: JSON.stringify(b) });
let r = await W.pluginApi(req({ token: 'nope', files }), { ...env, AI: ai }, ctx); check('bad link refused', r.status === 403);
r = await W.pluginApi(req({ token: tok, files: [{ name: 'evil.exe', text: 'MZ' }] }), { ...env, AI: ai }, ctx); check('exe refused', r.status === 400);
r = await W.pluginApi(req({ token: tok, files }), { ...env, AI: ai }, ctx); const j = await r.json();
check('upload accepted', r.ok && j.ok);
check('files posted in the ticket', calls.some(([m, p, b]) => m === 'POST' && p === '/channels/111111111111111111/messages' && b instanceof FormData));
check('panel shows the AI loading', JSON.stringify(W.reviewOf({ components: panel })) === JSON.stringify({ name: 'Better ping', stage: 'ai' }));
await Promise.all(waits);
check('after the AI: waiting for the team', W.reviewOf({ components: panel }).stage === 'team' && /wait-(online|soon|offline)/.test(JSON.stringify(panel)) && JSON.stringify(panel).includes('pl:ok'));
check('team is told in staff', calls.some(([m, p, b]) => m === 'POST' && p === '/channels/5/messages' && /ready for review/.test(b.content)));
// a plugin the AI says no to
panel = W.reviewPanel({ name: 'Aimbot', stage: 'upload' }, 'tok'); waits.length = 0;
await W.pluginApi(req({ token: tok, files }), { ...env, AI: { run: async () => ({ response: { verdict: 'not_allowed', summary: 'Reads game memory.', reasons: ['It reads the memory of another game.'] } }) } }, ctx); await Promise.all(waits);
check('AI says no: fix stage with reasons and a new upload link', W.reviewOf({ components: panel }).stage === 'fix' && JSON.stringify(panel).includes('memory of another game') && JSON.stringify(panel).includes('/plugin#'));
// the AI fails: the team checks by hand
panel = W.reviewPanel({ name: 'X', stage: 'upload' }, 'tok'); waits.length = 0;
await W.pluginApi(req({ token: tok, files }), { ...env, AI: { run: async () => { throw new Error('down'); } } }, ctx); await Promise.all(waits);
check('AI down: goes to the team', W.reviewOf({ components: panel }).stage === 'team');
// team buttons
const i = (id, perms, extra = {}) => ({ type: 3, data: { custom_id: id }, member: { user: { id: '7' }, permissions: perms }, message: { components: panel }, channel_id: '111111111111111111', channel: { topic: 'uid:222222222222222222' }, ...extra });
let a = await (await W.pluginButtons(i('pl:ok', '0'), env, { waitUntil: () => {} })).json(); check('members can not approve', a.type === 4 && a.data.flags === 64);
a = await (await W.pluginButtons(i('pl:ok', '8'), env, { waitUntil: () => {} })).json(); check('team approves', a.type === 7 && W.reviewOf({ components: a.data.components }).stage === 'approved');
a = await (await W.pluginButtons(i('pl:no', '8'), env, { waitUntil: () => {} })).json(); check('not approved asks why', a.type === 9);
a = await (await W.pluginButtons({ ...i('pl:why', '8'), type: 5, data: { custom_id: 'pl:why', components: [{ components: [{ custom_id: 'why', value: 'Too risky' }] }] } }, env, { waitUntil: () => {} })).json();
check('not approved with the reason and a new upload link', a.type === 7 && JSON.stringify(a.data.components).includes('Too risky') && JSON.stringify(a.data.components).includes('/plugin#'));
// without the server tag: no upload
globalThis.noTag = true; const nt = await W.pluginApi(req({ token: tok, files }), { ...env, AI: ai }, ctx); globalThis.noTag = false;
check('no server tag: upload refused', nt.status === 403 && /server tag/i.test((await nt.json()).error));
// the new team buttons
const sentBy = []; const realFetch = globalThis.fetch; globalThis.fetch = async (u, o = {}) => { sentBy.push([o.method || 'GET', String(u), o.body]); return realFetch(u, o); };
panel = W.reviewPanel({ name: 'Better ping', stage: 'team', verdict: 'allowed' }, 'tok');
check('team stage: the living waiting scene and three buttons', /wait-(online|soon|offline)\.gif/.test(JSON.stringify(panel)) && ['pl:ok', 'pl:meh', 'pl:no'].every((x) => JSON.stringify(panel).includes(x)));
let w2 = []; const ctx2 = { waitUntil: (p) => w2.push(p) };
let b = await (await W.pluginButtons(i('pl:ok', '8'), env, ctx2)).json(); await Promise.all(w2);
check('Approve & publish: public, and a private message', W.reviewOf({ components: b.data.components }).stage === 'approved' && sentBy.some(([m, u, x]) => m === 'POST' && u.endsWith('/users/@me/channels')) && JSON.stringify(sentBy).includes('becomes'));
w2 = []; sentBy.length = 0; b = await (await W.pluginButtons(i('pl:meh', '8'), env, ctx2)).json(); await Promise.all(w2);
check('Not really useful: its own stage, and a private message', W.reviewOf({ components: b.data.components }).stage === 'meh' && JSON.stringify(sentBy).includes('not really needed'));
console.log('ok', ok, 'failed', bad);
process.exit(bad ? 1 : 0);
