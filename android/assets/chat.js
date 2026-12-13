'use strict';
// Quillion Mobile - the chat: the same friends and messages as in Quillion on Windows (app/Chat.cs), from the same server.
// This page never sees your sign-in: ChatLine.java has the connection, the page only says what to ask and hears what comes back.
// Everything that comes from other people goes in the page as plain text.

// a PC browser has no ChatLine. With ?bridge it uses the one of android/test/chat.mjs, without it there is no chat
if (window.TEST) {
  const id = Math.random().toString(36).slice(2), say = (a, v = '') => fetch('/do?id=' + id, { method: 'POST', body: JSON.stringify([a, v]) }); let pass = null;
  const bridge = /bridge/.test(location.search), es = bridge ? new EventSource('/hear?id=' + id) : null;
  if (es) es.onmessage = (e) => { let [a, b] = JSON.parse(e.data); if (a === 'in') { const d = JSON.parse(b); if (d.session) { pass = d.session; b = '{"ok":true}'; } } if (a === 'out') pass = null; window.qChat(a, b); };
  Object.assign(Q, { chatOn: () => pass !== null, chatIn: (c) => { if (bridge) say('in', c); else setTimeout(() => window.qChat('in', '{"error":"There is no chat in this test."}'), 50); }, chatGo: () => { if (pass) say('start', pass); }, chatStop: () => say('stop'), chatSay: (t) => say('say', t), chatForget: () => { pass = null; say('stop'); }, chatFrom: () => { const x = TEST.from || ''; TEST.from = ''; return x; }, chatNews: () => JSON.stringify(TEST.news = TEST.news || { on: false, text: true, allowed: true, awake: false }), chatNewsSet: (on, text) => { TEST.news = { ...TEST.news, on, text }; }, chatAsk: (w) => TEST.log.push('ask ' + w) });
}

const C = { open: false, going: false, me: null, friends: [], asked: [], waiting: [], blocked: [], msgs: new Map(), more: new Set(), seen: new Map(), faces: new Map(), drafts: new Map(), answers: new Map(), own: new Map(), nr: 0, who: null, typing: null, typingT: 0, typed: 0, why: '', loaded: false };
// a sticker is a message with only its name, like :q-gg: (the same on Windows, app/Stickers.cs). No picture is ever sent
const STICKERS = ['gg', 'hi', 'lol', 'hype', 'love', 'sad', 'rage', 'gn', 'cool', 'lag', 'ready', 'brb'], stickerOf = (t) => { const m = /^:q-([a-z]{2,8}):$/.exec(t || ''); return m && STICKERS.includes(m[1]) ? m[1] : null; }, ownOf = (t) => { const m = /^:c-([\w-]{16}):$/.exec(t || ''); return m ? m[1] : null; }, isStk = (t) => Boolean(stickerOf(t) || ownOf(t)), plain = (t) => stickerOf(t) ? 'Sticker: ' + stickerOf(t) : ownOf(t) ? 'Sticker' : t;
const person = (id) => C.friends.find((f) => f.id === id), unread = () => C.friends.reduce((n, f) => n + f.unread, 0) + C.asked.length, newId = () => [...crypto.getRandomValues(new Uint8Array(12))].map((x) => x.toString(16).padStart(2, '0')).join('');
const LOST = { error: 'There is no connection right now', lost: true };
function say(op, v = {}) {
  if (!C.open) return Promise.resolve(LOST); const n = ++C.nr;
  return new Promise((r) => { const t = setTimeout(() => { C.answers.delete(n); r({ error: 'The server does not answer. Try it again', lost: true }); }, op === 'sticker-add' ? 60000 : 20000); C.answers.set(n, (d) => { clearTimeout(t); r(d); }); Q.chatSay(JSON.stringify({ ...v, op, n })); });
}
const tell = (d, good) => toast(d.error ? d.error.replace(/\.$/, '') : good);

