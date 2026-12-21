// Runs on every push: registers the slash commands, posts/updates the info embeds and writes channels.json for the Worker.
import { refreshPanel, lostVideo, sendable } from './refresh.mjs';
import { writeFileSync, readFileSync, existsSync, readdirSync } from 'node:fs';
import { api, context, field, removeOldPlainPosts, botMessages, allowBotToPost, RED, BLUE, GREEN, ORANGE, YELLOW, PURPLE } from './lib.mjs';
import { toV2, withFiles, translateRow } from './v2.mjs';
import { QUESTIONS, OLD_ROLES } from './lang.mjs';
import { infoPosts, browserNews, LAYOUT, art, BRAND, V2, SITE, panel, head, sep, sec, item, foot, btn, setEmojis } from './posts.mjs';

let ctx = await context();

// 0. names: one emoji per channel and category, always the same form ("👋｜welcome", "⚡ | START HERE"),
//    and our own line icons (discord/icons/*.png) as the bot's own emoji, used in every panel
const NAMES = {
  welcome: '👋', 'why-quillion': '💙', plans: '🗺️', rules: '📜', roles: '🎭', 'new-members': '🎉', announcements: '📢', changelog: '📝', giveaways: '🎁', tiktok: '🎬',
  downloads: '📥', plugins: '🧩', 'beta-testers': '🧪', website: '🌐', 'is-it-safe': '🛡️', 'open-source': '🔓', help: '❓', tickets: '🎫',
  'bug-reports': '🐞', general: '💬', setups: '📸', ideas: '💡', 'plugin-lab': '🛠️', boosters: '💎', partners: '🤝', 'partner-chat': '🔐',
  staff: '🔒', 'admin-panel': '🔑', 'ticket-logs': '📄', 'security-log': '🛡️', 'dont-type-here': '🚫', 'Quillion Talk': '🎙️', Gaming: '🎮', Chill: '🎧',
};
const CATS = { 'START HERE': '⚡', NEWS: '📢', QUILLION: '📦', SUPPORT: '🛟', COMMUNITY: '💬', PARTNERS: '🤝', VOICE: '🔊', TICKETS: '🎫', STAFF: '🔒', INFO: 'ℹ️' };
{
  const plain = (n) => n.replace(/^[^A-Za-z0-9]*[｜|]\s*/, '').replace(/^[^A-Za-z0-9#]+/, '').trim();
  const want = (c) => {
    const p = plain(c.name), up = p.toUpperCase();
    if (c.type === 4) return CATS[up] ? `${CATS[up]} | ${up}` : c.name;
    const m = p.match(/^(members|downloads)-(\d+)$/); if (m) return `${m[1] === 'members' ? '👥' : '⬇️'}｜${p}`; // the counters
    const e = NAMES[p]; if (!e) return c.name;
    return c.type === 2 ? `${e} | ${p}` : `${e}｜${p}`;
  };
  globalThis.fixNames = async () => {
    for (const c of await api('GET', `/guilds/${ctx.guild.id}/channels`)) {
      if (![0, 2, 4, 5, 13, 15].includes(c.type)) continue;
      const n = want(c); if (!n || n === c.name) continue;
      await api('PATCH', `/channels/${c.id}`, { name: n }); console.log(`Renamed "${c.name}" to "${n}".`);
    }
  };
  await fixNames();
  ctx = await context();
  const have = ((await api('GET', `/applications/${ctx.app.id}/emojis`)) || {}).items || [], EMO = {};
  for (const f of readdirSync(new URL('./icons/', import.meta.url)).filter((x) => x.endsWith('.png'))) {
    const key = f.slice(0, -4), name = `q_${key}`.replace(/[^A-Za-z0-9_]/g, '_');
    let e = have.find((x) => x.name === name);
    if (!e) { e = await api('POST', `/applications/${ctx.app.id}/emojis`, { name, image: 'data:image/png;base64,' + readFileSync(new URL(`./icons/${f}`, import.meta.url)).toString('base64') }); console.log(`Icon ${name} uploaded.`); }
    EMO[key] = { id: e.id, name };
  }
  setEmojis(EMO);
}
/** Puts a panel in a channel: updates our panel there, or replaces the old style post (the oldest embed of the bot). */
const V2_KEEP = 50; // a text the Worker fills in itself (the numbers on #website): kept as it is
const walk = (cs, f) => (cs || []).forEach((c) => { f(c); walk(c.components, f); if (c.accessory) f(c.accessory); });
async function putPanel(chId, components, nr = 0) { // nr: 0 is the first panel of the channel, 1 the one under it
  const mine = (await api('GET', `/channels/${chId}/messages?limit=50`)).filter((m) => m.author.id === ctx.me.id);
  const now = mine.filter((m) => m.flags & V2).reverse()[nr]; // oldest first
  if (now) {
    let kept; walk(now.components, (c) => { if (c.id === V2_KEEP && c.content) kept = c.content; });
    if (kept) walk(components, (c) => { if (c.id === V2_KEEP) c.content = kept; });
    await api('PATCH', `/channels/${chId}/messages/${now.id}`, { components, allowed_mentions: { parse: [] } }); return 'updated';
  }
  const old = !nr && mine.filter((m) => m.embeds.length).pop();
  if (old) await api('DELETE', `/channels/${chId}/messages/${old.id}`);
  await api('POST', `/channels/${chId}/messages`, { flags: V2, components, allowed_mentions: { parse: [] } }); return old ? 'replaced' : 'posted';
}

// 0. the #tickets channel: made once in the read-only INFO category (same permissions as that category)
if (!ctx.ch.tickets) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const info = all.find((c) => c.type === 4 && /info|start here/i.test(c.name));
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'tickets', type: 0, parent_id: info ? info.id : undefined,
    topic: 'Need the team privately? Click a button to open your own private ticket.',
    permission_overwrites: info ? info.permission_overwrites : [],
  });
  console.log('Made the #tickets channel.');
  ctx = await context();
}
// 0a. #ticket-logs: private (STAFF category) - the bot posts a PDF of every closed ticket there
if (!ctx.ch['ticket-logs']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const staffCat = all.find((c) => c.type === 4 && /staff/i.test(c.name));
  const staffChan = all.find((c) => c.id === ctx.ch.staff);
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'ticket-logs', type: 0, parent_id: staffCat ? staffCat.id : undefined,
    topic: 'A PDF of every closed ticket - only the team can see this.',
    permission_overwrites: (staffChan || staffCat || { permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: '0', deny: '1024' }] }).permission_overwrites,
  });
  console.log('Made the #ticket-logs channel.');
  ctx = await context();
}
// 0b. #new-members: Discord posts its "X joined" message there and the bot turns it into a custom welcome
if (!ctx.ch['new-members']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const info = all.find((c) => c.type === 4 && /info|start here/i.test(c.name));
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'new-members', type: 0, parent_id: info ? info.id : undefined,
    topic: 'Everyone who joins gets a welcome here. Say hi in general!',
    permission_overwrites: info ? info.permission_overwrites : [],
  });
  console.log('Made the #new-members channel.');
  ctx = await context();
}
{
  const flags = ctx.guild.system_channel_flags & ~1; // bit 1 = hide join messages: keep them on, the bot needs them
  if (ctx.guild.system_channel_id !== ctx.ch['new-members'] || flags !== ctx.guild.system_channel_flags) {
    await api('PATCH', `/guilds/${ctx.guild.id}`, { system_channel_id: ctx.ch['new-members'], system_channel_flags: flags });
    console.log('Join messages now go to #new-members.');
  }
}
// 0c. security: a private #security-log (STAFF) and the #dont-type-here trap channel (COMMUNITY, everyone can type)
async function ensureChannel(key, name, catTest, topic, copyFrom) {
  if (ctx.ch[key]) return;
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const cat = all.find((c) => c.type === 4 && catTest.test(c.name));
  const from = (copyFrom && all.find((c) => c.id === copyFrom)) || cat;
  await api('POST', `/guilds/${ctx.guild.id}/channels`, { name, type: 0, parent_id: cat ? cat.id : undefined, topic, permission_overwrites: from ? from.permission_overwrites : [] });
  console.log(`Made the #${key} channel.`);
  ctx = await context();
}
await ensureChannel('security-log', 'security-log', /staff/i, 'Raids, nukes, new accounts, AutoMod alerts and the trap channel - only the team can see this.', ctx.ch.staff);
await ensureChannel('dont-type-here', 'dont-type-here', /community/i, '⚠️ Do NOT type here. Anything posted here = automatic 5 hour mute and you lose access to the server for 5 hours.');

