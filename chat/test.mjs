// Tests the chat server on this PC. First: npx wrangler@4 dev --port 8796 --var CHAT_KEY:test-key --var TAG_TEST:1,2   then: node test.mjs
// node test.mjs code <discord id> <name>   gives a sign-in code for trying the app against this local server
import http from 'node:http'; import { createHmac, randomBytes } from 'node:crypto';
const HOST = '127.0.0.1', PORT = 8796, KEY = 'test-key';
export const code = (u, n, more = {}, key = KEY) => { const b = Buffer.from(JSON.stringify({ k: 'chat', u, n, e: Math.floor(Date.now() / 1000) + 180, r: randomBytes(16).toString('base64url'), ...more })).toString('base64url'); return `${b}.${createHmac('sha256', key).update(b).digest('base64url')}`; };
if (process.argv[2] === 'code') { console.log(code(process.argv[3], process.argv[4])); process.exit(0); }
let bad = 0, n = 0; const ok = (t, c, x = '') => { n++; if (!c) { bad++; console.log('FAIL', t, JSON.stringify(x).slice(0, 300)); } };
const post = async (body, h = {}) => { const r = await fetch(`http://${HOST}:${PORT}/login`, { method: 'POST', headers: h, body: typeof body === 'string' ? body : JSON.stringify(body) }); return [r.status, await r.json()]; };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// a small websocket client that can send an Authorization header (the one in Node can not)
class Line {
  constructor() { this.ev = []; this.wait = new Map(); this.id = 0; this.buf = Buffer.alloc(0); this.open = false; }
  static join(session, h = {}, path = '/live') {
    const l = new Line();
    return new Promise((yes) => {
      const r = http.request({ host: HOST, port: PORT, path, headers: { Connection: 'Upgrade', Upgrade: 'websocket', 'Sec-WebSocket-Version': '13', 'Sec-WebSocket-Key': randomBytes(16).toString('base64'), ...(session ? { Authorization: 'Bearer ' + session } : {}), ...h } });
      r.on('upgrade', (_, s) => { l.s = s; l.open = true; s.on('data', (d) => l.data(d)); s.on('close', () => (l.open = false)); s.on('error', () => (l.open = false)); yes(l); }); r.on('response', (x) => { l.status = x.statusCode; x.resume(); yes(l); }); r.on('error', () => yes(l)); r.end();
    });
  }
  data(d) {
    this.buf = Buffer.concat([this.buf, d]);
    for (;;) {
      if (this.buf.length < 2) return; let len = this.buf[1] & 127, o = 2; if (len === 126) { if (this.buf.length < 4) return; len = this.buf.readUInt16BE(2); o = 4; } else if (len === 127) { if (this.buf.length < 10) return; len = Number(this.buf.readBigUInt64BE(2)); o = 10; }
      if (this.buf.length < o + len) return; const op = this.buf[0] & 15, t = this.buf.subarray(o, o + len).toString(); this.buf = this.buf.subarray(o + len);
      if (op === 8) { this.open = false; this.s.end(); return; } if (op !== 1) continue; if (t === 'pong') { this.pong = true; continue; } const m = JSON.parse(t); if (m.re && this.wait.has(m.re)) { this.wait.get(m.re)(m); this.wait.delete(m.re); } else this.ev.push(m);
    }
  }
  raw(t) { const b = Buffer.from(t), k = randomBytes(4), h = b.length < 126 ? Buffer.from([129, 128 | b.length]) : b.length < 65536 ? Buffer.from([129, 254, b.length >> 8, b.length & 255]) : Buffer.concat([Buffer.from([129, 255]), (() => { const x = Buffer.alloc(8); x.writeBigUInt64BE(BigInt(b.length)); return x; })()]); this.s.write(Buffer.concat([h, k, Buffer.from(b.map((x, i) => x ^ k[i % 4]))])); }
  ask(op, v = {}) { const id = ++this.id; return new Promise((r) => { this.wait.set(id, r); this.raw(JSON.stringify({ n: id, op, ...v })); setTimeout(() => r({ error: 'no answer' }), 4000); }); }
  got(ev, f = () => true) { return this.ev.find((x) => x.ev === ev && f(x)); }
  clear() { this.ev = []; }
}
// new people every run, so old data of an earlier run does not matter
const base = BigInt(Date.now()) * 100000n, A = String(base + 1n), B = String(base + 2n), E = String(base + 3n), tag = Date.now().toString(36), cid = () => randomBytes(9).toString('base64url');

