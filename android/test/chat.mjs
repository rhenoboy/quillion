// Tries the chat of the phone app on a PC: the real page (assets), the real connection (ChatLine.java) and the real chat
// server, all on this computer. Nothing here reaches the live server.
//   1. in chat/:  npx wrangler@4 dev --port 8796 --var CHAT_KEY:test-key --var TAG_TEST:1,2
//   2. JAVA=<folder of a JDK>/bin node android/test/chat.mjs          checks the connection by itself
//      JAVA=<folder of a JDK>/bin node android/test/chat.mjs serve    opens the app on http://127.0.0.1:8797/?bridge for a browser
//      GET /code?u=<discord id>&n=<name> gives a sign-in code
import http from 'node:http'; import { spawn, execFileSync } from 'node:child_process'; import { createInterface } from 'node:readline'; import { createHmac, randomBytes } from 'node:crypto'; import { readFileSync, existsSync, mkdtempSync } from 'node:fs'; import { tmpdir } from 'node:os'; import { join, extname, basename } from 'node:path'; import { fileURLToPath } from 'node:url';
const here = fileURLToPath(new URL('.', import.meta.url)), root = join(here, '..'), bin = process.env.JAVA ? process.env.JAVA + '/' : '', out = mkdtempSync(join(tmpdir(), 'qchat')), sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const code = (u, n) => { const b = Buffer.from(JSON.stringify({ k: 'chat', u, n, e: Math.floor(Date.now() / 1000) + 180, r: randomBytes(16).toString('base64url') })).toString('base64url'); return `${b}.${createHmac('sha256', 'test-key').update(b).digest('base64url')}`; };
execFileSync(bin + 'javac', ['-nowarn', '-Xlint:-options', '--release', '8', '-encoding', 'UTF-8', '-d', out, ...['ChatLine', 'ChatNews'].map((x) => join(root, `src/com/quillion/mobile/${x}.java`)), join(here, 'json/JSONObject.java'), join(here, 'json/JSONArray.java'), join(here, 'ChatLineTest.java')], { stdio: 'inherit' });

class Phone {
  constructor(base = 'http://127.0.0.1:8796') { this.heard = []; this.on = () => { }; this.p = spawn(bin + 'java', ['-Dfile.encoding=UTF-8', '-cp', out, 'com.quillion.mobile.ChatLineTest', base]); this.p.stderr.on('data', (d) => console.log('JAVA', String(d))); createInterface({ input: this.p.stdout }).on('line', (l) => { const i = l.indexOf(' '), x = i < 0 ? [l, ''] : [l.slice(0, i), l.slice(i + 1)]; this.heard.push(x); this.on(...x); }); this.nr = 0; }
  do(what, v = '') { this.p.stdin.write(`${what} ${v}\n`); }
  async got(what, f = () => true, ms = 6000) { for (let t = 0; t < ms; t += 20) { const x = this.heard.find((y) => y[0] === what && f(y[1])); if (x) return x[1] || true; await sleep(20); } return null; }
  async ask(op, v = {}) { const n = ++this.nr; this.do('say', JSON.stringify({ op, n, ...v })); return JSON.parse(await this.got('text', (t) => JSON.parse(t).re === n) || '{"error":"no answer"}'); }
  async signIn(u, n) { this.heard = []; this.do('in', code(u, n)); const s = JSON.parse(await this.got('in')).session; this.session = s; this.do('start', s); return this.got('open'); }
}