// 0f. #is-it-safe: why antivirus tools sometimes flag Quillion, and how to check it yourself
await ensureChannel('is-it-safe', 'is-it-safe', /quillion/i, 'Why a virus scanner can flag Quillion - and how to check it is safe yourself.');

// 0f2. #why-quillion: why Quillion was made, and what is coming
await ensureChannel('why-quillion', 'why-quillion', /info|start here/i, 'Why Quillion exists, and what is coming next.', ctx.ch.welcome);

// 0f3. #plans (team only): one plan per message. The Worker shows them in #why-quillion under "What is coming".
await ensureChannel('plans', 'plans', /staff/i, 'One plan per message: first line the name, then a short text. It shows in #why-quillion by itself. Delete a message to remove it.', ctx.ch.staff);
if (ctx.ch.plans && !(await api('GET', `/channels/${ctx.ch.plans}/messages?limit=50`)).some((m) => !(m.flags & V2) && m.content)) {
  // one plan per coming plugin, with its exact name: it leaves the list by itself once the plugin is online. Oldest first.
  for (const t of ["**Aim lab**\nA small aim trainer that looks at how you aim, gives advice for your sensitivity and the same feel in every game.","**Aim ready**\nMouse acceleration off, Windows pointer speed 1:1, and a test of how fast your mouse reports.","**Fortnite comp**\nFortnite in one click on the settings that competitive players use, and back to your own settings with one click.","**CS2 config**\nA CS2 autoexec with settings for more FPS and less delay, made and removed in one click.","**Roblox FPS**\nSets the Maximum Frame Rate of Roblox to what your screen can show, with the setting of Roblox itself.","**FiveM fix**\nClears the FiveM cache, the best known fix for stutters, crashes and long loading.","**Shader cleaner**\nClears the shader caches of NVIDIA, AMD, Intel and DirectX, for stutters after a driver update.","**Game mode+**\nWhile you play, your game goes first and apps in the background wait. Everything goes back after.","**Session stats**\nHow long you played each game, and your average FPS per session.","**Server picker**\nYour ping to the CS2 data centres, so you only play on servers with good ping."])
    await api('POST', `/channels/${ctx.ch.plans}/messages`, { content: t, allowed_mentions: { parse: [] } });
  console.log('plans: the first plans are in.');
}

