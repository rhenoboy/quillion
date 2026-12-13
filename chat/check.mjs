// After a deploy: signs our own bot in as a pretend person (it wears no server tag) on the live chat, reads their empty page and deletes the account again.
import { createHmac, randomBytes } from 'node:crypto';
const host = process.argv[2], key = createHmac('sha256', process.env.DISCORD_TOKEN.trim()).update('quillion chat v1').digest('base64url');
const body = Buffer.from(JSON.stringify({ k: 'chat', u: '1580275119291506730', n: 'check', e: Math.floor(Date.now() / 1000) + 60, r: randomBytes(16).toString('base64url') })).toString('base64url');
const code = `${body}.${createHmac('sha256', key).update(body).digest('base64url')}`; let d = {};
for (let i = 0; i < 6 && !d.session; i++) { if (i) await new Promise((r) => setTimeout(r, 4000)); d = await (await fetch(`https://${host}/login`, { method: 'POST', body: JSON.stringify({ code }) })).json().catch(() => ({})); }
if (!d.session) { console.log(`::error title=Chat::Signing in does not work: ${d.error}`); process.exit(1); }
let tag = ''; const ws = new WebSocket(`wss://${host}/live`, { headers: { Authorization: 'Bearer ' + d.session } }), ask = (n, op, v) => ws.send(JSON.stringify({ n, op, ...v }));
const ok = await new Promise((done) => { setTimeout(() => done('no answer'), 15000); ws.onerror = () => done('no connection'); ws.onopen = () => ask(1, 'home'); ws.onmessage = (e) => { const m = JSON.parse(e.data); if (m.re === 1) { if (!m.me) done('no page'); ask(3, 'own', { code: 'checkcode' }); } if (m.re === 3) { tag = m.error || ''; ask(2, 'forget', { sure: true }); } if (m.re === 2) done(!m.ok ? m.error : /QLN/.test(tag) ? '' : 'the bot did not answer about the server tag: ' + tag); }; });
console.log(ok ? `::error title=Chat::${ok}` : '::notice title=Chat::The live chat works: sign in, read, server tag, delete.'); process.exit(ok ? 1 : 0);
