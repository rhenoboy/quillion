// Shared helpers for the GitHub workflows: talk to Discord with the bot token (a GitHub secret).
// Any error becomes a readable GitHub annotation (shown on the run page without opening the log).
const fail = (e) => { console.log(`::error::${String((e && e.message) || e).replace(/\r?\n/g, ' ').slice(0, 900)}`); process.exit(1); };
process.on('uncaughtException', fail);
process.on('unhandledRejection', fail);

import { toV2, withFiles, setV2Emojis } from './v2.mjs';

export const RED = 0xff2e4d, GREEN = 0x3ddc84, BLUE = 0x4f9bff, ORANGE = 0xf5a524, YELLOW = 0xfacc15, PURPLE = 0x8b7cff;
const API = 'https://discord.com/api/v10';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

export async function api(method, path, body, form) {
  // a message with an embed goes out as a panel in the calm style (discord/v2.mjs); if Discord refuses that, the classic one
  const msg = (method === 'POST' || method === 'PATCH') && /\/messages(\/\d+)?$/.test(path);
  let tryBody = body, tryForm = form;
  if (msg && body && body.embeds && body.embeds.length) tryBody = { ...toV2(body), ...(method === 'PATCH' ? { content: '', embeds: [] } : {}) };
  if (msg && form && form.get('payload_json')) {
    const p = JSON.parse(form.get('payload_json'));
    if (p.embeds && p.embeds.length) {
      const safe = (n) => String(n).replace(/[^\w.-]+/g, '_'); // the name Discord keeps, so attachment:// finds the file
      const q = { ...p, attachments: (p.attachments || []).map((x) => ({ ...x, filename: safe(x.filename) })) };
      tryForm = new FormData();
      for (const [k, v] of form.entries()) { if (k === 'payload_json') tryForm.append(k, JSON.stringify(withFiles(toV2(q), q.attachments))); else if (v instanceof Blob) tryForm.append(k, v, safe(v.name)); else tryForm.append(k, v); }
    }
  }
  for (let attempt = 0; attempt < 6; attempt++) {
    const headers = { Authorization: `Bot ${process.env.DISCORD_TOKEN}`, 'User-Agent': 'DiscordBot (https://github.com, 1.0) QuillionBot' };
    if (tryBody && !tryForm) headers['Content-Type'] = 'application/json';
    const res = await fetch(API + path, { method, headers, body: tryForm ?? (tryBody ? JSON.stringify(tryBody) : undefined) });
    if (res.status === 429) { const j = await res.json(); await sleep((j.retry_after || 1) * 1000 + 300); continue; }
    if (res.status === 400 && (tryBody !== body || tryForm !== form)) { console.log(`::warning title=Panel refused::${path} ${(await res.text()).slice(0, 300)}`); tryBody = body; tryForm = form; continue; }
    const text = await res.text();
    if (!res.ok) throw new Error(`${method} ${path} -> ${res.status} ${text}`);
    return text ? JSON.parse(text) : null;
  }
  throw new Error(`Rate limited: ${path}`);
}

/** The bot, its server and its channels (found by name, so emoji in names don't matter). */
export async function context() {
  if (!process.env.DISCORD_TOKEN) throw new Error('The DISCORD_TOKEN secret is missing (repo Settings > Secrets and variables > Actions).');
  const me = await api('GET', '/users/@me');
  const app = await api('GET', '/oauth2/applications/@me');
  try { const m = {}; for (const e of ((await api('GET', `/applications/${app.id}/emojis`)) || {}).items || []) if (e.name.startsWith('q_')) m[e.name.slice(2)] = { id: e.id, name: e.name }; setV2Emojis(m); } catch { } // our own icons
  const guilds = await api('GET', '/users/@me/guilds');
  if (!guilds.length) throw new Error(`The bot is in no server yet. Invite it: https://discord.com/oauth2/authorize?client_id=${app.id}&scope=bot%20applications.commands&permissions=8`);
  // newest server first (Discord ids grow over time), so a rebuilt server wins over a leftover one
  guilds.sort((a, b) => (BigInt(b.id) > BigInt(a.id) ? 1 : -1));
  const guild = await api('GET', `/guilds/${guilds[0].id}`);
  const ch = {}, forum = {};
  for (const c of await api('GET', `/guilds/${guild.id}/channels`)) {
    if (c.type !== 0 && c.type !== 15) continue; // text channels and forums
    if (/uid:\d+/.test(c.topic || '')) continue; // a ticket: "help-staff" of a member called staff is never our #staff
    for (const key of ['welcome', 'rules', 'announcements', 'downloads', 'changelog', 'general', 'help', 'bug-reports', 'ideas', 'setups', 'admin-panel', 'staff', 'open-source', 'tickets', 'new-members', 'ticket-logs', 'security-log', 'dont-type-here', 'roles', 'is-it-safe', 'why-quillion', 'plans', 'partners', 'partner-chat', 'giveaways', 'website', 'tiktok', 'beta-testers', 'plugins', 'plugin-lab', 'boosters', 'status'])
      if (c.name.toLowerCase().endsWith(key) && !ch[key]) { ch[key] = c.id; if (c.type === 15) forum[key] = true; }
  }
  const member = await api('GET', `/guilds/${guild.id}/members/${me.id}`);
  const role = guild.roles.find((r) => r.managed && member.roles.includes(r.id));
  const icon = guild.icon ? `https://cdn.discordapp.com/icons/${guild.id}/${guild.icon}.png?size=256` : null;
  return { me, app, guild, ch, forum, icon, role, L: (k) => (ch[k] ? `<#${ch[k]}>` : `#${k}`), footer: (extra) => ({ text: 'Quillion' + (extra ? `  •  ${extra}` : ''), icon_url: icon ?? undefined }) };
}

export const field = (name, value, inline = false) => ({ name, value, inline });

/** Deletes the owner's old plain-text posts that the bot's embeds replace (only posts that start with one of these headers). */
export async function removeOldPlainPosts(ctx, key, headers) {
  const id = ctx.ch[key];
  if (!id) return;
  for (const m of await api('GET', `/channels/${id}/messages?limit=50`)) {
    if (m.author.id !== ctx.guild.owner_id || m.type !== 0) continue;
    if (!headers.some((h) => m.content.startsWith(h))) continue;
    await api('DELETE', `/channels/${id}/messages/${m.id}`);
    console.log(`Removed old plain post in ${key}`);
    await sleep(400);
  }
}

export const botMessages = async (ctx, key) => (ctx.ch[key] ? (await api('GET', `/channels/${ctx.ch[key]}/messages?limit=50`)).filter((m) => m.author.id === ctx.me.id) : []);


/** Read-only channels block @everyone from posting - give the bot's own role the right to post there. */
export async function allowBotToPost(ctx, keys) {
  if (!ctx.role) return;
  const allow = String(1024 + 2048 + 8192 + 16384 + 32768 + 65536); // view, send, manage messages, embed links, attach files, read history
  for (const k of keys) {
    if (!ctx.ch[k]) continue;
    try { await api('PUT', `/channels/${ctx.ch[k]}/permissions/${ctx.role.id}`, { type: 0, allow, deny: '0' }); }
    catch { console.log(`(no right to change permissions in ${k} - fine if the bot may already post there)`); }
  }
}