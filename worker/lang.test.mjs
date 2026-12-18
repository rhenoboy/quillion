// "In my language", against a pretend Discord. Run all tests with: node worker/test.mjs
import { readdirSync, readFileSync, existsSync } from 'node:fs';
const W = await import('./w.mjs');
const base = 'file:///' + process.cwd().replace(/\\/g, '/');
const { setV2Emojis, toV2 } = await import(base + '/discord/v2.mjs'); const P = await import(base + '/discord/posts.mjs'); const { COUNTRIES, countryRole, TRANSLATE_ROLE } = await import(base + '/discord/lang.mjs');
const em = {}; for (const f of readdirSync('discord/icons')) em[f.slice(0, -4)] = { id: '1234567890123456789', name: 'q_' + f.slice(0, -4) }; setV2Emojis(em); P.setEmojis(em);
let ok = 0, bad = 0; const check = (w, v) => { if (v) ok++; else { bad++; console.log('FAIL', w); } };
const roles = [{ id: '1', name: '@everyone' }, ...COUNTRIES.map((c, n) => ({ id: String(100 + n), name: countryRole(c) })), { id: '200', name: TRANSLATE_ROLE }];
const sent = []; let edits = [];
globalThis.fetch = async (url, o = {}) => {
  const u = String(url), body = o.body && typeof o.body === 'string' ? JSON.parse(o.body) : o.body; sent.push([o.method || 'GET', u, body]);
  const res = (x, s = 200) => new Response(JSON.stringify(x), { status: s, headers: { 'Content-Type': 'application/json' } });
  if (/\/guilds\/1\/roles$/.test(u)) return res(roles);
  if (u.includes('/webhooks/')) { edits.push(body); return res({}); }
  if (/\/channels\/9\/messages\/55$/.test(u)) return res({ id: '55', channel_id: '9', content: '', components: P.panel('rules', P.head('Server rules', 'Be kind.')) });
  return res({});
};
const env = { DISCORD_TOKEN: 't', REPO: 'r', AI: { run: async (model, q) => ({ response: 'Hallo, wees aardig.' }) } };
const post = { id: '55', channel_id: '9', components: P.panel('rules', P.head('Server rules', 'Be kind.')) };
const ix = (roleIds, extra = {}) => ({ type: 3, guild_id: '1', id: 'i', token: 'tok', application_id: 'app', channel_id: '9', data: { custom_id: 'tr:msg' }, member: { user: { id: '7' }, roles: roleIds }, message: post, ...extra });
const go = async (i) => { const waits = []; const r = await (await W.translate(i, env, { waitUntil: (p) => waits.push(p) })).json(); await Promise.all(waits); return r; };
// panels and messages get the button
check('every info panel has In my language', P.infoPosts({ L: () => '#x', U: () => 'https://x', REPO: 'r', REPO_URL: 'https://x', PLUGINS: [], SOON: [] }).every(([, c]) => JSON.stringify(c).includes('tr:msg')));
check('a public bot message gets the button', JSON.stringify(toV2({ embeds: [{ title: 'News', description: 'x' }] })).includes('tr:msg'));
check('an answer only you see does not', !JSON.stringify(toV2({ flags: 64, embeds: [{ title: 'x' }] })).includes('tr:msg'));
// no country yet: pick one
let r = await go(ix([])); const menu = r.data && r.data.components && r.data.components[0].components[0];
check('no country: a picker with every country', r.type === 4 && r.data.flags === 64 && menu.type === 3 && menu.options.length === COUNTRIES.length && menu.custom_id === 'tr:pick:9:55');
// English speaking country
r = await go(ix(['100'])); check('English: nothing to translate', r.type === 4 && /already in English/.test(r.data.content));
// Dutch
edits = []; r = await go(ix(['103']));
check('Dutch: deferred, only for you', r.type === 5 && r.data.flags === 64);
check('Dutch: the translation arrives as a panel', edits.length && JSON.stringify(edits[0]).includes('Hallo, wees aardig.') && (edits[0].flags & (1 << 15)) && !JSON.stringify(edits[0]).includes('tr:msg'));
// picking a country the first time
edits = []; sent.length = 0;
r = await go({ ...ix([]), data: { custom_id: 'tr:pick:9:55', values: [String(COUNTRIES.findIndex((c) => c[1] === 'België (Nederlands)'))] } });
check('pick: answer is quick (deferred update)', r.type === 6);
check('pick: country role and translate role given', sent.some(([m, u]) => m === 'PUT' && /members\/7\/roles\/101$/.test(u)) && sent.some(([m, u]) => m === 'PUT' && /members\/7\/roles\/200$/.test(u)));
check('pick: then the post is translated', edits.length && JSON.stringify(edits[0]).includes('Hallo'));
// right-click > Apps > Translate
edits = []; r = await go({ type: 2, guild_id: '1', token: 'tok', application_id: 'app', channel_id: '9', member: { user: { id: '7' }, roles: ['104'] }, data: { type: 3, name: 'Translate', target_id: '77', resolved: { messages: { 77: { id: '77', channel_id: '9', content: 'Hello everyone, new update is out!' } } } } });
check('right-click Translate works on any message', r.type === 5 && edits.length && JSON.stringify(edits[0]).includes('Hallo'));
console.log('ok', ok, 'failed', bad);
process.exit(bad ? 1 : 0);