// 0e. #roles: members pick or drop roles with buttons any time, plus an opt-in role for update pings
await ensureChannel('roles', 'roles', /info|start here/i, 'Click a button to get or remove a role.');
if (!ctx.guild.roles.some((r) => /update pings/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🔔 | Update pings', color: 0x3ddc84, hoist: false, mentionable: false, permissions: '0' });
  console.log('Made the Update pings role.');
  ctx = await context();
}

// 0i2. the Team role: people who help in tickets (no moderator rights). They see every ticket and get pinged when the AI calls the team.
{
  let team = ctx.guild.roles.find((r) => /\| *team$/i.test(r.name));
  if (!team) { team = await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🎫 | Team', color: 0x6cb6ff, hoist: true, mentionable: false, permissions: '0' }); console.log('Made the Team role.'); ctx = await context(); }
  const ALLOW = String(0x400 | 0x800 | 0x10000 | 0x8000 | 0x4000 | 0x40); // view, send, history, files, links, reactions
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`), cat = all.find((c) => c.type === 4 && /tickets/i.test(c.name));
  for (const c of cat ? all.filter((x) => x.id === cat.id || x.parent_id === cat.id) : []) {
    if ((c.permission_overwrites || []).some((o) => o.id === team.id)) continue;
    await api('PUT', `/channels/${c.id}/permissions/${team.id}`, { type: 0, allow: ALLOW, deny: '0' });
    console.log(`Team role can help in ${c.name}.`);
  }
}

// 0j. partnerships: a Partner role, a public #partners showcase (INFO, read-only) and a private #partner-chat
//     where partner reps and the team can talk. The Worker posts each partner in #partners from the admin panel.
if (!ctx.guild.roles.some((r) => /\| *partner$/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🤝 | Partner', color: 0x5865f2, hoist: true, mentionable: false, permissions: '0' });
  console.log('Made the Partner role.');
  ctx = await context();
}
await ensureChannel('partners', 'partners', /info|start here/i, 'Servers and projects Quillion works together with. Want to partner? Click the button in this channel.');
if (!ctx.ch['partner-chat']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const cat = all.find((c) => c.type === 4 && /community/i.test(c.name));
  const partner = ctx.guild.roles.find((r) => /\| *partner$/i.test(r.name));
  const team = ctx.guild.roles.filter((r) => /owner|moderator/i.test(r.name));
  const ALLOW = String(0x400 | 0x800 | 0x10000 | 0x8000 | 0x4000 | 0x40);
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'partner-chat', type: 0, parent_id: cat ? cat.id : undefined,
    topic: 'Private chat for our partners and the Quillion team - shoutouts, giveaways, plans.',
    permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: '0', deny: '1024' }, ...[partner, ...team].filter(Boolean).map((r) => ({ id: r.id, type: 0, allow: ALLOW, deny: '0' }))],
  });
  console.log('Made the #partner-chat channel.');
  ctx = await context();
}

// 0k. giveaways: #giveaways (COMMUNITY) where members can only react (🎉 = join), and an opt-in Giveaway pings role
if (!ctx.ch.giveaways) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const cat = all.find((c) => c.type === 4 && /community/i.test(c.name));
  // everyone: see + react, but not type (0x800 send, 0x800000000 / 0x4000000000 threads)
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'giveaways', type: 0, parent_id: cat ? cat.id : undefined, topic: 'Click 🎉 under a giveaway to join. Winners are drawn by the bot when the time is up.',
    permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: String(0x400 | 0x40 | 0x10000), deny: String(0x800n | 0x800000000n | 0x4000000000n) }],
  });
  console.log('Made the #giveaways channel.');
  ctx = await context();
}
if (!ctx.guild.roles.some((r) => /giveaway pings/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🎉 | Giveaway pings', color: 0xfacc15, hoist: false, mentionable: false, permissions: '0' });
  console.log('Made the Giveaway pings role.');
  ctx = await context();
}

// 0l. #website: the Quillion website, kept up to date by the Worker (newest version, downloads, members)
await ensureChannel('website', 'website', /info|start here/i, 'Our website: https://quillion-optimizer.pages.dev - features, screenshots, the full changelog and the download.');

// 0m. #tiktok: every new Quillion TikTok (posted from the admin panel), read-only
// 0q. #status: a coloured dot shows if the owner is online (the Worker updates it every minute, see discord/status.mjs)
await ensureChannel('status', '🟢｜status', /info|start here/i, 'Is the team online? Green: online. Orange: back soon. Red: offline. Updates by itself.');

await ensureChannel('tiktok', 'tiktok', /info|start here/i, 'Every new Quillion TikTok - follow us: https://www.tiktok.com/@quillion_optemizer');

// 0p. plugins: #plugins (QUILLION, read-only) lists the official plugins, #plugin-lab (COMMUNITY) is where people make
//     them together. Members may not upload files there: a .qln runs as administrator, so plugins are shared as a GitHub link.
//     The panel says which Quillion has them (Beta testers get a new version one day early).
{
  await ensureChannel('plugins', 'plugins', /^\W*\|?\s*quillion$/i, 'Official Quillion plugins: add only the parts you want. In Quillion, click Plugins.');
  if (!ctx.ch['plugin-lab']) {
    const all = await api('GET', `/guilds/${ctx.guild.id}/channels`), cat = all.find((c) => c.type === 4 && /\bcommunity\b/i.test(c.name));
    await api('POST', `/guilds/${ctx.guild.id}/channels`, {
      name: 'plugin-lab', type: 0, parent_id: cat ? cat.id : undefined, rate_limit_per_user: 10,
      topic: 'Make Quillion plugins together: ideas, questions and help. No files: share a GitHub link.',
      permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: '0', deny: String(0x8000) }], // no attachments
    });
    console.log('Made the #plugin-lab channel.'); ctx = await context();
  }
}

// 0o. #beta-testers: private. New versions are here one day before everyone gets them (discord/beta.mjs)
if (!ctx.guild.roles.some((r) => /beta tester/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🧪 | Beta tester', color: 0x35d07f, hoist: false, mentionable: false, permissions: '0' });
  console.log('Made the Beta tester role.'); ctx = await context();
}
if (!ctx.ch['beta-testers']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`), cat = all.find((c) => c.type === 4 && /^\W*\|?\s*quillion$/i.test(c.name)), can = String(0x400 | 0x800 | 0x10000 | 0x8000 | 0x4000 | 0x40);
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: 'beta-testers', type: 0, parent_id: cat ? cat.id : undefined, topic: 'Only for Beta testers: new versions one day early, for Windows and Android.',
    permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: '0', deny: '1024' }, ...ctx.guild.roles.filter((r) => /beta tester|owner|moderator/i.test(r.name)).map((r) => ({ id: r.id, type: 0, allow: can, deny: '0' })), ...(ctx.role ? [{ id: ctx.role.id, type: 0, allow: String(Number(can) | 0x2000), deny: '0' }] : [])],
  });
  console.log('Made the #beta-testers channel.'); ctx = await context();
}

