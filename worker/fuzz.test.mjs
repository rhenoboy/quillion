// odd, broken and hostile clicks, forms and messages: the bot always gives an answer and never pings everyone. Run all tests with: node worker/test.mjs
import { generateKeyPairSync, sign } from 'node:crypto';
import worker, { helpOne, ticketPdf, embedOf } from './w.mjs';
const { publicKey, privateKey } = generateKeyPairSync('ed25519'), pub = publicKey.export({ type: 'spki', format: 'der' }).subarray(-32).toString('hex');
let mode = 'ok'; const sent = [], OWNER = '222222222222222222', chan = { id: '333333333333333333', guild_id: '1', type: 0, name: 'help-kid', topic: `❓ Help ticket · uid:${OWNER}` };
globalThis.fetch = async (u, o = {}) => {
  const p = String(u), m = o.method || 'GET', J = (d, s = 200) => new Response(s === 204 ? null : JSON.stringify(d), { status: s });
  if (m !== 'GET' && typeof o.body === 'string') sent.push(o.body);
  if (p.includes('raw.githubusercontent')) return J({ guild: '1', channels: { staff: '5', tickets: '6' } });
  if (p.includes('api.github.com')) return mode === 'down' ? J({}, 500) : J(p.endsWith('/latest') ? { tag_name: 'v1.0.0', assets: [] } : []);
  if (mode === 'down') return J({ message: 'x' }, 500);
  if (/\/messages(\?|$)/.test(p) && m === 'GET') return J([]); if (/channels\/333333333333333333$/.test(p)) return J(chan); if (/\/guilds\/1(\?|$)/.test(p)) return J({ id: '1', owner_id: '9', roles: [], verification_level: 2 });
  if (/\/(channels|roles|members|emojis)(\?|$)/.test(p)) return J([]); return J({ id: '77' }, m === 'DELETE' || m === 'PUT' ? 204 : 200); };
const env = { DISCORD_TOKEN: 't', DISCORD_PUBLIC_KEY: pub, REPO: 'a/b', AI: { run: async () => ({ response: mode === 'down' ? 'nonsense' : { answer: 'hi @everyone', call_team: false } }) } };
const ask = async (body) => { const raw = typeof body === 'string' ? body : JSON.stringify(body), ts = '1', waits = [], sig = sign(null, Buffer.from(ts + raw), privateKey).toString('hex');
  const r = await worker.fetch(new Request('https://bot.example/', { method: 'POST', body: raw, headers: { 'X-Signature-Ed25519': sig, 'X-Signature-Timestamp': ts } }), env, { waitUntil: (p) => waits.push(p) }); const d = await r.json(); await Promise.all(waits); return d; };
let ok = 0, bad = 0; const check = (n, v, x = '') => { if (v) ok++; else { bad++; console.log('FAIL', n, x); } };
const user = { id: OWNER, username: 'kid' }, ids = ['tk:open:help', 'tk:open:plugin', 'tk:open:nope', 'tk:form:help', 'tk:close', 'tk:closeyes', 'tk:cancel', 'tk:ask', 'tk:askq', 'tk:human', 'tk:', 'pl:ok', 'pl:no', 'pl:why', 'pl:meh', 'pl:strike', 'pl:x', 'ap:open', 'ap:do:ban:1', 'ap:pick:mute', 'ap:giveaway-act', 'ap:announce-form', 'ap:partner-rm', 'dl:welcome', 'dl:x', 'rl:pc', 'rl:nope', 'tr:msg', 'tr:pick:1:2', 'zz', ''];
const form = [{ type: 1, components: [{ custom_id: 'subject', value: '@everyone <@&1> **x**' }, { custom_id: 'text', value: 'a'.repeat(1500) }, { custom_id: 'q', value: '@here\n'.repeat(160) }, { custom_id: 'why', value: 'no @everyone' }] }];
for (const m of ['ok', 'down']) for (const perms of ['0', '8']) for (const type of [3, 5]) for (const custom_id of ids) { mode = m; sent.length = 0; const n = `${m} ${perms} ${type} ${custom_id}`;
  try { const d = await ask({ type, id: '1', application_id: '9', token: 'tok', guild_id: '1', channel_id: chan.id, channel: { id: chan.id }, message: { id: '4', channel_id: chan.id, content: 'hello', components: [], flags: 0, author: { id: '9', bot: true } }, data: { custom_id, values: ['0'], components: form }, member: { user, permissions: perms, roles: [] } });
    check(n, d && Number.isInteger(d.type), JSON.stringify(d));
    const all = [...sent.map((x) => { try { return JSON.parse(x); } catch { return {}; } }), d.data || {}];
    for (const b of all) if (/@(everyone|here)\b/.test(JSON.stringify(b.components || '') + (b.content || '') + JSON.stringify(b.embeds || ''))) check(`${n}: pings nobody`, b.allowed_mentions && !(b.allowed_mentions.parse || []).includes('everyone') || b.flags & 64, JSON.stringify(b).slice(0, 300));
  } catch (e) { check(n, false, `${e.message} ${(e.stack || '').split('\n')[1]}`); } }
mode = 'ok'; for (const x of ['{"type":1}', { type: 2, data: { name: 'nope' } }, { type: 2, guild_id: '1', data: { name: 'download' }, member: { user, roles: [], permissions: '0' } }]) { try { check('command', Number.isInteger((await ask(x)).type)); } catch (e) { check('command', false, e.message); } }
// strange messages in a ticket and in its transcript
const odd = [{ id: '1', author: { id: 'b', bot: true }, timestamp: new Date().toISOString(), flags: 1 << 15 }, { id: '2', author: { id: OWNER, username: 'ü😀(\\)' }, content: null, timestamp: new Date().toISOString(), attachments: [{ filename: 'a(b).png', url: 'https://x' }] }, { id: '3', author: { id: OWNER, username: 'k' }, content: '\\('.repeat(900) + '漢字', timestamp: new Date().toISOString() }];
try { const pdf = Buffer.from(ticketPdf(chan, odd, OWNER, user)).toString('latin1'); check('transcript with odd text', pdf.startsWith('%PDF') && pdf.includes('%%EOF')); } catch (e) { check('transcript with odd text', false, e.message); }
check('a message without anything', embedOf({ flags: 1 << 15 }) === null);
try { await helpOne(env, { guild: '1', channels: {} }, chan); check('an empty ticket', true); } catch (e) { check('an empty ticket', false, e.message); }
console.log('ok', ok, 'failed', bad); process.exit(bad ? 1 : 0);