// ---------------------------------------------------------------- own stickers
// A picture or GIF is made again here: at most 30 pictures of 160 pixels, next to each other in one JPEG, with below them
// what is see-through. So the file itself never goes to anyone, and whoever gets it only ever has to open a plain JPEG.
const SS = 160, canvas = (w, h) => { const c = Object.assign(document.createElement('canvas'), { width: w, height: h }); c.g = c.getContext('2d', { willReadFrequently: true }); return c; };
async function frames(file) { // [picture, how long][]
  if (window.ImageDecoder && await ImageDecoder.isTypeSupported(file.type).catch(() => false)) try {
    const d = new ImageDecoder({ data: await file.arrayBuffer(), type: file.type }); await d.tracks.ready; await d.completed; const n = Math.min(d.tracks.selectedTrack.frameCount, 600), out = []; let sum = 0;
    for (let i = 0; i < n && sum < 3600; i++) { const { image } = await d.decode({ frameIndex: i }), ms = Math.max(20, Math.round((image.duration || 100000) / 1000)), c = canvas(SS, SS), s = SS / Math.max(image.displayWidth, image.displayHeight), w = image.displayWidth * s, h = image.displayHeight * s; c.g.imageSmoothingQuality = 'high'; c.g.drawImage(image, (SS - w) / 2, (SS - h) / 2, w, h); image.close(); out.push([c, ms]); sum += ms; }
    d.close(); if (out.length) return out;
  } catch { /* then as a still picture */ }
  const b = await createImageBitmap(file), c = canvas(SS, SS), s = SS / Math.max(b.width, b.height); c.g.imageSmoothingQuality = 'high'; c.g.drawImage(b, (SS - b.width * s) / 2, (SS - b.height * s) / 2, b.width * s, b.height * s); return [[c, 100]];
}
async function pack(file) {
  if (file.size > 25e6) throw new Error('This file is too big. Pick one under 25 MB'); let f; try { f = await frames(file); } catch { throw new Error('This is not a picture that Quillion can read'); }
  const total = f.reduce((n, x) => n + x[1], 0), n = Math.min(30, f.length), ms = Math.max(20, Math.min(1000, Math.round(total / n))), pick = [...Array(n)].map((_, i) => { let t = (i + .5) * total / n; return (f.find((x) => (t -= x[1]) < 0) || f[f.length - 1])[0]; }), c = canvas(SS * n, SS * 2);
  c.g.fillStyle = '#0b1016'; c.g.fillRect(0, 0, c.width, c.height); pick.forEach((p, i) => { c.g.drawImage(p, i * SS, 0); const d = p.g.getImageData(0, 0, SS, SS); for (let k = 0; k < d.data.length; k += 4) { d.data[k] = d.data[k + 1] = d.data[k + 2] = d.data[k + 3]; d.data[k + 3] = 255; } c.g.putImageData(d, i * SS, SS); });
  for (const q of [.86, .74, .6, .45]) { const t = c.toDataURL('image/jpeg', q).split(',')[1]; if (t.length < 690000) return { data: t, count: n, ms }; } throw new Error('This GIF is too big. Try a shorter one');
}
/** Gets an own sticker of you or a friend, once, and shows it on the button. */
function ownOn(node, id) {
  if (!C.own.has(id)) C.own.set(id, say('sticker', { id }).then(async (d) => {
    if (d.error) { if (d.lost) C.own.delete(id); return null; } if (!/^\/9j\/[A-Za-z0-9+/]+=*$/.test(d.data) || !(d.n >= 1 && d.n <= 30)) return null;
    const i = new Image(); i.src = 'data:image/jpeg;base64,' + d.data; await i.decode(); if (i.width !== SS * d.n || i.height !== SS * 2) return null;
    const c = canvas(i.width, SS * 2); c.g.drawImage(i, 0, 0); const a = c.g.getImageData(0, 0, i.width, SS), m = c.g.getImageData(0, SS, i.width, SS); for (let k = 0; k < a.data.length; k += 4) { const v = m.data[k]; a.data[k + 3] = v < 10 ? 0 : v > 245 ? 255 : v; } const o = canvas(i.width, SS); o.g.putImageData(a, 0, 0); return { url: o.toDataURL('image/png'), n: d.n, ms: d.ms };
  }).catch(() => null));
  C.own.get(id).then((x) => { if (!x) { node.classList.add('lost'); node.textContent = 'Sticker is gone'; return; } node.style.cssText = `background-image:url(${x.url});background-size:${x.n * 100}% 100%;` + (x.n > 1 ? `--to:${x.n / (x.n - 1) * 100}%;animation:own ${x.n * x.ms}ms steps(${x.n}) ${Math.max(3, Math.round(7000 / (x.n * x.ms)))}` : 'animation:none'); });
  return node;
}
async function stickerSheet(remove) {
  const id = C.who; if (!id || !C.me || !C.msgs.has(id)) return; const mine = el('div', { class: 'stks' }), pick = el('input', { type: 'file', accept: 'image/gif,image/png,image/jpeg,image/webp', hidden: true }), out = el('p', { class: 'mute', role: 'status' });
  pick.addEventListener('change', async () => { const f = pick.files[0]; pick.value = ''; if (!f) return; out.textContent = 'Making your sticker'; try { const d = await say('sticker-add', await pack(f)); if (d.error) throw new Error(d.error); stickerSheet(); } catch (e) { out.textContent = e.message; } });
  sheet(remove ? 'Remove stickers' : 'Stickers', ...(remove ? [el('p', { class: 'mute' }, 'Tap the one you want to remove')] : [el('div', { class: 'stks' }, ...STICKERS.map((s) => el('button', { class: 'stk', type: 'button', style: `background-image:url(stickers/${s}.webp)`, 'aria-label': 'Send sticker ' + s, onclick: () => { $('sheet').close(); sendText(id, `:q-${s}:`); } }))), el('h2', { style: 'margin:20px 0 8px' }, 'Your own')]), mine, pick, el('div', { class: 'two' }, btn('Add a GIF or picture', () => pick.click(), 'blue'), btn(remove ? 'Done' : 'Remove', () => stickerSheet(!remove))), out, el('p', { class: 'mute', style: 'margin-top:12px' }, 'Use only what you made or may use. Your friends can see and report it.'));
  const d = await say('stickers'); if (d.error) { out.textContent = d.error; return; } mine.replaceChildren(...d.list.map((x) => ownOn(el('button', { class: 'stk', type: 'button', 'aria-label': remove ? 'Remove this sticker' : 'Send your sticker', onclick: async () => { if (remove) { await say('sticker-del', { id: x }); C.own.delete(x); stickerSheet(true); } else { $('sheet').close(); sendText(id, `:c-${x}:`); } } }), x))); if (!d.list.length) mine.replaceChildren(el('p', { class: 'mute', style: 'grid-column:1/-1' }, 'None yet'));
}