{ // the topic said two days before 19 December 2026
  const c = (await api('GET', `/guilds/${ctx.guild.id}/channels`)).find((x) => x.id === ctx.ch['beta-testers']);
  if (c && /two days early/.test(c.topic || '')) await api('PATCH', `/channels/${c.id}`, { topic: c.topic.replace('two days early', 'one day early') });
}

// 0i. download counter: a read-only text channel whose name is the total ("⬇️｜downloads-123"), kept up to date by the Worker.
// (A locked voice channel can't be an onboarding default, so new members would not see it.)
{
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  for (const old of all.filter((c) => c.type === 2 && c.name.startsWith('⬇️'))) { await api('DELETE', `/channels/${old.id}`); console.log('Removed the old voice counter.'); }
  if (!all.some((c) => c.type === 0 && /(^|｜)downloads-\d+$/.test(c.name))) {
    const info = all.find((c) => c.type === 4 && /info|start here/i.test(c.name));
    let total = 0;
    try {
      const rels = await (await fetch(`https://api.github.com/repos/${process.env.GITHUB_REPOSITORY || 'rhenoboy/quillion'}/releases?per_page=100`, { headers: { 'User-Agent': 'quillion-bot' } })).json();
      total = rels.reduce((n, r) => n + (r.assets || []).reduce((m, a) => m + (a.download_count || 0), 0), 0);
    } catch { }
    const made = await api('POST', `/guilds/${ctx.guild.id}/channels`, { name: `⬇️｜downloads-${total}`, type: 0, parent_id: info ? info.id : undefined, position: 0,
      topic: 'The name of this channel is the live number of Quillion downloads (PC + Android), updated every 10 minutes.', permission_overwrites: info ? info.permission_overwrites : [] });
    await api('POST', `/channels/${made.id}/messages`, { embeds: [{ title: '⬇️  Live download counter', color: 0x3ddc84,
      description: 'The **name of this channel** shows how many times Quillion has been downloaded - PC and Android together.\nIt updates by itself every 10 minutes. Thank you for every download! ❤️' }] });
    console.log('Made the download counter.');
    ctx = await context();
  }
}

// 0j. member counter: a read-only channel right under #dont-type-here ("👥｜members-12"), kept up to date by the Worker.
try {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  if (!all.some((c) => c.type === 0 && /(^|｜)members-\d+$/.test(c.name))) {
    const list = await api('GET', `/guilds/${ctx.guild.id}/members?limit=1000`);
    const total = list.filter((m) => !m.user.bot && (!m.premium_since || m.user.id === ctx.guild.owner_id)).length;
    const trap = all.find((c) => c.id === ctx.ch['dont-type-here']), info = all.find((c) => c.type === 4 && /info|start here/i.test(c.name));
    const made = await api('POST', `/guilds/${ctx.guild.id}/channels`, { name: `👥｜members-${total}`, type: 0, parent_id: (trap && trap.parent_id) || undefined,
      topic: 'The name of this channel is the live member counter, updated every 5 minutes.', permission_overwrites: info ? info.permission_overwrites : [] });
    // right after the trap channel: renumber the channels that share its place
    const same = all.filter((c) => c.type === 0 && trap && c.parent_id === trap.parent_id).sort((a, b) => a.position - b.position || (BigInt(a.id) > BigInt(b.id) ? 1 : -1)).map((c) => c.id);
    same.splice(same.indexOf(trap && trap.id) + 1, 0, made.id);
    await api('PATCH', `/guilds/${ctx.guild.id}/channels`, same.map((id, position) => ({ id, position })));
    await api('POST', `/channels/${made.id}/messages`, { flags: 4096, embeds: [{ title: '👥  Live member counter', color: 0xa48bfa,
      description: 'The **name of this channel** shows how big the Quillion community is.\nIt updates by itself every few minutes. Bring a friend: **discord.gg/quillion** ❤️' }] });
    console.log(`Made the member counter: ${total}.`);
    ctx = await context();
  }
} catch (e) { console.log(`::warning title=Member counter::${e.message.slice(0, 250)}`); }

// 0g. voice: a VOICE category with a few calls anyone can join
{
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  let cat = all.find((c) => c.type === 4 && /voice/i.test(c.name));
  if (!cat) { cat = await api('POST', `/guilds/${ctx.guild.id}/channels`, { name: '🔊 | VOICE', type: 4 }); console.log('Made the VOICE category.'); }
  for (const [name, limit] of [['🎙️ | Quillion Talk', 0], ['🎮 | Gaming', 0], ['🎧 | Chill', 0]]) {
    if (all.some((c) => c.type === 2 && c.name === name)) continue;
    await api('POST', `/guilds/${ctx.guild.id}/channels`, { name, type: 2, parent_id: cat.id, user_limit: limit, bitrate: 64000 });
    console.log(`Made the voice channel ${name}.`);
  }
}