// ---- signing in
let r = await post({ code: 'abc.def' }); ok('made-up code', r[0] === 401, r); r = await post('{'); ok('broken request', r[0] === 401, r); r = await post('null'); ok('empty request', r[0] === 401, r);
r = await post({ code: code(A, 'x', { e: 5 }) }); ok('old code', r[0] === 401, r); r = await post({ code: code(A, 'x', {}, 'other') }); ok('code with another key', r[0] === 401, r); r = await post({ code: code(A, 'x', { k: 'session' }) }); ok('another kind of code', r[0] === 401, r); r = await post({ code: code("1' OR 1=1", 'x') }); ok('odd id in a code', r[0] === 401, r);
const one = code(A, 'Anna ' + tag); r = await post({ code: one }, { Origin: 'https://evil.example' }); ok('a website is refused', r[0] === 403, r);
r = await post({ code: one }); ok('sign in', r[0] === 200 && r[1].session.length > 40, r); const sa = r[1].session; r = await post({ code: one }); ok('a code works once', r[0] === 401, r);
const sb = (await post({ code: code(B, 'Ben ' + tag) }))[1].session, se = (await post({ code: code(E, 'Eve ' + tag) }))[1].session;
let x = await Line.join(null); ok('no session, no line', x.status === 401 && !x.open); x = await Line.join('nonsense'); ok('wrong session, no line', x.status === 401); x = await Line.join(sa, { Origin: 'https://evil.example' }); ok('no line for a website', x.status === 403);
const a = await Line.join(sa), b = await Line.join(sb), e = await Line.join(se); ok('lines are open', a.open && b.open && e.open);
a.raw('ping'); await sleep(150); ok('ping', a.pong);
const ha = await a.ask('home'); ok('new account', ha.ok && ha.me.username.startsWith('anna') && ha.friends.length === 0 && ha.me.invite.length === 12, ha);
r = await a.ask('constructor'); ok('only known requests', r.error === 'Unknown request.', r); r = await a.ask('__proto__'); ok('only known requests 2', Boolean(r.error), r);

// ---- friends
r = await a.ask('send', { id: B, cid: cid(), text: 'hi' }); ok('no message to a stranger', Boolean(r.error), r); r = await a.ask('history', { id: B }); ok('no history with a stranger', Boolean(r.error), r); r = await a.ask('picture', { id: B }); ok('no picture of a stranger', Boolean(r.error), r);
const hb = await b.ask('home'); r = await a.ask('add', { who: 'nobody-here' }); ok('unknown name', /typos/.test(r.error), r); r = await a.ask('add', { who: ha.me.username }); ok('not yourself', r.error === 'That is you.', r);
r = await a.ask('add', { who: '@' + hb.me.username.toUpperCase() }); ok('ask by name', r.ok, r); await sleep(100); ok('the other one hears it', b.got('friends')); r = await a.ask('add', { who: hb.me.username }); ok('ask once', Boolean(r.error), r);
r = await a.ask('accept', { id: B }); ok('you can not say yes for them', Boolean(r.error), r); r = await a.ask('send', { id: B, cid: cid(), text: 'hi' }); ok('not before they say yes', Boolean(r.error), r);
r = (await b.ask('home')).asked; ok('question is in the list', r.length === 1 && r[0].id === A && r[0].bio === undefined, r); r = await b.ask('accept', { id: A }); ok('say yes', r.ok, r); r = await e.ask('accept', { id: A }); ok('someone else can not join', Boolean(r.error), r);

