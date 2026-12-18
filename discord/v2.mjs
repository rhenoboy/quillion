// Every message of the bot in the calm style (Discord "components v2"), used by the GitHub scripts and the Worker.
// toV2 turns the classic embed of a message into a panel; fromV2 reads such a panel back as an embed, so code that
// looks at old messages (giveaways, partners) works the same for both. The layout is fixed so it can be read back:
//   media gallery (the embed image) / text id 80 "## icon title" (+ thumbnail) / text id 81 description /
//   text id 100+n "**name**\nvalue" per field / text id 90 "-# footer" / text id 91 "-# <t:unix:f>" / buttons
export const V2 = 1 << 15, BRAND = 0x6cb6ff;
/** Every channel its own colour: the stripe of its panels and the background of its banner (tiktok/dcbanner.html). */
export const TINT = {
  welcome: 0x6cb6ff, rules: 0xf5b14c, roles: 0xa78bfa, members: 0x2dd4bf, announcements: 0xff8a4c, changelog: 0x38bdf8, giveaways: 0xfacc15, tiktok: 0xf472b6,
  downloads: 0x4ade80, beta: 0xa3e635, plugins: 0xc084fc, website: 0x60a5fa, safe: 0x34d399, source: 0x818cf8, help: 0x22d3ee, tickets: 0x7c9cff,
  bugs: 0xf87171, ideas: 0xfde047, setups: 0xe879f9, lab: 0xfb923c, boosters: 0xf9a8d4, partners: 0x8b9cf9, admin: 0x94a3b8, trap: 0xef4444,
  status: 0x6cb6ff, review: 0xc084fc,
};
/** The colour that goes with a banner address (…/dc/b/<name>.gif), or the brand blue. */
export const tintOf = (url) => { const m = String(url || '').match(/\/dc\/b\/([a-z]+)\.gif/); return (m && TINT[m[1]]) || BRAND; };
const ID = { title: 80, text: 81, footer: 90, time: 91, field: 100 };

// a leading emoji in a title becomes one of our own line icons (discord/icons); fromV2 puts the emoji back
export const ICON = {
  '📢': 'news', '🎉': 'gift', '🎁': 'gift', '🤝': 'partners', '📥': 'download', '📝': 'changelog', '🚀': 'rocket', '🧪': 'beta', '👋': 'bolt', '⚡': 'bolt',
  '✅': 'check', '⚠️': 'stop', '🔑': 'key', '💻': 'laptop', '💬': 'chat', '🐞': 'bug', '❓': 'help', '🎫': 'ticket', '⏹️': 'stop', '🔁': 'changelog',
  '🗑️': 'stop', '🔒': 'key', '🛡️': 'shield', '🌐': 'globe', '🎬': 'video', '📱': 'video', '💎': 'star', '👥': 'members', '⬇️': 'download', '🚩': 'stop',
  '📄': 'rules', '🛠️': 'lab', '🔔': 'bell', '🟢': 'check', '⚪': 'stop', '🧩': 'plugin', '❤️': 'heart', '🙌': 'heart', '📦': 'download', '🔧': 'lab',
  '🏆': 'star', '⭐': 'star', '🔗': 'link', '📸': 'setup', '💡': 'idea', '🎮': 'gamepad', '🎵': 'music', '👤': 'members',
};
// which emoji an icon stands for when a panel is read back (the first one in ICON, so 🎉 for gift)
const BACK = {}; for (const [e, k] of Object.entries(ICON)) if (!BACK[k]) BACK[k] = e;
let EM = {}; // icon name -> { id, name } of the bot's emoji
export const setV2Emojis = (m) => { EM = m || {}; };
export const v2Emojis = () => EM;
const icon = (k) => (EM[k] ? `<:${EM[k].name}:${EM[k].id}>` : '');

/** "🎉 Steam gift card" -> "<:q_gift:1> Steam gift card" (only when we have that icon). */
export function iconTitle(t) {
  const s = String(t || ''); const m = s.match(/^(\p{Extended_Pictographic}\uFE0F?(?:\u200D\p{Extended_Pictographic}\uFE0F?)*)\s*/u);
  if (!m) return s; const k = ICON[m[1]] || ICON[m[1].replace(/\uFE0F/g, '')];
  return k && EM[k] ? `${icon(k)} ${s.slice(m[0].length)}` : s; // no icon for it: the emoji stays
}
function plainTitle(t) { // back from the panel: the icon becomes its emoji again
  return String(t || '').replace(/^<:q_([a-z]+):\d+>\s*/, (all, k) => (BACK[k] ? BACK[k] + ' ' : ''));
}

