// node chat/names.test.mjs - nobody can take over the invite code of someone else. Runs the real server code with the
// SQLite of Node (22.5 or newer), so it needs no Cloudflare and reaches nothing.
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from 'node:fs'; import { DatabaseSync } from 'node:sqlite'; import { tmpdir } from 'node:os'; import { join } from 'node:path'; import { pathToFileURL } from 'node:url';
let bad = 0; const ok = (n, c, x = '') => { if (!c) bad++; console.log((c ? 'ok   ' : 'FAIL ') + n, c ? '' : JSON.stringify(x)); };
const dir = mkdtempSync(join(tmpdir(), 'chat')), src = readFileSync(new URL('./src/index.js', import.meta.url), 'utf8').replace("import { DurableObject } from 'cloudflare:workers';", 'class DurableObject { constructor(ctx, env) { this.ctx = ctx; this.env = env; } }');
globalThis.WebSocketRequestResponsePair ??= class {};
writeFileSync(join(dir, 'hub.mjs'), src); const { Hub } = await import(pathToFileURL(join(dir, 'hub.mjs')));
const db = new DatabaseSync(':memory:'), sql = { exec(q, ...v) { if (!v.length && /;\s*\S/.test(q)) { db.exec(q); return { toArray: () => [] }; } const list = db.prepare(q).all(...v); return { toArray: () => list }; } };
const hub = new Hub({ storage: { sql }, setWebSocketAutoResponse() {}, getWebSockets: () => [] }, { TAG_TEST: '1' });
let nr = 0; const join2 = (u, n) => hub.login({ u, n, r: 'r' + ++nr, e: Date.now() / 1000 + 60 }), ask = async (me, op, v = {}) => { const out = []; const [s] = hub.all('SELECT hash FROM sessions WHERE user_id = ?', me); await hub.webSocketMessage({ deserializeAttachment: () => ({ u: me, hash: s.hash }), send: (t) => out.push(JSON.parse(t)), close() {} }, JSON.stringify({ n: 1, op, ...v })); return out.find((x) => x.re === 1); };
const A = '100000000000000001', B = '100000000000000002', C = '100000000000000003';
await join2(A, 'Anna'); await join2(B, 'Ben');
let r = await ask(A, 'own', { code: 'silent' }); ok('Anna has her own code', r.own === 'silent', r);
await join2(C, 'Silent'); const c = hub.one('SELECT username FROM users WHERE id = ?', C); ok('someone new called Silent gets another username', c.username !== 'silent', c);
const invite = hub.one('SELECT invite FROM users WHERE id = ?', A).invite;
r = await ask(C, 'profile', { v: { username: invite } }); ok('the invite code of Anna can not be a username', Boolean(r.error), r);
r = await ask(C, 'profile', { v: { username: 'silent' } }); ok('and her own code can not either', Boolean(r.error), r);
r = await ask(C, 'profile', { v: { username: 'fresh_name' } }); ok('a free username works', r.ok, r);
for (const who of ['silent', invite]) { r = await ask(B, 'add', { who }); ok(`"${who === invite ? 'the invite code' : who}" still leads to Anna`, r.ok && hub.link(A, B) && !hub.link(B, C), r); await ask(B, 'remove', { id: A }); }
db.close(); rmSync(dir, { recursive: true, force: true }); console.log(bad ? bad + ' FAILED' : 'ALL GOOD'); process.exit(bad ? 1 : 0);