// ---- messages
a.clear(); b.clear(); const c1 = cid(); r = await a.ask('send', { id: B, cid: c1, text: '  hello <b>you</b>\r\n\r\n\r\n\r\n\r\nthere ‮ ' }); ok('send', r.ok && r.m.text.startsWith('hello <b>you</b>\n\n\nthere') && !r.m.text.includes('‮'), r); const m1 = r.m.id; await sleep(100);
ok('it arrives', b.got('message', (z) => z.with === A && z.m.id === m1), b.ev); ok('not twice on your own line', !a.got('message')); ok('others hear nothing', !e.got('message'));
r = await a.ask('send', { id: B, cid: c1, text: 'again' }); ok('same message is not doubled', r.m.id === m1, r); r = await b.ask('send', { id: A, cid: c1, text: 'my own' }); ok('same number from someone else is fine', r.ok && r.m.id !== m1, r); const m2 = r.m.id;
r = await b.ask('home'); ok('unread is counted', r.friends[0].unread === 1 && r.friends[0].last.id === m2, r.friends); r = await b.ask('seen', { id: A, upto: m1 }); await sleep(100); ok('seen', a.got('seen', (z) => z.upto === m1)); ok('nothing unread', (await b.ask('home')).friends[0].unread === 0);
r = await a.ask('send', { id: B, cid: cid(), text: '   ' }); ok('no empty message', Boolean(r.error), r); r = await a.ask('send', { id: B, cid: cid(), text: 'x'.repeat(2001) }); ok('not too long', Boolean(r.error), r); r = await e.ask('erase', { m: m1 }); ok('not the message of others', Boolean(r.error), r); r = await b.ask('erase', { m: m1 }); ok('not even from a friend', Boolean(r.error), r);
r = await b.ask('report', { id: A, m: m1, reason: 'test' }); ok('report', r.ok, r); r = await e.ask('report', { id: A, m: m1 }); ok('report only what you got', Boolean(r.error), r);
r = await a.ask('erase', { m: m1 }); await sleep(100); ok('delete your own', r.ok && b.got('erased', (z) => z.m === m1), b.ev); r = await b.ask('history', { id: A }); ok('it is really gone', r.list[0].gone && r.list[0].text === '' && r.list.length === 2, r); r = await b.ask('history', { id: A, after: m1 }); ok('only what you missed', r.list.length === 1 && r.list[0].id === m2, r);

// ---- profile and presence
r = await a.ask('profile', { v: { name: 'Anna‮\n  X', username: hb.me.username } }); ok('username is taken', Boolean(r.error), r); r = await a.ask('profile', { v: { username: 'a b' } }); ok('odd username', Boolean(r.error), r); r = await a.ask('profile', { v: { name: '  Anna‮\n X', bio: 'y'.repeat(500), color: 'red', banner: 'Evil', id: E, invite: 'mine' } }); ok('profile is cleaned', r.me.name === 'Anna X' && r.me.bio.length === 190 && r.me.color === '#6CB6FF' && r.me.banner === 'Line' && r.me.id === A, r);
r = await a.ask('face', { data: 'PHN2Zz4=' }); ok('only real pictures', Boolean(r.error), r); r = await a.ask('face', { data: '/9j/' + 'A'.repeat(60000) }); ok('picture', r.ok, r); r = await b.ask('picture', { id: A }); ok('a friend sees it', r.data.length === 60004, r.error); r = await e.ask('picture', { id: A }); ok('a stranger does not', Boolean(r.error), r);
b.clear(); await a.ask('presence', { state: 'busy', doing: 'Fortnite' }); await sleep(100); ok('presence', b.got('presence', (z) => z.state === 'busy' && z.doing === 'Fortnite'), b.ev); b.clear(); await a.ask('presence', { state: 'away' }); await sleep(100); ok('only the state: the game stays', b.got('presence', (z) => z.state === 'away' && z.doing === 'Fortnite'), b.ev); b.clear(); await a.ask('presence', { state: 'invisible', doing: 'secret' }); await sleep(100); ok('invisible looks offline', b.got('presence', (z) => z.state === 'off' && z.doing === ''), b.ev); r = await b.ask('home'); ok('also in the list', r.friends[0].state === 'off' && !JSON.stringify(r).includes('secret'), r.friends); b.clear(); await a.ask('typing', { id: B }); await sleep(100); ok('invisible does not show typing', !b.got('typing'));
await a.ask('presence', { state: 'online' }); b.clear(); const a2 = await Line.join(sa); await sleep(100); a2.s.destroy(); await sleep(400); ok('closing one of two windows is not offline', !b.got('presence', (z) => z.state === 'off'), b.ev); a.s.end(); a.s.destroy(); await sleep(600); ok('offline after the last one', b.got('presence', (z) => z.state === 'off'), b.ev);
const a3 = await Line.join(sa); await sleep(100); ok('online again', b.got('presence', (z) => z.state === 'online'), b.ev);