/** A classic message body ({ content, embeds, components, flags }) as a components v2 body. Already v2? Left alone. */
export function toV2(body) {
  if (!body || (body.flags & V2) || !(body.embeds && body.embeds.length)) return body;
  const out = { ...body }, top = [];
  if (body.content) top.push({ type: 10, content: body.content });
  const rows = (body.components || []).filter((r) => r && r.type === 1);
  const boxes = body.embeds.map((e, n) => {
    const c = [];
    if (e.image && e.image.url) c.push({ type: 12, items: [{ media: { url: e.image.url } }] });
    if (e.title) {
      const t = { type: 10, id: ID.title + n * 1000, content: `## ${iconTitle(e.title)}` };
      c.push(e.thumbnail && e.thumbnail.url ? { type: 9, components: [t], accessory: { type: 11, media: { url: e.thumbnail.url } } } : t);
    }
    if (e.description) c.push({ type: 10, id: ID.text + n * 1000, content: e.description });
    if ((e.fields || []).length) {
      c.push({ type: 14, divider: true, spacing: 1 });
      e.fields.forEach((f, i) => c.push({ type: 10, id: ID.field + i + n * 1000, content: `**${iconTitle(f.name).trim()}**\n${f.value}` }));
    }
    const foot = e.footer && e.footer.text, when = e.timestamp && Date.parse(e.timestamp);
    if (foot || when) c.push({ type: 14, divider: true, spacing: 1 });
    if (foot) c.push({ type: 10, id: ID.footer + n * 1000, content: `-# ${foot}` });
    if (when) c.push({ type: 10, id: ID.time + n * 1000, content: `-# <t:${Math.floor(when / 1000)}:f>` });
    if (e.url && n === 0) c.push({ type: 1, components: [{ type: 2, style: 5, label: 'Open', url: e.url, emoji: EM.link ? { id: EM.link.id, name: EM.link.name } : undefined }] });
    if (n === body.embeds.length - 1) c.push(...rows.map((r) => ({ type: 1, components: r.components.map(withIcon) })));
    if (!c.length) c.push({ type: 10, content: '\u200b' });
    return { type: 17, accent_color: tintOf(e.image && e.image.url), components: c };
  });
  // "In my language" under every public message (not under answers only you see, and not when asked not to)
  if (!(body.flags & 64) && !body.noTranslate && boxes.length) boxes[boxes.length - 1].components.push(translateRow());
  out.components = [...top, ...boxes];
  delete out.embeds; delete out.content; delete out.noTranslate;
  out.flags = (body.flags || 0) | V2;
  return out;
}
/** Files sent with the message: a video or picture is shown in the panel, other files (exe, apk) as a file. */
export function withFiles(body, attachments) {
  if (!(body.flags & V2) || !(attachments || []).length) return body;
  const box = body.components.filter((c) => c.type === 17).pop(); if (!box) return body;
  const media = [], files = [];
  for (const a of attachments) (/\.(mp4|webm|mov|png|jpe?g|gif|webp)$/i.test(a.filename) ? media : files).push(a.filename);
  const at = box.components.findIndex((c) => c.type === 1); const add = [];
  if (media.length) add.push({ type: 12, items: media.map((f) => ({ media: { url: `attachment://${f}` } })) });
  for (const f of files) add.push({ type: 13, file: { url: `attachment://${f}` } });
  box.components.splice(at < 0 ? box.components.length : at, 0, ...add);
  return body;
}
export const translateRow = () => ({ type: 1, components: [{ type: 2, style: 2, custom_id: 'tr:msg', label: 'In my language', emoji: EM.globe ? { id: EM.globe.id, name: EM.globe.name } : undefined }] });
/** A button with an emoji: the emoji becomes our icon when we have one for it. */
function withIcon(b) {
  if (!b || !b.emoji || !b.emoji.name || b.emoji.id) return b;
  const k = ICON[b.emoji.name] || ICON[b.emoji.name.replace(/\uFE0F/g, '')];
  return k && EM[k] ? { ...b, emoji: { id: EM[k].id, name: EM[k].name } } : b;
}

/** The first embed of a message, also when the message is a panel made by toV2 (null when it has neither). */
export function embedOf(m) {
  if (!m) return null;
  if (m.embeds && m.embeds[0]) return m.embeds[0];
  if (!(m.flags & V2)) return null;
  const e = { fields: [] }; let found = false, gallery = null;
  const walk = (cs) => (cs || []).forEach((c) => {
    if (c.type === 12 && !gallery) gallery = c.items && c.items[0] && c.items[0].media && c.items[0].media.url;
    if (c.type === 9 && c.accessory && c.accessory.type === 11) e.thumbnail = { url: c.accessory.media.url };
    if (c.type === 10 && c.id >= 80 && c.id < 1000) {
      found = true;
      if (c.id === ID.title) e.title = plainTitle(c.content.replace(/^## /, ''));
      else if (c.id === ID.text) e.description = c.content;
      else if (c.id === ID.footer) e.footer = { text: c.content.replace(/^-# /, '') };
      else if (c.id === ID.time) { const s = c.content.match(/<t:(\d+)/); if (s) e.timestamp = new Date(+s[1] * 1000).toISOString(); }
      else if (c.id >= ID.field) { const [, name, value] = c.content.match(/^\*\*([\s\S]*?)\*\*\n([\s\S]*)$/) || [, '', c.content]; e.fields[c.id - ID.field] = { name: plainTitle(name), value }; }
    }
    walk(c.components); if (c.accessory) walk([c.accessory]);
  });
  walk(m.components);
  if (!found) return null;
  if (gallery) e.image = { url: gallery };
  e.fields = e.fields.filter(Boolean);
  return e;
}