// 0n. the order of the server (LAYOUT in posts.mjs). Runs once, when the START HERE category does not exist yet, so what
// the owner moves by hand later stays. Channels keep their own permissions, messages and ids.
{
  const g = ctx.guild.id; let all = await api('GET', `/guilds/${g}/channels`);
  if (!all.some((c) => c.type === 4 && /start here/i.test(c.name))) try {
    const order = [], find = (key) => all.find((c) => c.type !== 4 && c.type !== 2 && (c.id === ctx.ch[key] || c.name.toLowerCase().endsWith(key)));
    for (const [name, test] of LAYOUT) {
      let cat = all.find((c) => c.type === 4 && test.test(c.name));
      if (!cat) cat = await api('POST', `/guilds/${g}/channels`, { name, type: 4 });
      else if (cat.name !== name) await api('PATCH', `/channels/${cat.id}`, { name });
      order.push(cat.id);
    }
    for (const [n, [, , keys]] of LAYOUT.entries()) {
      const ids = [];
      for (const k of keys) {
        const [key, name] = Array.isArray(k) ? k : [k], c = find(key);
        if (!c) { console.log(`No ${key} channel to move`); continue; }
        const body = {}; if (c.parent_id !== order[n]) { body.parent_id = order[n]; body.permission_overwrites = c.permission_overwrites; } if (name && c.name !== name) body.name = name;
        if (Object.keys(body).length) await api('PATCH', `/channels/${c.id}`, body);
        ids.push(c.id);
      }
      await api('PATCH', `/guilds/${g}/channels`, ids.map((id, position) => ({ id, position })));
    }
    // the two counters and the trap stay at the very top; voice, staff and tickets go to the bottom
    all = await api('GET', `/guilds/${g}/channels`);
    const counter = all.find((c) => c.type === 0 && /(^|｜)downloads-\d+$/.test(c.name)); if (counter && counter.parent_id) await api('PATCH', `/channels/${counter.id}`, { parent_id: null, permission_overwrites: counter.permission_overwrites });
    const top = [find('dont-type-here'), all.find((c) => c.type === 0 && /(^|｜)members-\d+$/.test(c.name)), counter].filter(Boolean);
    await api('PATCH', `/guilds/${g}/channels`, top.map((c, position) => ({ id: c.id, position })));
    const rest = all.filter((c) => c.type === 4 && !order.includes(c.id)).sort((a, b) => a.position - b.position).map((c) => c.id);
    await api('PATCH', `/guilds/${g}/channels`, [...order, ...rest].map((id, position) => ({ id, position })));
    console.log('The server has its new order.'); ctx = await context();
  } catch (e) { console.log(`::warning title=Server order::${e.message.slice(0, 250)}`); }
}

// 0h. onboarding: channels made after onboarding was set up are hidden for members who did onboarding,
// unless they are a default channel - so every public channel is added to the defaults
try {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const isPublic = (c) => {
    const own = (c.permission_overwrites || []).find((o) => o.id === ctx.guild.id);
    const parent = all.find((p) => p.id === c.parent_id);
    const ow = own || (parent && (parent.permission_overwrites || []).find((o) => o.id === ctx.guild.id));
    return !(ow && (BigInt(ow.deny) & 1024n));
  };
  const ob = await api('GET', `/guilds/${ctx.guild.id}/onboarding`);
  const want = all.filter((c) => [0, 2, 5, 15].includes(c.type) && isPublic(c)).map((c) => c.id);
  const missing = want.filter((id) => !ob.default_channel_ids.includes(id));
  if (ob.enabled && missing.length) {
    await api('PUT', `/guilds/${ctx.guild.id}/onboarding`, { default_channel_ids: [...ob.default_channel_ids, ...missing] });
    console.log(`Onboarding: ${missing.length} new channel(s) are now visible to everyone.`);
  }
} catch (e) { console.log(`::warning::Could not update the onboarding channels: ${e.message}`); }

// 0r. two questions when you join: where you are from (a role per country) and if you want to read in your language.
//     The "In my language" button translates to the language of your country (discord/lang.mjs). Questions of the owner stay.
try {
  let roles = (await api('GET', `/guilds/${ctx.guild.id}`)).roles;
  for (const [old, now] of Object.entries(OLD_ROLES)) {
    const r = roles.find((x) => x.name === old); if (!r) continue;
    if (now && !roles.some((x) => x.name === now)) { await api('PATCH', `/guilds/${ctx.guild.id}/roles/${r.id}`, { name: now }); r.name = now; console.log(`Role ${old} is now ${now}.`); continue; }
    const members = await api('GET', `/guilds/${ctx.guild.id}/members?limit=1000`);
    if (!members.some((m) => m.roles.includes(r.id))) { await api('DELETE', `/guilds/${ctx.guild.id}/roles/${r.id}`); roles = roles.filter((x) => x.id !== r.id); console.log(`Role ${old} removed (nobody had it).`); }
  }
  const roleId = async (name) => {
    let r = roles.find((x) => x.name === name);
    if (!r) { r = await api('POST', `/guilds/${ctx.guild.id}/roles`, { name, permissions: '0', hoist: false, mentionable: false }); roles.push(r); console.log(`Made the role ${name}.`); }
    return r.id;
  };
  const ob = await api('GET', `/guilds/${ctx.guild.id}/onboarding`), ours = Object.values(QUESTIONS).map((q) => q.title);
  let n = BigInt(Date.now() - 1420070400000) << 22n; const newId = () => String(n++); // a new id for Discord, in the form it uses
  const flat = (o) => ({ id: o.id, title: o.title, description: o.description || null, role_ids: o.role_ids || [], channel_ids: o.channel_ids || [],
    emoji_id: (o.emoji && o.emoji.id) || null, emoji_name: (o.emoji && o.emoji.name) || null, emoji_animated: !!(o.emoji && o.emoji.animated) });
  const keep = (ob.prompts || []).filter((q) => !ours.includes(q.title)).map((q) => ({ id: q.id, type: q.type, title: q.title, single_select: q.single_select, required: q.required, in_onboarding: q.in_onboarding, options: q.options.map(flat) }));
  const mine = [];
  for (const q of Object.values(QUESTIONS)) {
    const old = (ob.prompts || []).find((x) => x.title === q.title), options = [];
    for (const o of q.options) {
      const was = old && old.options.find((x) => x.title === o.title);
      options.push({ id: was ? was.id : newId(), title: o.title, description: o.description || null, role_ids: [await roleId(o.role)], channel_ids: [], emoji_id: null, emoji_name: o.emoji, emoji_animated: false });
    }
    mine.push({ id: old ? old.id : newId(), type: 0, title: q.title, single_select: true, required: false, in_onboarding: true, options });
  }
  const before = JSON.stringify((ob.prompts || []).filter((q) => ours.includes(q.title)).map((q) => [q.title, q.options.map((o) => [o.title, o.role_ids])]));
  const after = JSON.stringify(mine.map((q) => [q.title, q.options.map((o) => [o.title, o.role_ids])]));
  if (before !== after) { await api('PUT', `/guilds/${ctx.guild.id}/onboarding`, { prompts: [...keep, ...mine] }); console.log('Onboarding: the country and language questions are set.'); }
} catch (e) { console.log(`::warning title=Onboarding questions::${e.message.slice(0, 300)}`); }