// ---------------------------------------------------------------- what comes in
window.qChat = (what, text) => {
  if (what === 'in') { const d = parse(text); const b = $('chatGo'); if (b) b.disabled = false; if (d.error || !Q.chatOn()) { C.why = d.error || 'That did not work. Try it again.'; drawChat(); return; } C.why = ''; chatStart(); nav(); drawChat(); return; }
  if (what === 'open') { C.open = true; online(); return; }
  if (what === 'closed') { C.open = false; for (const a of [...C.answers.values()]) a(LOST); C.answers.clear(); note(); return; }
  if (what === 'out') { forget('You are signed out. Get a new code in Discord to come back.'); return; }
  if (what === 'text') { const d = parse(text); if (d.re) { const a = C.answers.get(d.re); C.answers.delete(d.re); if (a) a(d); } else if (d.ev) heard(d); }
};
const parse = (t) => { try { return JSON.parse(t) || {}; } catch { return {}; } };
function chatStart() { if (Q.chatOn() && !C.going) { C.going = true; Q.chatGo(); } }
/** Android closes the line when the app goes away. Back again? Then it opens, and asks for what you missed. */
window.qChatStopped = () => { C.going = false; C.open = false; for (const a of [...C.answers.values()]) a(LOST); C.answers.clear(); };
async function online() {
  const want = localStorage.getItem('chatState'); if (want && want !== 'online') await say('presence', { state: want }); // without `doing`: the game on your PC stays
  await home(); note();
  for (const id of [...C.msgs.keys()]) {
    const l = C.msgs.get(id), last = Math.max(0, ...l.map((m) => m.id)), d = await say('history', { id, after: last }); if (d.error) continue;
    if (d.list.length >= 200) { C.msgs.delete(id); if (C.who === id) openTalk(id); } else for (const m of d.list) put(id, m); C.seen.set(id, d.seen); if (C.who === id && page === 'talk') { drawTalk(); read(id); }
  }
}
async function home() {
  const d = await say('home'); if (d.error) return; Object.assign(C, { me: d.me, friends: d.friends, asked: d.asked, waiting: d.waiting, blocked: d.blocked, loaded: true });
  const from = Q.chatFrom(); if (from && person(from) && C.who !== from) openTalk(from); // you tapped a notification
  if (C.who && !person(C.who)) { C.msgs.delete(C.who); C.who = null; if (page === 'talk') go('chat'); } nav(); if (page === 'chat') drawChat(); if (page === 'talk') drawHead();
}
function heard(d) {
  const id = d.with || d.id, f = person(id);
  if (d.ev === 'friends') home(); else if (d.ev === 'out') forget('You are signed out. Get a new code in Discord to come back.');
  else if (d.ev === 'me') { localStorage.setItem('chatState', d.state); if (C.me) C.me.state = d.state; if (page === 'chat') drawChat(); }
  else if (d.ev === 'presence' && f) { f.state = d.state; f.doing = d.doing; if (page === 'chat') drawChat(); if (C.who === id) drawHead(); }
  else if (d.ev === 'seen') { C.seen.set(id, d.upto); if (C.who === id) drawTalk(true); }
  else if (d.ev === 'read' && f) { f.unread = 0; nav(); if (page === 'chat') drawChat(); }
  else if (d.ev === 'typing') { C.typing = id; clearTimeout(C.typingT); C.typingT = setTimeout(() => { C.typing = null; drawHead(); }, 5000); drawHead(); }
  else if (d.ev === 'erased') { const m = (C.msgs.get(id) || []).find((x) => x.id === d.m); if (m) { m.gone = true; m.text = ''; } if (f && f.last && f.last.id === d.m) { f.last.gone = true; f.last.text = ''; } if (C.who === id) drawTalk(true); if (page === 'chat') drawChat(); }
  else if (d.ev === 'message' && f && d.m) {
    const mine = d.m.by !== id; put(id, d.m); f.last = { id: d.m.id, mine, text: d.m.text.slice(0, 80), gone: false, at: d.m.at };
    if (!mine) { if (C.typing === id) { C.typing = null; drawHead(); } if (looking(id)) read(id); else { f.unread++; if (page !== 'chat') toast(`${f.name}: ${plain(d.m.text).slice(0, 80)}`); } }
    nav(); if (page === 'chat') drawChat(); if (C.who === id && page === 'talk') drawTalk();
  }
}
const looking = (id) => page === 'talk' && C.who === id && !document.hidden;
/** Puts a message in its conversation, once. A conversation you never opened comes with its history later. */
function put(id, m) { const l = C.msgs.get(id); if (!l) return; const i = l.findIndex((x) => x.cid === m.cid && x.by === m.by); if (i >= 0) l[i] = m; else l.push(m); if (l.length > 400) { l.splice(0, l.length - 300); C.more.add(id); } }
function read(id) { const f = person(id), l = C.msgs.get(id) || []; if (!f) return; const up = Math.max(0, ...l.map((m) => m.id)); f.unread = 0; if (up) say('seen', { id, upto: up }); nav(); }
function forget(why) {
  Q.chatForget(); for (const a of [...C.answers.values()]) a(LOST); Object.assign(C, { open: false, going: false, me: null, friends: [], asked: [], waiting: [], blocked: [], who: null, typing: null, why: why || '', loaded: false });
  for (const k of ['msgs', 'more', 'seen', 'faces', 'drafts', 'answers', 'own']) C[k].clear(); localStorage.removeItem('chatState'); if ($('sheet').open) $('sheet').close(); if (page === 'talk' || page === 'chat') go('chat'); else nav();
}

