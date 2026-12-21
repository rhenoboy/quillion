// Quillion chat - friends and private messages for the Quillion app (a Cloudflare Worker with one Durable Object).
//
// How it stays safe:
// - You sign in with a code that only our Discord bot gives out. There are no passwords, so none can leak.
// - This server does not have the bot token. It only has a key that can check those codes (CHAT_KEY).
// - A session is a random key. Only its hash is stored, so a copy of the database cannot be used to sign in.
// - Every single request is checked here. The app is never trusted: anyone can change it.
// - Only friends can write to each other. Blocking goes above everything.
// - A sticker of your own is made again on your own device, as one JPEG. Only friends can see it, and it can be reported.
// What is stored: your profile, your own stickers, your friends and your messages. No IP addresses, no list of what you do on your PC.
// Who is online only lives in the open connections, never in the database.
import { DurableObject } from 'cloudflare:workers';

const DAY = 86400000, SESSION = 30 * DAY, MAX_TEXT = 2000, MAX_FRIENDS = 200, PAGE = 50, MAX_STICKERS = 20, STICKER = 700000; // letters of base64, about 500 KB
const answer = (o, status = 200) => new Response(JSON.stringify(o), { status, headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' } });
const b64 = (u) => btoa(String.fromCharCode(...new Uint8Array(u))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
const unb64 = (t) => Uint8Array.from(atob(t.replace(/-/g, '+').replace(/_/g, '/')), (c) => c.charCodeAt(0));
const enc = new TextEncoder(), sha = async (t) => b64(await crypto.subtle.digest('SHA-256', enc.encode(t)));

/** The code from the bot: { k: 'chat', u: Discord id, n: Discord name, e: end in seconds, r: random }, signed with CHAT_KEY. */
async function readCode(env, code) {
  try {
    const [body, sig] = String(code || '').trim().split('.');
    const key = await crypto.subtle.importKey('raw', enc.encode(env.CHAT_KEY), { name: 'HMAC', hash: 'SHA-256' }, false, ['verify']);
    if (!body || !sig || !(await crypto.subtle.verify('HMAC', key, unb64(sig), enc.encode(body)))) return null;
    const t = JSON.parse(new TextDecoder().decode(unb64(body)));
    return t.k === 'chat' && t.e > Date.now() / 1000 && /^\d{15,22}$/.test(t.u) && /^[\w-]{16,40}$/.test(t.r) ? t : null;
  } catch { return null; }
}

export default {
  async fetch(request, env) {
    const path = new URL(request.url).pathname;
    // only the app uses this, never a website: browsers always send an Origin
    if (request.headers.get('Origin')) return answer({ error: 'No.' }, 403);
    if (!env.CHAT_KEY) return answer({ error: 'The chat is not set up yet.' }, 503);
    const hub = env.HUB.get(env.HUB.idFromName('hub'));
    if (path === '/login' && request.method === 'POST') {
      let q = {};
      try { const raw = await request.text(); if (raw.length < 3000) q = JSON.parse(raw) || {}; } catch { /* refused below */ }
      const t = await readCode(env, q.code);
      return t ? answer(...await hub.login(t)) : answer({ error: 'This code is wrong or too old. Get a new one in Discord.' }, 401);
    }
    if (path === '/live' && request.headers.get('Upgrade') === 'websocket') return hub.fetch(request);
    return answer({ error: 'Not found.' }, 404);
  },
};

class Say extends Error {} // a message meant for the person
const need = (ok, text) => { if (!ok) throw new Say(text); };
const line = (x, n) => String(x ?? '').replace(/[\u0000-\u001f\u007f​-‏‪-‮⁠-⁩]/g, ' ').replace(/\s+/g, ' ').trim().slice(0, n);
const isId = (x) => /^\d{15,22}$/.test(x);

export class Hub extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    this.sql = ctx.storage.sql; this.hits = new Map();
    this.sql.exec(`
      CREATE TABLE IF NOT EXISTS users (id TEXT PRIMARY KEY, username TEXT NOT NULL UNIQUE, name TEXT NOT NULL, status TEXT NOT NULL DEFAULT '', bio TEXT NOT NULL DEFAULT '', plays TEXT NOT NULL DEFAULT '', color TEXT NOT NULL DEFAULT '#6CB6FF', banner TEXT NOT NULL DEFAULT 'Line', face INTEGER NOT NULL DEFAULT 0, invite TEXT NOT NULL UNIQUE, created INTEGER NOT NULL);
      CREATE TABLE IF NOT EXISTS pictures (user_id TEXT PRIMARY KEY, data TEXT NOT NULL);
      CREATE TABLE IF NOT EXISTS sessions (hash TEXT PRIMARY KEY, user_id TEXT NOT NULL, ends INTEGER NOT NULL);
      CREATE TABLE IF NOT EXISTS used_codes (r TEXT PRIMARY KEY, ends INTEGER NOT NULL);
      CREATE TABLE IF NOT EXISTS friends (a TEXT NOT NULL, b TEXT NOT NULL, state TEXT NOT NULL, by TEXT NOT NULL, since INTEGER NOT NULL, PRIMARY KEY (a, b));
      CREATE INDEX IF NOT EXISTS friends_b ON friends (b);
      CREATE TABLE IF NOT EXISTS blocks (user_id TEXT NOT NULL, blocked TEXT NOT NULL, PRIMARY KEY (user_id, blocked));
      CREATE TABLE IF NOT EXISTS messages (id INTEGER PRIMARY KEY AUTOINCREMENT, a TEXT NOT NULL, b TEXT NOT NULL, author TEXT NOT NULL, cid TEXT NOT NULL, text TEXT NOT NULL, at INTEGER NOT NULL, gone INTEGER NOT NULL DEFAULT 0, UNIQUE (author, cid));
      CREATE INDEX IF NOT EXISTS messages_pair ON messages (a, b, id);
      CREATE TABLE IF NOT EXISTS seen (user_id TEXT NOT NULL, friend TEXT NOT NULL, upto INTEGER NOT NULL, PRIMARY KEY (user_id, friend));
      CREATE TABLE IF NOT EXISTS reports (id INTEGER PRIMARY KEY AUTOINCREMENT, by TEXT NOT NULL, about TEXT NOT NULL, message_id INTEGER, text TEXT NOT NULL, reason TEXT NOT NULL, at INTEGER NOT NULL);
    `);
    // own stickers: one JPEG with all pictures next to each other, and below them what is see-through. n = how many, ms = how long one stays
    this.sql.exec('CREATE TABLE IF NOT EXISTS stickers (id TEXT PRIMARY KEY, user_id TEXT NOT NULL, n INTEGER NOT NULL, ms INTEGER NOT NULL, data TEXT NOT NULL, created INTEGER NOT NULL, gone INTEGER NOT NULL DEFAULT 0); CREATE INDEX IF NOT EXISTS stickers_user ON stickers (user_id);');
    // later additions to a table that already exists
    const has = new Set(this.sql.exec("SELECT name FROM pragma_table_info('users')").toArray().map((x) => x.name));
    if (!has.has('look')) this.sql.exec("ALTER TABLE users ADD COLUMN look TEXT NOT NULL DEFAULT ''");
    if (!has.has('own')) this.sql.exec("ALTER TABLE users ADD COLUMN own TEXT NOT NULL DEFAULT ''"); // an invite code they chose themselves
    this.sql.exec("CREATE UNIQUE INDEX IF NOT EXISTS users_own ON users (own) WHERE own <> ''");
    this.tags = new Map();
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair('ping', 'pong')); // keeps the line open without waking us up
  }
  one(q, ...v) { return this.sql.exec(q, ...v).toArray()[0] || null; }
  all(q, ...v) { return this.sql.exec(q, ...v).toArray(); }
  /** At most `max` times per `ms`. Lives in memory only. */
  calm(who, what, max, ms) {
    const k = `${who} ${what}`, now = Date.now(), list = (this.hits.get(k) || []).filter((t) => t > now - ms);
    need(list.length < max, 'That goes a bit fast. Wait a moment.');
    list.push(now); if (this.hits.size > 5000) this.hits.clear(); this.hits.set(k, list);
  }

  /** Does this person wear our server tag in Discord right now? Only the bot can see that, so it is asked there (10 minutes remembered). */
  async wearsTag(uid) {
    const known = this.tags.get(uid); if (known && known.at > Date.now() - 600000) return known.yes;
    let yes = false;
    if (this.env.TAG_TEST) yes = this.env.TAG_TEST.split(',').some((x) => uid.endsWith(x)); // only set by test.mjs
    else if (this.env.BOT) {
      const body = JSON.stringify({ u: uid, e: Math.floor(Date.now() / 1000) + 60 }), key = await crypto.subtle.importKey('raw', enc.encode(this.env.CHAT_KEY), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
      const r = await this.env.BOT.fetch('https://bot/chat/tag', { method: 'POST', headers: { 'X-Sign': b64(await crypto.subtle.sign('HMAC', key, enc.encode('tag ' + body))) }, body });
      if (!r.ok) throw new Say('Discord does not answer right now. Try it again later.'); yes = (await r.json()).tag === true;
    }
    if (this.tags.size > 2000) this.tags.clear(); this.tags.set(uid, { yes, at: Date.now() }); return yes;
  }

  // ------------------------------------------------------------ signing in
  async login(t) {
    const now = Date.now(), session = b64(crypto.getRandomValues(new Uint8Array(32))), hash = await sha(session);
    this.sql.exec('DELETE FROM used_codes WHERE ends < ?', now); this.sql.exec('DELETE FROM sessions WHERE ends < ?', now);
    if (this.one('SELECT r FROM used_codes WHERE r = ?', t.r)) return [{ error: 'This code was already used. Get a new one in Discord.' }, 401];
    this.sql.exec('INSERT INTO used_codes VALUES (?, ?)', t.r, t.e * 1000 + 60000);
    if (!this.one('SELECT id FROM users WHERE id = ?', t.u)) {
      const base = (String(t.n || '').toLowerCase().replace(/[^a-z0-9_.]/g, '').slice(0, 16) || 'player').padEnd(2, '_'); let name = base;
      for (let i = 2; this.one('SELECT id FROM users WHERE username = ? OR own = ? OR invite = ?', name, name, name); i++) name = base + i;
      this.sql.exec('INSERT INTO users (id, username, name, invite, created) VALUES (?, ?, ?, ?, ?)', t.u, name, line(t.n, 24) || name, this.newInvite(), now);
    }
    this.sql.exec('INSERT INTO sessions VALUES (?, ?, ?)', hash, t.u, now + SESSION);
    // the five newest sign-ins stay, older ones end
    for (const x of this.all('SELECT hash FROM sessions WHERE user_id = ? ORDER BY ends DESC, rowid DESC', t.u).slice(5)) this.sql.exec('DELETE FROM sessions WHERE hash = ?', x.hash);
    return [{ session }, 200];
  }
  newInvite() { const abc = 'abcdefghjkmnpqrstuvwxyz23456789'; return [...crypto.getRandomValues(new Uint8Array(12))].map((x) => abc[x % abc.length]).join(''); }

  async fetch(request) {
    const hash = await sha((request.headers.get('Authorization') || '').replace(/^Bearer /, '')), s = this.one('SELECT user_id, ends FROM sessions WHERE hash = ?', hash);
    if (!s || s.ends < Date.now()) return answer({ error: 'Sign in again.', login: true }, 401);
    const me = s.user_id, was = this.state(me), mine = this.ctx.getWebSockets(me), rest = new URL(request.url).searchParams.get('rest') === '1', other = mine.map((w) => w.deserializeAttachment()).find(Boolean);
    if (mine.length >= 6) mine[0].close(4000, 'Too many windows');
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server, [me]);
    server.serializeAttachment({ u: me, hash, state: other ? other.state : 'online', doing: was.doing, rest });
    if (!was.open && !rest) this.tellFriends(me);
    return new Response(null, { status: 101, webSocket: client });
  }

  // ------------------------------------------------------------ who is online
  state(uid, not) {
    const w = this.ctx.getWebSockets(uid).find((x) => x !== not && x.readyState === 1 && !(x.deserializeAttachment() || {}).rest), at = w && w.deserializeAttachment();
    return at ? { open: true, state: at.state, doing: at.doing } : { open: false, state: 'off', doing: '' };
  }
  /** What others may see. Invisible looks exactly like offline. */
  visible(uid, not) { const s = this.state(uid, not); return s.open && s.state !== 'invisible' ? { state: s.state, doing: s.doing } : { state: 'off', doing: '' }; }
  push(uid, o, not) { const t = JSON.stringify(o); for (const w of this.ctx.getWebSockets(uid)) if (w !== not) try { w.send(t); } catch { /* it is closing */ } }
  friendsOf(uid) { return this.all("SELECT a, b FROM friends WHERE (a = ? OR b = ?) AND state = 'yes'", uid, uid).map((x) => (x.a === uid ? x.b : x.a)); }
  tellFriends(uid, not) { const s = this.visible(uid, not); for (const f of this.friendsOf(uid)) this.push(f, { ev: 'presence', id: uid, ...s }); }

  // ------------------------------------------------------------ people
  pair(x, y) { return x < y ? [x, y] : [y, x]; }
  link(x, y) { return this.one('SELECT * FROM friends WHERE a = ? AND b = ?', ...this.pair(x, y)); }
  blocked(x, y) { return Boolean(this.one('SELECT 1 AS n FROM blocks WHERE (user_id = ? AND blocked = ?) OR (user_id = ? AND blocked = ?)', x, y, y, x)); }
  card(uid, full) {
    const u = this.one('SELECT * FROM users WHERE id = ?', uid); if (!u) return null;
    const c = { id: u.id, username: u.username, name: u.name, face: u.face, color: u.color };
    return full ? { ...c, status: u.status, bio: u.bio, plays: u.plays, banner: u.banner, look: u.look } : { ...c, look: u.look };
  }
  friend(me, x) { const id = String(x), l = isId(id) && this.link(me, id); need(l && l.state === 'yes' && !this.blocked(me, id), 'You can only do this with a friend.'); return id; }
  upto(uid, friend) { return (this.one('SELECT upto FROM seen WHERE user_id = ? AND friend = ?', uid, friend) || { upto: 0 }).upto; }
  row(me, id) {
    const [a, b] = this.pair(me, id), last = this.one('SELECT * FROM messages WHERE a = ? AND b = ? ORDER BY id DESC LIMIT 1', a, b);
    const unread = this.one('SELECT COUNT(*) AS n FROM (SELECT 1 FROM messages WHERE a = ? AND b = ? AND id > ? AND author = ? AND gone = 0 LIMIT 100)', a, b, this.upto(me, id), id).n;
    return { ...this.card(id, true), ...this.visible(id), last: last && { id: last.id, mine: last.author === me, text: last.gone ? '' : last.text.slice(0, 80), gone: Boolean(last.gone), at: last.at }, unread };
  }
  home(me) {
    const u = this.one('SELECT invite, own FROM users WHERE id = ?', me), st = this.state(me), links = this.all('SELECT * FROM friends WHERE a = ? OR b = ?', me, me), other = (l) => (l.a === me ? l.b : l.a);
    return { me: { ...this.card(me, true), invite: u.invite, own: u.own, state: st.open ? st.state : 'online' }, friends: links.filter((l) => l.state === 'yes').map((l) => this.row(me, other(l))),
      asked: links.filter((l) => l.state === 'ask' && l.by !== me).map((l) => this.card(other(l))), waiting: links.filter((l) => l.state === 'ask' && l.by === me).map((l) => this.card(other(l))),
      blocked: this.all('SELECT blocked FROM blocks WHERE user_id = ?', me).map((x) => this.card(x.blocked)).filter(Boolean) };
  }
  refresh(...ids) { for (const id of new Set(ids)) this.push(id, { ev: 'friends' }); }
  out(m) { return { id: m.id, by: m.author, cid: m.cid, text: m.gone ? '' : m.text, at: m.at, gone: Boolean(m.gone) }; }

  // ------------------------------------------------------------ everything the app can ask
  async webSocketMessage(ws, raw) {
    let q = {}; const at = ws.deserializeAttachment() || {}, me = at.u;
    try {
      need(typeof raw === 'string' && raw.length < STICKER + 1000, 'That is too big.');
      try { q = JSON.parse(raw) || {}; } catch { throw new Say('That did not work.'); }
      need(raw.length < 90000 || q.op === 'sticker-add', 'That is too big.');
      const s = this.one('SELECT ends FROM sessions WHERE hash = ? AND user_id = ?', at.hash || '', me || ''); // signed out somewhere else?
      if (!s || s.ends < Date.now()) { ws.send('{"ev":"out"}'); ws.close(4001, 'Signed out'); return; }
      this.calm(me, 'all', 120, 10000);
      need(typeof q.op === 'string' && Object.hasOwn(ops, q.op), 'Unknown request.');
      ws.send(JSON.stringify({ re: q.n, ok: true, ...(await ops[q.op](this, me, q, ws, at) || {}) }));
    } catch (e) {
      if (!(e instanceof Say)) console.error(q && q.op, e.message);
      try { ws.send(JSON.stringify({ re: q && q.n, error: e instanceof Say ? e.message : 'Something went wrong. Try it again.' })); } catch { /* gone */ }
    }
  }
  webSocketClose(ws) { this.left(ws); try { ws.close(); } catch { /* already */ } }
  webSocketError(ws) { this.left(ws); }
  left(ws) { const at = ws.deserializeAttachment() || {}; if (at.u && !at.rest && !this.state(at.u, ws).open) this.tellFriends(at.u, ws); }
}