// 0d. Discord's own protection: verification + media filter, and AutoMod rules that block instantly
{
  const want = {};
  if (ctx.guild.verification_level < 2) want.verification_level = 2; // Medium: verified email + account older than 5 minutes
  if (ctx.guild.explicit_content_filter < 2) want.explicit_content_filter = 2; // scan media from everyone
  if (Object.keys(want).length) { await api('PATCH', `/guilds/${ctx.guild.id}`, want); console.log('Safety settings:', JSON.stringify(want)); }
  const roles = ctx.guild.roles.filter((r) => /owner|moderator/i.test(r.name)).map((r) => r.id);
  const alert = ctx.ch['security-log'] ? [{ type: 2, metadata: { channel_id: ctx.ch['security-log'] } }] : [];
  const block = (msg) => ({ type: 1, metadata: { custom_message: msg } });
  const rules = [
    { name: 'Quillion: spam', trigger_type: 3, actions: [block('That looks like spam - your message was blocked.'), ...alert] },
    { name: 'Quillion: mention spam', trigger_type: 5, trigger_metadata: { mention_total_limit: 5, mention_raid_protection_enabled: true }, actions: [block('Too many mentions in one message.'), ...alert, { type: 3, metadata: { duration_seconds: 3600 } }] },
    { name: 'Quillion: invite & scam links', trigger_type: 1, trigger_metadata: { regex_patterns: [
      'discord(?:app)?\\.(?:gg|io|me|com/invite)/[a-zA-Z0-9-]+',
      '(?:free|gift|claim)[ -]?(?:discord[ -]?)?nitro',
      'steam[ -]?(?:gift|community)\\.(?:ru|co|ga|gq|cf|tk)',
    ] }, actions: [block('Invite and scam links are not allowed here.'), ...alert, { type: 3, metadata: { duration_seconds: 600 } }] },
  ];
  const have = await api('GET', `/guilds/${ctx.guild.id}/auto-moderation/rules`);
  for (const r of rules) {
    const body = { ...r, event_type: 1, enabled: true, exempt_roles: roles };
    if (r.trigger_type === 1) body.exempt_channels = [ctx.ch.partners, ctx.ch['partner-chat'], ...(await api('GET', `/guilds/${ctx.guild.id}/channels`)).filter((c) => c.type === 4 && /tickets/i.test(c.name)).map((c) => c.id)].filter(Boolean);
    const old = have.find((h) => h.name === r.name);
    // spam and mention spam may exist only once: if Discord's own rule (from the Community setup) is there, it already does the job
    if (!old && r.trigger_type !== 1 && have.some((h) => h.trigger_type === r.trigger_type)) { console.log(`AutoMod: ${r.name} - Discord's own rule is already active`); continue; }
    try {
      if (old) await api('PATCH', `/guilds/${ctx.guild.id}/auto-moderation/rules/${old.id}`, body);
      else await api('POST', `/guilds/${ctx.guild.id}/auto-moderation/rules`, body);
      console.log(`AutoMod: ${r.name} ${old ? 'updated' : 'made'}`);
    } catch (e) { console.log(`::warning::AutoMod rule "${r.name}" failed: ${e.message}`); }
  }
}

const { L, footer, icon } = ctx;
const REPO = process.env.GITHUB_REPOSITORY || 'rhenoboy/quillion', REPO_URL = `https://github.com/${REPO}`;
const BUG = '```\nWhat happened:\nWhat I expected:\nSteps to make it happen again:\nQuillion version:   (bottom right in the app)\nWindows version:\n```';

// 1. slash commands (answered by the Cloudflare Worker)
await api('PUT', `/applications/${ctx.app.id}/guilds/${ctx.guild.id}/commands`, [
  { name: 'download', description: 'Get the newest version of Quillion' },
  { name: 'version', description: 'Which Quillion version is the newest?' },
  { name: 'help', description: 'How to get help with Quillion' },
  { name: 'bug', description: 'Get the bug report template' },
  { name: 'Translate', type: 3 }, // right-click a message, Apps, Translate: only you see it, in the language of your country
]);
console.log('Slash commands registered.');