// ---------------------------------------------------------------- small parts
const COL = (c) => /^#[0-9a-f]{6}$/i.test(c || '') ? c : '#6cb6ff', STATE = { online: 'Online', away: 'Away', busy: 'Do not disturb', invisible: 'Invisible', off: 'Offline' }, dotOf = (s) => ({ online: 'ok', away: 'warn', busy: 'bad' }[s] || '');
function avatar(p, state, big) {
  const n = el('span', { class: 'av' + (big ? ' big' : ''), style: `--c:${COL(p.color)}` }, el('span', {}, ([...(p.name || '?')][0] || '?').toUpperCase())), key = p.id + '|' + p.face;
  const show = (src) => { const i = el('img', { alt: '', src }); n.firstChild.replaceWith(i); };
  if (p.face) { if (C.faces.has(key)) { const x = C.faces.get(key); if (typeof x === 'string') show(x); else x.then((s) => s && show(s)); } else { const x = say('picture', { id: p.id }).then((d) => { const t = d.data || '', ok = /^(\/9j\/|iVBORw0KGgo)[A-Za-z0-9+/]+=*$/.test(t), src = ok ? `data:image/${t[0] === '/' ? 'jpeg' : 'png'};base64,${t}` : ''; if (src) C.faces.set(key, src); else C.faces.delete(key); return src; }); C.faces.set(key, x); x.then((s) => s && show(s)); } }
  if (state) n.append(el('i', { class: 'dot ' + dotOf(state) })); return n;
}
const ago2 = (t) => { const m = Math.round((Date.now() - t) / 60000), d = new Date(t); return m < 1 ? 'now' : m < 60 ? m + ' min' : new Date().toDateString() === d.toDateString() ? d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }); };
function sheet(title, ...kids) { const s = $('sheet'); s.replaceChildren(el('div', { class: 'head' }, el('h2', {}, title), btn('Close', () => s.close())), ...kids); if (!s.open) s.showModal(); s.scrollTop = 0; }
$('sheet').addEventListener('click', (e) => { if (e.target === $('sheet')) $('sheet').close(); });
/** Messages while the app is closed. Off until you turn it on, because the phone then keeps a line open. */
function newsPart() {
  const box = el('div', { class: 'news' }), sw = (on, name, run) => el('button', { class: 'sw', type: 'button', role: 'switch', 'aria-checked': String(on), 'aria-label': name, onclick: run }), line = (name, text, act) => el('div', { class: 'row' }, el('div', {}, el('strong', {}, name), el('p', {}, text)), act);
  const draw = () => { const n = ask('chatNews', {}); box.replaceChildren(line('Notifications', n.on ? 'On. Android shows a small icon for it' : 'Hear it when a friend writes, also when the app is closed', sw(n.on, 'Notifications', () => { Q.chatNewsSet(!n.on, n.text); draw(); })),
    ...(n.on ? [...(n.allowed ? [] : [line('Android blocks them', 'Allow notifications for Quillion', btn('Allow', () => Q.chatAsk('allow')))]), line('Show the text', n.text ? 'Who it is and what they wrote. For the lock screen, your phone has its own setting' : 'Only: New message', sw(n.text, 'Show the text', () => { Q.chatNewsSet(true, !n.text); draw(); })), ...(n.awake ? [] : [line('Messages come late?', 'A sleeping phone looks about every 10 minutes. Let Quillion stay awake and they come at once. It uses a bit more battery', btn('Allow', () => Q.chatAsk('awake')))])] : [])); };
  newsPart.draw = draw; draw(); return box;
}
/** Big things ask once more, in the same sheet. */
const sure = (title, text, label, run) => sheet(title, el('p', { class: 'lead' }, text), el('div', { class: 'two' }, btn('Cancel', () => $('sheet').close()), btn(label, async (e) => { e.currentTarget.disabled = true; await run(); if ($('sheet').open) $('sheet').close(); }, 'red')));
function note() { const t = C.going && !C.open ? (navigator.onLine === false ? 'No internet. Your chat comes back by itself' : 'Connecting') : ''; for (const n of document.querySelectorAll('.note')) { n.textContent = t; n.hidden = !t; } }