// ---- own stickers
{ const jpg = '/9j/' + 'A'.repeat(200000); r = await e.ask('sticker-add', { data: jpg, count: 12, ms: 60 }); const id = r.id; ok('own sticker', r.ok && /^[\w-]{16}$/.test(id), r); for (const [n, v] of [['a gif', { data: 'R0lGODlh', count: 1, ms: 60 }], ['html', { data: '/9j/<b>', count: 1, ms: 60 }], ['too many pictures', { data: jpg, count: 99, ms: 60 }], ['odd time', { data: jpg, count: 2, ms: 1.5 }], ['too big', { data: '/9j/' + 'A'.repeat(700500), count: 1, ms: 60 }]]) { r = await e.ask('sticker-add', v); ok('refused: ' + n, Boolean(r.error), r); }
  r = await b.ask('sticker', { id }); ok('not for strangers', Boolean(r.error), r); await e.ask('add', { who: hb.me.username }); await b.ask('accept', { id: E }); r = await b.ask('sticker', { id }); ok('a friend sees it', r.data === jpg && r.n === 12 && r.ms === 60, r.error);
  r = await b.ask('send', { id: E, cid: cid(), text: `:c-${id}:` }); ok('only send your own', Boolean(r.error), r); b.clear(); r = await e.ask('send', { id: B, cid: cid(), text: `:c-${id}:` }); await sleep(100); ok('send it', r.ok && b.got('message', (z) => z.m.text === `:c-${id}:`), r); const mid = r.m.id; r = await b.ask('sticker-del', { id }); ok('not yours to remove', (await b.ask('sticker', { id })).ok);
  await b.ask('report', { id: E, m: mid, reason: 'test' }); r = await e.ask('sticker-del', { id }); ok('remove it', r.ok && !(await e.ask('stickers')).list.length && Boolean((await b.ask('sticker', { id })).error), r); await b.ask('block', { id: E }); await b.ask('unblock', { id: E }); }

// ---- a phone in the background rests: it hears messages, but nobody sees it as online
b.clear(); await a3.ask('rest', { on: true }); await sleep(100); ok('resting looks offline', b.got('presence', (z) => z.id === A && z.state === 'off') && (await b.ask('home')).friends[0].state === 'off', b.ev); a3.clear(); r = await b.ask('send', { id: A, cid: cid(), text: 'psst' }); await sleep(100); ok('it still hears messages', a3.got('message', (z) => z.m.text === 'psst'));
b.clear(); const ar = await Line.join(sa, {}, '/live?rest=1'); await sleep(150); ok('a resting line comes in silently', ar.open && !b.got('presence'), b.ev); const a6 = await Line.join(sa); await sleep(150); ok('the PC makes you online', b.got('presence', (z) => z.state === 'online'), b.ev); b.clear(); ar.s.destroy(); await sleep(500); ok('a resting line leaves silently', !b.got('presence'), b.ev); a6.s.destroy(); await sleep(500); ok('PC off, phone rests: offline', b.got('presence', (z) => z.state === 'off'), b.ev);
await a3.ask('presence', { state: 'invisible' }); b.clear(); const a7 = await Line.join(sa); await sleep(150); ok('invisible stays invisible for a new line', !b.got('presence', (z) => z.state !== 'off'), b.ev); a7.s.destroy(); await sleep(300); await a3.ask('presence', { state: 'online' }); b.clear(); await a3.ask('rest', { on: false }); await sleep(100); ok('back on the screen: online', b.got('presence', (z) => z.state === 'online'), b.ev);