// 2. the info post of every channel: see posts.mjs
// the official plugins, from plugins/<id>/plugin.json
const PLUGINS = (await import('node:fs')).readdirSync('plugins', { withFileTypes: true }).filter((d) => d.isDirectory() && existsSync(`plugins/${d.name}/plugin.json`))
  .map((d) => JSON.parse(readFileSync(`plugins/${d.name}/plugin.json`, 'utf8'))).sort((a, b) => a.group.localeCompare(b.group) || a.name.localeCompare(b.name));
const { wears } = await import('./tagcheck.mjs'); // plugins of members: only while they wear the QLN tag
for (let k = PLUGINS.length - 1; k >= 0; k--) if (!(await wears(PLUGINS[k].maker))) { console.log(`${PLUGINS[k].name} is not shown: its maker does not wear the tag.`); PLUGINS.splice(k, 1); }
const SOON = existsSync('plugins/soon.json') ? JSON.parse(readFileSync('plugins/soon.json', 'utf8')) : []; // plugins that are coming
const U = (k) => (ctx.ch[k] ? `https://discord.com/channels/${ctx.guild.id}/${ctx.ch[k]}` : SITE);
const posts = infoPosts({ L, U, REPO, REPO_URL, PLUGINS, SOON });

await allowBotToPost(ctx, posts.map((p) => p[0]).filter((k) => !ctx.forum[k]).concat(['downloads', 'changelog', 'announcements', 'status']));
// the admin panel (private channel for Owner + Moderators): one button that opens our own page, see "web panel" in worker/src/index.js
posts.push(['admin-panel', panel('admin',
  head('Admin panel', 'Everything for the team in one place, on our own page.'), sep(),
  item('members', 'Members', 'Mute, ban or hide someone.'), item('news', 'Posts', 'News, giveaways, partners and TikToks.'), item('shield', 'Server', 'Raid mode, numbers, open bugs and top ideas.'),
  sep(), sec('key', 'Open the panel', 'You get a link that only works for you, for 3 minutes. Need it again later? Just click again.', btn('ap:open', 'Open panel', 'key', 1)),
  foot('Only the Owner and Moderators can get in.')), []]);

for (const [key, components, oldHeaders, second] of posts) {
  if (!ctx.ch[key]) { console.log(`No ${key} channel - skipped`); continue; }
  if (ctx.forum[key]) { console.log(`${key} is a forum - its rules live in the forum guidelines`); continue; }
  await removeOldPlainPosts(ctx, key, oldHeaders);
  console.log(`${key}: ${await putPanel(ctx.ch[key], components)}`);
  if (second) console.log(`${key}, second panel: ${await putPanel(ctx.ch[key], second, 1)}`);
  // #plugins had a second panel for one evening (20 December 2026): all plugins are in one again
  if (key === 'plugins') for (const x of (await api('GET', `/channels/${ctx.ch[key]}/messages?limit=50`)).filter((y) => y.author.id === ctx.me.id && y.flags & V2).reverse().slice(1))
    if (JSON.stringify(x.components).includes('### Apps and more')) { await api('DELETE', `/channels/${ctx.ch[key]}/messages/${x.id}`); console.log('plugins: the second panel is gone'); }
}

// 2b. the two counters and the newest download + changelog post get their logo too
{
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const counters = [[/(^|｜)members-\d+$/, panel('members', head('Live member counter', 'The name of this channel shows how big our community is. It updates by itself.'), foot('Invite your friends: discord.gg/quillion'))],
    [/(^|｜)downloads-\d+$/, panel('downloads', head('Live download counter', 'The name of this channel shows how often Quillion was downloaded, on PC and Android together. It updates by itself.'), foot('Thank you for every download.'))]];
  for (const [test, components] of counters) {
    const c = all.find((x) => x.type === 0 && test.test(x.name)); if (!c) continue;
    console.log(`counter ${c.name}: ${await putPanel(c.id, components)}`);
  }
  for (const key of ['downloads', 'changelog']) {
    const m = (await botMessages(ctx, key)).find((x) => x.embeds.length); if (!m || (m.embeds[0].image && m.embeds[0].image.url === art(key).url)) continue;
    const { title, description, url, timestamp, fields, footer: f } = m.embeds[0];
    await api('PATCH', `/channels/${ctx.ch[key]}/messages/${m.id}`, { embeds: [{ title, description, url, timestamp, fields, footer: f && { text: f.text, icon_url: f.icon_url }, color: BRAND, image: art(key) }] });
    console.log(`${key}: logo added`);
  }
}

await fixNames(); // channels made in this run get their emoji too