const OWN = /^:c-([\w-]{16}):$/; // a message that is an own sticker

// h = the hub, me = who asks (from the session, never from the request), q = what they sent
const ops = {
  home: (h, me) => h.home(me),
  async profile(h, me, q) {
    h.calm(me, 'profile', 20, 60000);
    let look; if (/^(?:[a-z]{0,10}\.){5}(?:[0-9a-f]{6})?$/.test((q.v || {}).look || '')) { look = q.v.look; if (look !== '.....') try { if (!(await h.wearsTag(me))) look = ''; } catch { look = undefined; } } else if ((q.v || {}).look === '') look = ''; // dressing up is for who wears our server tag
    const u = h.one('SELECT * FROM users WHERE id = ?', me), v = q.v || {}, text = (k, n) => (v[k] === undefined ? u[k] : line(v[k], n));
    const username = v.username === undefined ? u.username : String(v.username).trim().toLowerCase();
    need(/^[a-z0-9_.]{2,20}$/.test(username), 'A username has 2 to 20 letters, numbers, dots or underscores.');
    need(!h.one('SELECT 1 AS n FROM users WHERE (username = ? OR own = ? OR invite = ?) AND id <> ?', username, username, username, me), 'Someone else already has this username.');
    h.sql.exec('UPDATE users SET username = ?, name = ?, status = ?, bio = ?, plays = ?, color = ?, banner = ?, look = ? WHERE id = ?', username, text('name', 24) || username, text('status', 40), text('bio', 190), text('plays', 60),
      /^#[0-9a-f]{6}$/i.test(v.color || '') ? v.color : u.color, ['Line', 'Grid', 'Plain'].includes(v.banner) ? v.banner : u.banner, look === undefined ? u.look : look, me);
    h.refresh(...h.friendsOf(me)); h.push(me, { ev: 'friends' }); return { me: h.card(me, true) };
  },
  /** A small JPEG or PNG. The first bytes are checked here, and the app draws it again before it shows it. */
  face(h, me, q) {
    h.calm(me, 'face', 6, 60000); const d = String(q.data || '');
    need(!d || (d.length <= 70000 && /^[A-Za-z0-9+/]+=*$/.test(d) && (d.startsWith('/9j/') || d.startsWith('iVBORw0KGgo'))), 'This picture can not be used.');
    h.sql.exec('DELETE FROM pictures WHERE user_id = ?', me); if (d) h.sql.exec('INSERT INTO pictures VALUES (?, ?)', me, d);
    h.sql.exec('UPDATE users SET face = ? WHERE id = ?', d ? Date.now() : 0, me); h.refresh(me, ...h.friendsOf(me)); return {};
  },
  picture(h, me, q) { const id = String(q.id); need(id === me || (isId(id) && h.link(me, id) && !h.blocked(me, id)), 'You can only see the pictures of friends.'); return { data: (h.one('SELECT data FROM pictures WHERE user_id = ?', id) || { data: '' }).data }; },
  presence(h, me, q) {
    const state = ['online', 'away', 'busy', 'invisible'].includes(q.state) ? q.state : 'online'; // a phone sends no `doing`: then the game you play on your PC stays
    for (const w of h.ctx.getWebSockets(me)) { const was = w.deserializeAttachment(); w.serializeAttachment({ ...was, state, doing: q.doing === undefined ? was.doing : line(q.doing, 40) }); }
    h.tellFriends(me); h.push(me, { ev: 'me', state }); return {};
  },

  /** The phone app in the background: it stays connected for new messages, but that is not being online. */
  rest(h, me, q, ws) {
    const at = ws.deserializeAttachment(), was = JSON.stringify(h.visible(me)); ws.serializeAttachment({ ...at, rest: q.on === true });
    if (JSON.stringify(h.visible(me)) !== was) h.tellFriends(me); return {};
  },

  // friends. `who` is a username or an invite code
  async add(h, me, q) {
    h.calm(me, 'add', 10, 600000);
    const who = line(q.who, 80).replace(/^@/, '').toLowerCase(); let u = h.one('SELECT id FROM users WHERE username = ? OR invite = ?', who, who);
    if (!u && who) { u = h.one('SELECT id FROM users WHERE own = ?', who); if (u && !(await h.wearsTag(u.id))) u = null; } // an own code rests while they do not wear the tag
    need(u && !h.blocked(me, u.id), 'Nobody has this name or code. Check it for typos.'); need(u.id !== me, 'That is you.');
    const l = h.link(me, u.id), [a, b] = h.pair(me, u.id); need(!l || l.state !== 'yes', 'You are already friends.');
    if (l && l.by !== me) return ops.accept(h, me, { id: u.id });
    need(!l, 'You already asked. Wait for the answer.'); need(h.all('SELECT 1 AS n FROM friends WHERE a = ? OR b = ?', me, me).length < MAX_FRIENDS, `You can have ${MAX_FRIENDS} friends.`);
    h.sql.exec("INSERT INTO friends VALUES (?, ?, 'ask', ?, ?)", a, b, me, Date.now()); h.refresh(me, u.id); return { text: 'Asked. You can chat when they say yes.' };
  },
  accept(h, me, q) { const l = h.link(me, String(q.id)); need(l && l.state === 'ask' && l.by !== me, 'This question is gone.'); h.sql.exec("UPDATE friends SET state = 'yes', since = ? WHERE a = ? AND b = ?", Date.now(), l.a, l.b); h.refresh(me, String(q.id)); return { text: 'You are friends now.' }; },
  remove(h, me, q) { const id = String(q.id); h.sql.exec('DELETE FROM friends WHERE a = ? AND b = ?', ...h.pair(me, id)); h.refresh(me, id); return {}; },
  block(h, me, q) { const id = String(q.id); need(id !== me && h.card(id), 'Pick someone first.'); h.sql.exec('INSERT OR IGNORE INTO blocks VALUES (?, ?)', me, id); h.sql.exec('DELETE FROM friends WHERE a = ? AND b = ?', ...h.pair(me, id)); h.refresh(me, id); return { text: 'Blocked. They can not write to you or add you.' }; },
  unblock(h, me, q) { h.sql.exec('DELETE FROM blocks WHERE user_id = ? AND blocked = ?', me, String(q.id)); h.refresh(me); return {}; },
  invite(h, me) { h.calm(me, 'invite', 5, 600000); const invite = h.newInvite(); h.sql.exec('UPDATE users SET invite = ? WHERE id = ?', invite, me); return { invite }; },

  /** An own invite code, like "silent". Only for who wears our server tag. Empty = take it away. */
  async own(h, me, q) {
    h.calm(me, 'own', 8, 600000); const code = String(q.code || '').trim().toLowerCase();
    if (code) {
      need(/^[a-z0-9][a-z0-9_-]{2,19}$/.test(code), 'A code has 3 to 20 letters, numbers, - or _.'); need(!/(quillion|admin|moderator|owner|staff|support|official|discord)/.test(code), 'This code is kept free, so nobody can pretend to be the team.');
      need(await h.wearsTag(me), 'This is for people who wear the QLN server tag. In Discord: User Settings, Profiles, Server Tag. Then try it again in 10 minutes.');
      need(!h.one('SELECT 1 AS n FROM users WHERE id <> ? AND (own = ? OR username = ? OR invite = ?)', me, code, code, code), 'Someone else already has this code.');
    }
    h.sql.exec('UPDATE users SET own = ? WHERE id = ?', code, me); return { own: code };
  },

  // messages
  history(h, me, q) {
    const id = h.friend(me, q.id), [a, b] = h.pair(me, id), after = Number.isSafeInteger(q.after) ? q.after : null, before = Number.isSafeInteger(q.before) ? q.before : Number.MAX_SAFE_INTEGER;
    const list = after !== null ? h.all('SELECT * FROM messages WHERE a = ? AND b = ? AND id > ? ORDER BY id LIMIT 200', a, b, after) : h.all('SELECT * FROM messages WHERE a = ? AND b = ? AND id < ? ORDER BY id DESC LIMIT ?', a, b, before, PAGE).reverse();
    return { id, list: list.map(h.out), more: after === null && list.length === PAGE, seen: h.upto(id, me) };
  },
  send(h, me, q, ws) {
    const id = h.friend(me, q.id), cid = String(q.cid || ''), text = String(q.text || '').replace(/\r\n?/g, '\n').replace(/[\u0000-\u0009\u000b-\u001f‪-‮⁦-⁩]/g, ' ').replace(/\n{4,}/g, '\n\n\n').trim();
    need(/^[\w-]{8,40}$/.test(cid), 'That did not work.'); need(text, 'Type something first.'); need(text.length <= MAX_TEXT, `A message can be ${MAX_TEXT} characters long.`);
    const own = text.match(OWN); if (own) need(h.one('SELECT 1 AS n FROM stickers WHERE id = ? AND user_id = ? AND gone = 0', own[1], me), 'You can only send your own stickers.');
    const old = h.one('SELECT * FROM messages WHERE author = ? AND cid = ?', me, cid); if (old) return { m: h.out(old) }; // sent twice after a lost connection
    h.calm(me, 'send', 12, 10000); h.calm(me, 'send hour', 400, 3600000);
    const [a, b] = h.pair(me, id), m = h.out(h.one('INSERT INTO messages (a, b, author, cid, text, at) VALUES (?, ?, ?, ?, ?, ?) RETURNING *', a, b, me, cid, text, Date.now()));
    h.push(id, { ev: 'message', with: me, m }); h.push(me, { ev: 'message', with: id, m }, ws); return { m };
  },
  // own stickers
  stickers: (h, me) => ({ list: h.all('SELECT id FROM stickers WHERE user_id = ? AND gone = 0 ORDER BY created', me).map((x) => x.id) }),
  'sticker-add'(h, me, q) {
    h.calm(me, 'sticker', 10, 600000); const data = String(q.data || ''), n = q.count, ms = q.ms; // `n` is already the number of the question
    need(data.length <= STICKER && data.startsWith('/9j/') && /^[A-Za-z0-9+/]+=*$/.test(data) && Number.isInteger(n) && n >= 1 && n <= 30 && Number.isInteger(ms) && ms >= 20 && ms <= 1000, 'This picture can not be used.');
    need(h.one('SELECT COUNT(*) AS n FROM stickers WHERE user_id = ? AND gone = 0', me).n < MAX_STICKERS, `You can have ${MAX_STICKERS} stickers. Remove one first.`);
    const id = b64(crypto.getRandomValues(new Uint8Array(12))); h.sql.exec('INSERT INTO stickers (id, user_id, n, ms, data, created) VALUES (?, ?, ?, ?, ?, ?)', id, me, n, ms, data, Date.now()); return { id };
  },
  /** A reported one stays for the team to look at. Nobody else can see it any more. */
  'sticker-del'(h, me, q) { const id = String(q.id); if (h.one('SELECT 1 AS n FROM reports WHERE about = ? AND text = ?', me, `:c-${id}:`)) h.sql.exec('UPDATE stickers SET gone = 1 WHERE id = ? AND user_id = ?', id, me); else h.sql.exec('DELETE FROM stickers WHERE id = ? AND user_id = ?', id, me); return {}; },
  sticker(h, me, q) {
    const x = h.one('SELECT user_id, n, ms, data FROM stickers WHERE id = ? AND gone = 0', String(q.id)), l = x && x.user_id !== me && h.link(me, x.user_id);
    need(x && (x.user_id === me || (l && l.state === 'yes' && !h.blocked(me, x.user_id))), 'This sticker is gone.'); return { data: x.data, n: x.n, ms: x.ms };
  },
  seen(h, me, q) { const id = h.friend(me, q.id), up = Number.isSafeInteger(q.upto) ? q.upto : 0; h.sql.exec('INSERT INTO seen VALUES (?, ?, ?) ON CONFLICT (user_id, friend) DO UPDATE SET upto = MAX(upto, excluded.upto)', me, id, up); h.push(id, { ev: 'seen', id: me, upto: up }); h.push(me, { ev: 'read', id, upto: up }); return {}; },
  typing(h, me, q) { const id = h.friend(me, q.id); if (h.visible(me).state !== 'off') h.push(id, { ev: 'typing', id: me }); return {}; },
  erase(h, me, q) { const m = h.one('SELECT * FROM messages WHERE id = ? AND author = ?', Number(q.m) || 0, me); need(m, 'You can only delete your own messages.'); h.sql.exec("UPDATE messages SET text = '', gone = 1 WHERE id = ?", m.id); const id = m.a === me ? m.b : m.a; h.push(me, { ev: 'erased', with: id, m: m.id }); h.push(id, { ev: 'erased', with: me, m: m.id }); return {}; },
  /** The text is copied into the report, so the team can read it even when the message is deleted later. */
  report(h, me, q) {
    h.calm(me, 'report', 10, 3600000); const id = String(q.id), m = q.m ? h.one('SELECT * FROM messages WHERE id = ? AND author = ? AND (a = ? OR b = ?)', Number(q.m) || 0, id, me, me) : null;
    need(id !== me && h.card(id), 'Pick someone first.'); need(!q.m || m, 'This message is gone.');
    h.sql.exec('INSERT INTO reports (by, about, message_id, text, reason, at) VALUES (?, ?, ?, ?, ?, ?)', me, id, m ? m.id : null, m ? m.text : '', line(q.reason, 300), Date.now()); return { text: 'Thank you. The team will look at it.' };
  },

  // your account
  signout(h, me, q, ws, at) { if (q.all) { h.sql.exec('DELETE FROM sessions WHERE user_id = ?', me); h.push(me, { ev: 'out' }, ws); } else h.sql.exec('DELETE FROM sessions WHERE hash = ?', at.hash); return {}; },
  everything: (h, me) => ({ profile: h.card(me, true), friends: h.friendsOf(me).map((f) => h.card(f)), messages: h.all('SELECT id, a, b, author, text, at FROM messages WHERE a = ? OR b = ? ORDER BY id DESC LIMIT 5000', me, me) }),
  forget(h, me, q, ws) {
    need(q.sure === true, 'Say that you are sure.'); const fr = h.friendsOf(me);
    for (const [t, x, y] of [['messages', 'a', 'b'], ['friends', 'a', 'b'], ['blocks', 'user_id', 'blocked'], ['seen', 'user_id', 'friend']]) h.sql.exec(`DELETE FROM ${t} WHERE ${x} = ? OR ${y} = ?`, me, me);
    for (const [t, x] of [['pictures', 'user_id'], ['stickers', 'user_id'], ['sessions', 'user_id'], ['reports', 'by'], ['users', 'id']]) h.sql.exec(`DELETE FROM ${t} WHERE ${x} = ?`, me);
    h.refresh(...fr); h.push(me, { ev: 'out' }, ws); return {};
  },
};