// ---------------------------------------------------------------- signing in, and the list of friends
function drawChat() {
  const box = $('chatBox'); chatStart();
  if (!Q.chatOn()) {
    const i = el('input', { type: 'text', placeholder: 'Paste your code', 'aria-label': 'Code from Discord', autocomplete: 'off', autocapitalize: 'none', spellcheck: false, value: $('chatCode') ? $('chatCode').value : '', id: 'chatCode', maxLength: 600 });
    const go2 = btn('Sign in', () => { const c = i.value.replace(/[\s`]/g, ''); if (!c) { C.why = 'Paste your code first.'; drawChat(); return; } go2.disabled = true; $('chatWhy').textContent = 'Signing in'; Q.chatIn(c); }, 'blue wide'); go2.id = 'chatGo';
    box.replaceChildren(el('p', { class: 'lead' }, 'Friends and private messages, the same as in Quillion on your PC. This is a closed test for our team.'), el('div', { class: 'stack' }, el('div', { class: 'card' }, el('ol', {}, el('li', {}, el('span', {}, 'In Discord, open ', el('b', {}, '#admin-panel'), ' and tap ', el('b', {}, 'Open panel'))), el('li', {}, el('span', {}, 'Tap ', el('b', {}, 'Chat test'), ' and copy the code')), el('li', {}, el('span', {}, 'Paste it here. It works once, for 3 minutes. Your PC needs its own code'))), el('div', { style: 'display:grid;gap:12px;margin-top:12px' }, i, go2, el('p', { class: 'mute', id: 'chatWhy', role: 'status' }, C.why)))));
    return;
  }
  if (!C.loaded) { box.replaceChildren(el('p', { class: 'note lead', role: 'status' })); note(); return; }
  const list = C.friends.slice().sort((a, b) => (b.last ? b.last.at : 0) - (a.last ? a.last.at : 0) || a.name.localeCompare(b.name));
  const friend = (f) => el('button', { class: 'app talk', type: 'button', onclick: () => openTalk(f.id) }, avatar(f, f.state), el('div', {}, el('strong', {}, f.name), el('small', { class: f.unread ? 'new' : '' }, f.last ? (f.last.gone ? 'Message deleted' : (f.last.mine ? 'You: ' : '') + plain(f.last.text)) : f.doing || f.status || 'Say hi')), el('span', { class: 'end' }, f.last && el('small', {}, ago2(f.last.at)), f.unread > 0 && el('b', { class: 'count' }, f.unread > 99 ? '99+' : f.unread)));
  box.replaceChildren(el('p', { class: 'note lead', role: 'status', hidden: true }), el('div', { class: 'stack' },
    el('button', { class: 'app talk card', type: 'button', onclick: meSheet, style: 'padding:12px 16px' }, avatar(C.me, C.me.state, false), el('div', {}, el('strong', {}, C.me.name), el('small', {}, `@${C.me.username}, ${STATE[C.me.state].toLowerCase()}`)), ic('right')),
    ...(C.asked.length ? [el('div', { class: 'card' }, el('h2', {}, 'Wants to be your friend'), ...C.asked.map((p) => el('div', { class: 'app' }, avatar(p), el('div', {}, el('strong', {}, p.name), el('small', {}, '@' + p.username)), btn('No', () => say('remove', { id: p.id }).then(home)), btn('Yes', () => say('accept', { id: p.id }).then((d) => { if (d.error) tell(d); home(); }), 'blue'))))] : []),
    el('div', { class: 'list' }, ...(list.length ? list.map(friend) : [el('p', { class: 'none' }, 'No friends here yet. Add someone with their username or code')])),
    ...C.waiting.map((p) => el('div', { class: 'app' }, avatar(p), el('div', {}, el('strong', {}, p.name), el('small', {}, 'Waiting for a yes')), btn('Undo', () => say('remove', { id: p.id }).then(home)))),
    btn('Add a friend', addSheet, 'wide'))); note();
}
function addSheet() {
  const i = el('input', { type: 'text', placeholder: 'Username or code', 'aria-label': 'Username or code', autocomplete: 'off', autocapitalize: 'none', spellcheck: false, maxLength: 80 }), out = el('p', { class: 'mute', role: 'status' });
  const run = async () => { if (!i.value.trim()) return; const d = await say('add', { who: i.value.trim() }); out.textContent = d.error || d.text || 'You are friends now'; if (!d.error) { i.value = ''; home(); } };
  i.addEventListener('keydown', (e) => { if (e.key === 'Enter') run(); }); const mine = C.me.own || C.me.invite;
  sheet('Add a friend', el('div', { class: 'own' }, i, btn('Ask', run, 'blue')), out, el('div', { class: 'row', style: 'margin-top:12px' }, el('div', {}, el('strong', { class: 'num' }, mine), el('p', {}, 'Your code. Give it to a friend')), btn('Copy', () => toast(Q.copy(mine) ? 'Copied' : mine))));
}
function meSheet() {
  const me = C.me, name = el('input', { type: 'text', value: me.name, maxLength: 24, 'aria-label': 'Name' }), user = el('input', { type: 'text', value: me.username, maxLength: 20, 'aria-label': 'Username', autocapitalize: 'none', spellcheck: false }), status = el('input', { type: 'text', value: me.status, maxLength: 40, 'aria-label': 'Status', placeholder: 'Ranked tonight, who joins?' });
  const set = async (s) => { const d = await say('presence', { state: s }); if (d.error) return tell(d); C.me.state = s; localStorage.setItem('chatState', s); drawChat(); meSheet(); };
  sheet('You', el('div', { class: 'chips', role: 'radiogroup', 'aria-label': 'What friends see', style: 'margin:0' }, ...['online', 'away', 'busy', 'invisible'].map((s) => el('button', { class: 'btn' + (me.state === s ? ' on' : ''), type: 'button', role: 'radio', 'aria-checked': String(me.state === s), onclick: () => set(s) }, STATE[s]))),
    el('div', { class: 'form' }, el('label', {}, 'Name', name), el('label', {}, 'Username', user), el('label', {}, 'Status', status), btn('Save', async () => { const d = await say('profile', { v: { name: name.value, username: user.value, status: status.value } }); tell(d, 'Saved'); if (!d.error) { C.me = { ...C.me, ...d.me }; drawChat(); } }, 'blue')),
    newsPart(), el('p', { class: 'mute' }, 'Your picture, decorations and banner come from Quillion on your PC. Change your name there too, or it comes back.'),
    ...(C.blocked.length ? [el('h2', { style: 'margin-top:16px' }, 'Blocked'), ...C.blocked.map((p) => el('div', { class: 'app' }, avatar(p), el('div', {}, el('strong', {}, p.name)), btn('Unblock', () => say('unblock', { id: p.id }).then(() => home()).then(meSheet))))] : []),
    el('div', { class: 'form' }, btn('New invite code', async () => { const d = await say('invite'); if (!d.error) C.me.invite = d.invite; tell(d, 'Your old code does not work any more'); }), btn('Sign out on this phone', async () => { await say('signout'); forget(); }), btn('Sign out everywhere', () => sure('Sign out everywhere?', 'Also on your PC. You need a new code from Discord to come back.', 'Sign out', async () => { await say('signout', { all: true }); forget(); })),
      btn('Delete my chat account', () => sure('Delete your chat account?', 'Your friends, your profile and all your messages are gone, also for the people you talked to. This can not be undone. Want to keep a copy? Save it first, in Quillion on your PC.', 'Delete everything', async () => { const d = await say('forget', { sure: true }); if (d.error) tell(d); else forget('Your chat account is deleted.'); }), 'bad')));
}

// ---------------------------------------------------------------- a conversation
async function openTalk(id) {
  keepDraft(); C.who = id; go('talk'); drawHead(); $('say').value = C.drafts.get(id) || ''; grow(); $('talk').replaceChildren();
  if (!C.msgs.has(id)) { const d = await say('history', { id }); if (C.who !== id) return; if (d.error) { $('talk').replaceChildren(el('p', { class: 'none' }, d.error)); return; } C.msgs.set(id, d.list); C.seen.set(id, d.seen); if (d.more) C.more.add(id); else C.more.delete(id); }
  drawTalk(); read(id);
}
function keepDraft() { if (C.who && page === 'talk') C.drafts.set(C.who, $('say').value); }
function drawHead() {
  const f = person(C.who); if (!f || page !== 'talk') return;
  $('talkHead').replaceChildren(el('button', { class: 'btn icon', type: 'button', 'aria-label': 'Back', onclick: () => { keepDraft(); C.who = null; go('chat'); } }, ic('left')), el('button', { class: 'whois', type: 'button', onclick: () => whoSheet(f) }, avatar(f, f.state), el('span', {}, el('strong', {}, f.name), el('small', {}, C.typing === f.id ? 'typing' : f.doing || STATE[f.state]))));
}
const day2 = (t) => { const d = new Date(t), n = new Date(); return d.toDateString() === n.toDateString() ? 'Today' : d.toDateString() === new Date(n - 864e5).toDateString() ? 'Yesterday' : d.toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' }); };
/** Links in a message open in the browser. You always see the whole address, never another text. */
const words = (t) => t.split(/(https:\/\/[^\s<>"']+)/).map((x, i) => { if (i % 2 === 0) return x; const end = (x.match(/[.,!?)]+$/) || [''])[0], url = end ? x.slice(0, -end.length) : x; return [el('a', { href: url, onclick: (e) => { e.preventDefault(); e.stopPropagation(); Q.open(url); } }, url), end]; }).flat();
function drawTalk(stay) {
  const id = C.who, l = C.msgs.get(id), box = $('talk'); if (!l || page !== 'talk') return; const from = scrollY, tall = document.documentElement.scrollHeight, low = from + innerHeight > tall - 120;
  const out = []; let last = ''; const mineSeen = l.filter((m) => m.by !== id && m.id && m.id <= (C.seen.get(id) || 0)).pop();
  if (C.more.has(id)) out.push(btn('Older messages', older, 'wide')); else out.push(el('p', { class: 'mute mid' }, 'This is the start of your conversation'));
  l.forEach((m, i) => {
    const mine = m.by !== id, d = day2(m.at), next = l[i + 1], end = !next || next.by !== m.by || next.at - m.at > 300000; if (d !== last) { out.push(el('p', { class: 'mute mid' }, d)); last = d; }
    const bub = el('button', { class: (isStk(m.text) ? 'stk' : 'bub') + (m.gone ? ' gone' : ''), type: 'button', ...(stickerOf(m.text) ? { style: `background-image:url(stickers/${stickerOf(m.text)}.webp)`, 'aria-label': plain(m.text) } : {}), onclick: () => (m.fail ? send(id, m) : m.gone || m.wait ? null : msgSheet(m, mine)) }, ...(m.gone ? ['Message deleted'] : isStk(m.text) ? [] : words(m.text))); if (!m.gone && ownOf(m.text)) { bub.setAttribute('aria-label', 'Sticker'); ownOn(bub, ownOf(m.text)); }
    out.push(el('div', { class: `msg ${mine ? 'mine' : ''} ${end ? 'end' : ''}` }, bub, m.fail ? el('small', { class: 'bad' }, 'Not sent. Tap to try again') : (end || m === mineSeen) && el('small', {}, m.wait ? 'Sending' : new Date(m.at).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) + (m === mineSeen ? ', seen' : ''))));
  });
  box.replaceChildren(...out); if (!stay || low) scrollTo(0, document.documentElement.scrollHeight);
}
async function older() { const id = C.who, l = C.msgs.get(id), d = await say('history', { id, before: l[0].id }); if (d.error) return tell(d); const tall = document.documentElement.scrollHeight, y = scrollY; l.unshift(...d.list); if (!d.more) C.more.delete(id); if (C.who !== id) return; drawTalk(true); scrollTo(0, y + document.documentElement.scrollHeight - tall); }
/** Shows the message at once. When it can not be sent it stays, and the server never takes the same one twice. */
async function send(id, m) {
  delete m.fail; m.wait = true; put(id, m); drawTalk(); const d = await say('send', { id, cid: m.cid, text: m.text }), f = person(id);
  if (d.error) { m.wait = false; m.fail = true; if (!d.lost) tell(d); } else { put(id, d.m); if (f) f.last = { id: d.m.id, mine: true, text: d.m.text.slice(0, 80), gone: false, at: d.m.at }; } if (C.who === id) drawTalk();
}
const sendText = (id, t) => send(id, { id: 0, by: C.me.id, cid: newId(), text: t, at: Date.now(), gone: false });
$('stkGo').append(ic('face')); $('stkGo').addEventListener('click', () => stickerSheet());
function sendNow() { const t = $('say').value.trim(), id = C.who; if (!t || !id || !C.me || !C.msgs.has(id)) return; $('say').value = ''; C.drafts.delete(id); grow(); $('say').focus(); sendText(id, t); }
function grow() { const s = $('say'); s.style.height = 'auto'; s.style.height = Math.min(144, s.scrollHeight + 2) + 'px'; }
$('say').addEventListener('input', () => { grow(); if (C.who && Date.now() - C.typed > 3000 && $('say').value) { C.typed = Date.now(); say('typing', { id: C.who }); } });
// keep the keyboard open: the button does not take the focus
$('sayGo').addEventListener('pointerdown', (e) => e.preventDefault()); $('sayGo').addEventListener('click', sendNow);
function msgSheet(m, mine) {
  sheet(mine ? 'Your message' : 'Message', el('p', { class: 'quote' }, plain(m.text).slice(0, 300)), el('div', { class: 'form' }, !isStk(m.text) && btn('Copy', () => { toast(Q.copy(m.text) ? 'Copied' : 'That did not work'); $('sheet').close(); }),
    mine ? btn('Delete for both', async () => { const d = await say('erase', { m: m.id }); if (d.error) return tell(d); m.gone = true; m.text = ''; const f = person(C.who); if (f && f.last && f.last.id === m.id) { f.last.gone = true; f.last.text = ''; } $('sheet').close(); drawTalk(true); }, 'bad') : btn('Report this message', () => reportSheet(C.who, m), 'bad')));
}
function reportSheet(id, m) { const t = el('textarea', { rows: 3, maxLength: 300, placeholder: 'What is wrong?', 'aria-label': 'What is wrong?' }); sheet('Report', el('p', { class: 'lead' }, m ? 'Our team then sees this message, also when it is deleted later.' : 'Our team then looks at this person.'), el('div', { class: 'form' }, t, btn('Send report', async () => { const d = await say('report', { id, ...(m ? { m: m.id } : {}), reason: t.value }); tell(d, 'Thank you. Our team looks at it'); if (!d.error) $('sheet').close(); }, 'blue'))); }
function whoSheet(f) {
  sheet(f.name, el('div', { class: 'app' }, avatar(f, f.state, true), el('div', {}, el('strong', {}, '@' + f.username), el('small', {}, f.doing || STATE[f.state]))), ...(f.status ? [el('p', { class: 'lead' }, f.status)] : []), ...(f.bio ? [el('p', { class: 'quote' }, f.bio)] : []), ...(f.plays ? [el('p', { class: 'mute' }, 'Plays ' + f.plays)] : []),
    el('div', { class: 'form' }, btn('Remove friend', () => sure('Remove this friend?', `You and ${f.name} can no longer send each other messages.`, 'Remove', async () => { const d = await say('remove', { id: f.id }); if (d.error) tell(d); else await home(); })), btn('Block', () => sure('Block this person?', `${f.name} can not find you, ask you or write to you any more. They do not get a message about it.`, 'Block', async () => { const d = await say('block', { id: f.id }); if (d.error) tell(d); else await home(); }), 'bad'), btn('Report', () => reportSheet(f.id), 'bad')));
}