// 2c. every older message of the bot in the calm style too (news, releases, giveaways, partners, tickets...).
//     Reactions stay, so giveaway entries are kept. A message with a link preview (a TikTok) stays as it is: a panel can't show one.
{
  const banners = new Set(readdirSync(new URL('../site/dc/b/', import.meta.url)).filter((f) => f.endsWith('.gif')).map((f) => f.slice(0, -4)));
  let done = 0, kept = 0, why = '';
  for (const c of (await api('GET', `/guilds/${ctx.guild.id}/channels`)).filter((x) => x.type === 0 || x.type === 5)) {
    let msgs; try { msgs = await api('GET', `/channels/${c.id}/messages?limit=100`); } catch { continue; }
    const ticket = /uid:\d+/.test(c.topic || '') || c.id === ctx.ch.status; // tickets and #status: the Worker keeps those panels
    for (const m of msgs) {
      // an older panel gets what is new: the "In my language" button, the newest banner and the colour of its channel
      // (not in tickets: the Worker rebuilds those panels; not with files: Discord does not take them back)
      if (m.author.id === ctx.me.id && (m.flags & V2) && !ticket && !JSON.stringify(m.components).includes('"type":13') && m.components.some((x) => x.type === 17)) {
        const comps = refreshPanel(m.components, translateRow); if (!comps) continue; // nothing new for this one
        try { await api('PATCH', `/channels/${c.id}/messages/${m.id}`, { components: comps, allowed_mentions: { parse: [] } }); done++; } catch (e) { kept++; why = why || e.message.slice(0, 200); }
        continue;
      }
      if (m.author.id !== ctx.me.id || (m.flags & V2) || !(m.embeds && m.embeds.length) || m.embeds.some((e) => e.type && e.type !== 'rich')) continue;
      const embeds = m.embeds.map((e) => {
        const x = { title: e.title, description: e.description, url: e.url, timestamp: e.timestamp, fields: e.fields, footer: e.footer && { text: e.footer.text }, thumbnail: e.thumbnail && { url: e.thumbnail.url } };
        const img = e.image && e.image.url, old = img && img.match(/\/dc\/(?:b\/)?([a-z]+)\.(gif|png)/);
        if (old) { if (banners.has(old[1])) x.image = art(old[1]); } else if (img) x.image = { url: img };
        return x;
      });
      // its files (a video, the installer) are sent again with it, so the panel can show them (an old file can't be pointed at)
      const safe = (n) => String(n).replace(/[^\w.-]+/g, '_'), files = (m.attachments || []).map((x, id) => ({ id, filename: safe(x.filename), url: x.url }));
      const body = withFiles(toV2({ content: m.content, embeds, components: m.components, flags: m.flags & 4096 }), files);
      try {
        if (!files.length) await api('PATCH', `/channels/${c.id}/messages/${m.id}`, { ...body, content: '', embeds: [] });
        else {
          const form = new FormData();
          form.append('payload_json', JSON.stringify({ ...body, content: '', embeds: [], attachments: files.map(({ id, filename }) => ({ id, filename })) }));
          for (const f of files) form.append(`files[${f.id}]`, new Blob([await (await fetch(f.url)).arrayBuffer()]), f.filename);
          await api('PATCH', `/channels/${c.id}/messages/${m.id}`, null, form);
        }
        done++;
      } catch (e) { kept++; why = why || e.message.slice(0, 200); }
    }
  }
  console.log(`::notice title=Older messages::${done} now in the new style${kept ? `, ${kept} could not change (${why})` : ''}.`);
}

// 2d. one post about Quillion Browser (19 December 2026), without a ping. Only once, and never again after that week
if (ctx.ch.announcements && Date.now() < Date.parse('2026-12-27')) {
  const there = (await api('GET', `/channels/${ctx.ch.announcements}/messages?limit=100`)).some((m) => m.author.id === ctx.me.id && JSON.stringify(m.components || []).includes('Quillion Browser'));
  if (!there) { await api('POST', `/channels/${ctx.ch.announcements}/messages`, { flags: V2 | 4096, components: browserNews(), allowed_mentions: { parse: [] } }); console.log('::notice title=Quillion Browser::posted in announcements'); }
}

// 3. channel ids for the Worker (it can't ask Discord itself)
writeFileSync(new URL('./channels.json', import.meta.url), JSON.stringify({ guild: ctx.guild.id, icon, channels: ctx.ch }, null, 2) + '\n');
console.log('channels.json written.');

// run after invite

// 3b. a changelog whose video is gone gets it again (older runs of this file sent such a post back without its video)
{
  const said = [];
  for (const m of await botMessages(ctx, 'changelog')) {
    const it = lostVideo(m.components), ver = it && JSON.stringify(m.components).match(/Quillion v(\d+\.\d+\.\d+)/);
    const small = ver && new URL(`../site/video/v${ver[1]}-small.mp4`, import.meta.url); if (!small || !existsSync(small)) continue;
    const there = it.media.attachment_id && it.media.url && await fetch(it.media.url, { headers: { Range: 'bytes=0-99' } }).then((r) => r.ok, () => false); if (there) continue;
    const name = `Quillion-v${ver[1]}-before-after.mp4`, form = new FormData(); it.media = { url: `attachment://${name}` };
    form.append('payload_json', JSON.stringify({ components: sendable(m.components), attachments: [{ id: 0, filename: name }], allowed_mentions: { parse: [] } }));
    form.append('files[0]', new Blob([readFileSync(small)], { type: 'video/mp4' }), name);
    try { const now = await api('PATCH', `/channels/${ctx.ch.changelog}/messages/${m.id}`, null, form), v = lostVideo(now.components); said.push(`v${ver[1]} ${v && v.media.attachment_id ? 'is back' : 'sent, but Discord gives no file id'}`); } catch (e) { said.push(`v${ver[1]} failed: ${e.message.slice(0, 200)}`); }
  }
  if (said.length) console.log(`::notice title=Changelog videos::${said.join(', ')}`);
}

// 4. changelog videos stay small in the chat: a big one is swapped for site/video/v<version>-small.mp4
for (const m of (await botMessages(ctx, 'changelog')).slice(0, 10)) {
  const big = (m.attachments || []).find((a) => /^Quillion-v[\d.]+-before-after\.mp4$/.test(a.filename) && a.width > 500);
  const ver = big && big.filename.match(/v([\d.]+)-before/)[1];
  const small = ver && new URL(`../site/video/v${ver}-small.mp4`, import.meta.url);
  if (!small || !existsSync(small)) continue;
  const form = new FormData();
  form.append('payload_json', JSON.stringify({ attachments: [{ id: 0, filename: big.filename }] })); // replaces the old file
  form.append('files[0]', new Blob([readFileSync(small)], { type: 'video/mp4' }), big.filename);
  await api('PATCH', `/channels/${ctx.ch.changelog}/messages/${m.id}`, null, form);
  console.log(`Changelog v${ver}: small video.`);
}