// ---- the look, and an own code for who wears the server tag (TAG_TEST: ids that end with 1 or 2 wear it)
r = await e.ask('profile', { v: { look: 'crown.chrome.snow.corners.birds.0a0a0c' } }); ok('no tag, no look', r.ok && r.me.look === '', r); r = await b.ask('profile', { v: { look: 'crown.chrome.snow.corners.birds.0a0a0c' } }); ok('look is saved', r.me.look === 'crown.chrome.snow.corners.birds.0a0a0c', r); r = await b.ask('profile', { v: { look: '<b>.x.y.z.q.1' } }); ok('odd look is ignored', r.me.look.startsWith('crown'), r); r = await a3.ask('home'); ok('a friend sees the look', r.friends[0].look.startsWith('crown'), r.friends);
const mine = 'own' + tag.slice(-6); r = await e.ask('own', { code: mine }); ok('no tag, no own code', /QLN/.test(r.error), r); r = await a3.ask('own', { code: 'a b' }); ok('odd own code', Boolean(r.error), r); r = await a3.ask('own', { code: 'Quillion-team' }); ok('not a code that looks like the team', /pretend/.test(r.error), r); r = await a3.ask('own', { code: hb.me.username }); ok('not the name of someone else', Boolean(r.error), r);
r = await a3.ask('own', { code: mine.toUpperCase() }); ok('own code with the tag', r.own === mine, r); r = await e.ask('add', { who: mine }); ok('it works to add them', r.ok, r); r = await a3.ask('home'); ok('they get the question', r.asked.some((z) => z.id === E) && r.me.own === mine, r.asked); await a3.ask('remove', { id: E }); r = await a3.ask('own', { code: '' }); r = await e.ask('add', { who: mine }); ok('gone is gone', Boolean(r.error), r);
// ---- limits, blocking, signing out, deleting
let stop = 0; for (let i = 0; i < 16; i++) if ((await a3.ask('send', { id: B, cid: cid(), text: 's' + i })).error) stop++; ok('spam is stopped', stop >= 4, stop); r = await a3.ask('profile', { v: { bio: 'z'.repeat(95000) } }); ok('too big is refused', /too big/.test(r.error) || r.error === 'no answer', r);
r = await b.ask('block', { id: A }); ok('block', r.ok, r); r = await a3.ask('send', { id: B, cid: cid(), text: 'hey' }); ok('blocked: no message', Boolean(r.error), r); r = await a3.ask('add', { who: hb.me.username }); ok('blocked: you can not find them', /typos/.test(r.error), r); r = await a3.ask('add', { who: hb.me.invite }); ok('blocked: not with the code either', /typos/.test(r.error), r); r = await a3.ask('picture', { id: B }); ok('blocked: no picture', Boolean(r.error), r);
r = await b.ask('home'); ok('blocked list', r.blocked.length === 1 && r.friends.length === 0, r); await b.ask('unblock', { id: A }); r = await a3.ask('add', { who: hb.me.invite }); ok('add with a code', r.ok, r); r = await b.ask('invite'); ok('new code', r.invite !== hb.me.invite); r = await e.ask('add', { who: hb.me.invite }); ok('old code is dead', Boolean(r.error), r);
const sa2 = (await post({ code: code(A, 'Anna') }))[1].session, a4 = await Line.join(sa2); r = await a4.ask('signout', { all: true }); ok('sign out everywhere', r.ok, r); await sleep(150); ok('the other window hears it', a3.got('out')); await a3.ask('home'); await sleep(150); ok('and is closed', !a3.open); x = await Line.join(sa); ok('old session is dead', x.status === 401);
const sa3 = (await post({ code: code(A, 'Anna') }))[1].session, a5 = await Line.join(sa3); r = await a5.ask('everything'); ok('get all your data', r.profile.id === A && r.messages.length > 5, r.error); r = await a5.ask('forget'); ok('delete asks first', Boolean(r.error), r); r = await a5.ask('forget', { sure: true }); ok('delete account', r.ok, r); x = await Line.join(sa3); ok('account is gone', x.status === 401); r = await b.ask('home'); ok('nothing left with the friend', r.friends.length === 0 && r.asked.length === 0, r);
console.log(bad ? `${bad} of ${n} FAILED` : `ALL GOOD, ${n} checks`); process.exit(bad ? 1 : 0);