if (process.argv[2] === 'serve') {
  const phones = new Map(), type = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.woff2': 'font/woff2', '.webp': 'image/webp' };
  http.createServer(async (q, s) => {
    const u = new URL(q.url, 'http://x'), id = u.searchParams.get('id');
    if (u.pathname === '/code') { s.end(code(u.searchParams.get('u'), u.searchParams.get('n'))); return; }
    if (u.pathname === '/gif' && process.env.GIF) { s.writeHead(200, { 'Content-Type': 'image/gif' }); s.end(readFileSync(process.env.GIF)); return; } // a GIF to try as an own sticker
    if (u.pathname === '/hear') { s.writeHead(200, { 'Content-Type': 'text/event-stream', 'Cache-Control': 'no-store' }); const p = new Phone(); phones.set(id, p); p.on = (a, b) => s.write(`data: ${JSON.stringify([a, b])}\n\n`); s.write(': hi\n\n'); q.on('close', () => { p.p.kill(); phones.delete(id); }); return; }
    if (u.pathname === '/do') { let b = ''; for await (const c of q) b += c; const p = phones.get(id); if (p) { const [a, v] = JSON.parse(b); p.do(a, v); } s.end('ok'); return; }
    const f = join(root, 'assets', u.pathname.startsWith('/stickers/') ? 'stickers' : '', basename(u.pathname) || 'index.html'); if (!existsSync(f)) { s.writeHead(404); s.end(); return; } s.writeHead(200, { 'Content-Type': type[extname(f)] || 'application/octet-stream', 'Cache-Control': 'no-store' }); s.end(readFileSync(f));
  }).listen(8797, '127.0.0.1', () => console.log('http://127.0.0.1:8797/?bridge'));
} else {
  let bad = 0; const ok = (t, c, x = '') => { if (!c) bad++; console.log((c ? 'ok   ' : 'FAIL ') + t, c ? '' : JSON.stringify(x).slice(0, 400)); }, base = BigInt(Date.now()) * 100000n, A = String(base + 1n), B = String(base + 2n);
  const a = new Phone(), b = new Phone(); a.do('in', 'wrong.code" , "x'); ok('wrong code is refused', /wrong or too old/.test(await a.got('in')), a.heard);
  ok('two phones sign in', await a.signIn(A, 'Anna') && await b.signIn(B, 'Ben')); const me = (await b.ask('home')).me; await a.ask('add', { who: me.username }); ok('friends', (await b.ask('accept', { id: A })).ok);
  const cid = () => randomBytes(9).toString('base64url'), say = (t) => a.ask('send', { id: B, cid: cid(), text: t }), hears = (t) => b.got('text', (x) => { const m = JSON.parse(x); return m.ev === 'message' && m.m.text === t; });
  for (const [n, t] of [['short', 'hi'], ['emoji and accents', 'één 🎮 ключ'], ['126 bytes', 'x'.repeat(40)], ['long', 'é'.repeat(1990)]]) { const r = await say(t); ok('message arrives: ' + n, r.ok && await hears(t), r); }
  const pic = '/9j/' + 'A'.repeat(69000); ok('a big one goes up (over 65536 bytes)', (await a.ask('face', { data: pic })).ok); ok('and comes down', (await b.ask('picture', { id: A })).data === pic);
  // notifications: b has the app closed
  const shows = (f) => b.got('show', f), count = (w) => b.heard.filter((x) => x[0] === w).length; await b.ask('seen', { id: A, upto: (await b.ask('home')).friends[0].last.id }); a.heard = []; b.heard = []; b.do('away'); ok('app closed: offline for friends', await a.got('text', (x) => JSON.parse(x).state === 'off')); await sleep(300); ok('nothing new: no notification', count('show') === 0, b.heard);
  await say('are you there?'); ok('a message gives a notification with the name', await shows((x) => x === `${A} Anna|are you there?`), b.heard); await say('hello | 2'); ok('the next one joins it', await shows((x) => x.endsWith('|are you there?|hello | 2')), b.heard); await say(':q-gg:'); ok('a sticker is told by its name', await shows((x) => x.endsWith('|Sticker: gg')), b.heard);
  b.heard = []; b.do('stop'); await sleep(300); await say('while your phone slept'); b.do('start', b.session); ok('missed while the line was lost: still told', await shows((x) => x.includes('while your phone slept')), b.heard); await sleep(300); ok('and only once', count('show') === 1, b.heard);
  const b2 = new Phone(); await b2.signIn(B, 'Ben'); ok('PC on: online again', await a.got('text', (x) => JSON.parse(x).state === 'online')); const last = (await b2.ask('home')).friends[0].last.id; b.heard = []; await b2.ask('seen', { id: A, upto: last }); ok('read on the PC: the notification goes away', await b.got('hide'), b.heard); b2.p.kill(); await sleep(400);
  await say('one more'); await shows((x) => x.endsWith('|one more')); b.do('here'); ok('opening the app clears it', await b.got('hide', (x) => x === A)); b.heard = []; await say('app is open'); await sleep(300); ok('app open: no notification, the page gets it', count('show') === 0 && await hears('app is open'), b.heard); ok('the page never sees our own questions', !b.heard.some((x) => x[0] === 'text' && JSON.parse(x[1]).re > 900000000));
  a.do('start', 'nonsense'); ok('a wrong sign-in is told once, and stops', await a.got('out')); await sleep(2500); ok('it does not keep trying', a.heard.filter((x) => x[0] === 'out').length === 1);
  const c = new Phone(); await c.signIn(A, 'Anna'); c.heard = []; b.heard = []; c.do('stop'); ok('stop: offline for friends', await b.got('text', (x) => JSON.parse(x).state === 'off')); ok('and quiet here', !c.heard.length, c.heard);
  c.do('start', c.session); await c.got('open'); await c.ask('signout', { all: true }); c.do('say', '{"op":"home","n":99}'); ok('signed out somewhere else', await c.got('out'), c.heard.slice(-3));
  // a server that is gone, comes back, and one that is not a chat server
  const port = 8794; let mode = 'html', hits = 0; const fake = http.createServer((q, s) => { hits++; s.end('<html>'); }); fake.on('upgrade', (q, s) => { hits++; if (mode === 'bad') s.end('HTTP/1.1 101 Switching\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: wrong\r\n\r\n'); else s.destroy(); }); const d = new Phone('http://127.0.0.1:' + port); d.do('start', 'abc'); await sleep(1200); ok('no server: no noise', !d.heard.length, d.heard); await new Promise((r) => fake.listen(port, '127.0.0.1', r)); mode = 'bad'; await sleep(4500); ok('it tries again by itself', hits > 0); ok('a server that is not ours is not trusted', !d.heard.some((x) => x[0] === 'open'), d.heard);
  const live = new Phone('https://wrong.host.badssl.com'); live.do('start', 'abc'); await sleep(2500); ok('a certificate of someone else is refused', !live.heard.some((x) => x[0] === 'open'));
  for (const p of [a, b, c, d, live]) p.p.kill(); fake.close(); console.log(bad ? bad + ' FAILED' : 'ALL GOOD'); process.exit(bad ? 1 : 0);
}
