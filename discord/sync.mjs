// Runs on every push: registers the slash commands, posts/updates the info embeds and writes channels.json for the Worker.
import { writeFileSync, readFileSync, existsSync } from 'node:fs';
import { api, context, field, removeOldPlainPosts, botMessages, allowBotToPost, RED, BLUE, GREEN, ORANGE, YELLOW, PURPLE } from './lib.mjs';

let ctx = await context();

// 0. the #tickets channel: made once in the read-only INFO category (same permissions as that category)
if (!ctx.ch.tickets) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const info = all.find((c) => c.type === 4 && /info/i.test(c.name));
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: '🎫｜tickets', type: 0, parent_id: info ? info.id : undefined,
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
    name: '📄｜ticket-logs', type: 0, parent_id: staffCat ? staffCat.id : undefined,
    topic: 'A PDF of every closed ticket - only the team can see this.',
    permission_overwrites: (staffChan || staffCat || { permission_overwrites: [{ id: ctx.guild.id, type: 0, allow: '0', deny: '1024' }] }).permission_overwrites,
  });
  console.log('Made the #ticket-logs channel.');
  ctx = await context();
}
// 0b. #new-members: Discord posts its "X joined" message there and the bot turns it into a custom welcome
if (!ctx.ch['new-members']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const info = all.find((c) => c.type === 4 && /info/i.test(c.name));
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: '🎉｜new-members', type: 0, parent_id: info ? info.id : undefined,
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
await ensureChannel('security-log', '🛡️｜security-log', /staff/i, 'Raids, nukes, new accounts, AutoMod alerts and the trap channel - only the team can see this.', ctx.ch.staff);
await ensureChannel('dont-type-here', '🚫｜dont-type-here', /community/i, '⚠️ Do NOT type here. Anything posted here = automatic 5 hour mute and you lose access to the server for 5 hours.');

// 0f. #is-it-safe: why antivirus tools sometimes flag Quillion, and how to check it yourself
await ensureChannel('is-it-safe', '🛡️｜is-it-safe', /quillion/i, 'Why a virus scanner can flag Quillion - and how to check it is safe yourself.');

// 0e. #roles: members pick or drop roles with buttons any time, plus an opt-in role for update pings
await ensureChannel('roles', '🎭｜roles', /info/i, 'Click a button to get or remove a role.');
if (!ctx.guild.roles.some((r) => /update pings/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🔔 | Update pings', color: 0x3ddc84, hoist: false, mentionable: false, permissions: '0' });
  console.log('Made the Update pings role.');
  ctx = await context();
}

// 0j. partnerships: a Partner role, a public #partners showcase (INFO, read-only) and a private #partner-chat
//     where partner reps and the team can talk. The Worker posts each partner in #partners from the admin panel.
if (!ctx.guild.roles.some((r) => /\| *partner$/i.test(r.name))) {
  await api('POST', `/guilds/${ctx.guild.id}/roles`, { name: '🤝 | Partner', color: 0x5865f2, hoist: true, mentionable: false, permissions: '0' });
  console.log('Made the Partner role.');
  ctx = await context();
}
await ensureChannel('partners', '🤝｜partners', /info/i, 'Servers and projects Quillion works together with. Want to partner? Click the button in this channel.');
if (!ctx.ch['partner-chat']) {
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  const cat = all.find((c) => c.type === 4 && /community/i.test(c.name));
  const partner = ctx.guild.roles.find((r) => /\| *partner$/i.test(r.name));
  const team = ctx.guild.roles.filter((r) => /owner|moderator/i.test(r.name));
  const ALLOW = String(0x400 | 0x800 | 0x10000 | 0x8000 | 0x4000 | 0x40);
  await api('POST', `/guilds/${ctx.guild.id}/channels`, {
    name: '🤝｜partner-chat', type: 0, parent_id: cat ? cat.id : undefined,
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
    name: '🎉｜giveaways', type: 0, parent_id: cat ? cat.id : undefined, topic: 'Click 🎉 under a giveaway to join. Winners are drawn by the bot when the time is up.',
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
await ensureChannel('website', '🌐｜website', /info/i, 'Our website: https://quillion-optimizer.pages.dev - features, screenshots, the full changelog and the download.');

// 0m. #tiktok: every new Quillion TikTok (posted from the admin panel), read-only
await ensureChannel('tiktok', '📱｜tiktok', /info/i, 'Every new Quillion TikTok - follow us: https://www.tiktok.com/@quillion_optemizer');

// 0i. download counter: a read-only text channel whose name is the total ("⬇️｜downloads-123"), kept up to date by the Worker.
// (A locked voice channel can't be an onboarding default, so new members would not see it.)
{
  const all = await api('GET', `/guilds/${ctx.guild.id}/channels`);
  for (const old of all.filter((c) => c.type === 2 && c.name.startsWith('⬇️'))) { await api('DELETE', `/channels/${old.id}`); console.log('Removed the old voice counter.'); }
  if (!all.some((c) => c.type === 0 && c.name.startsWith('⬇️'))) {
    const info = all.find((c) => c.type === 4 && /info/i.test(c.name));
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
  if (!all.some((c) => c.type === 0 && c.name.startsWith('👥'))) {
    const list = await api('GET', `/guilds/${ctx.guild.id}/members?limit=1000`);
    const total = list.filter((m) => !m.user.bot && (!m.premium_since || m.user.id === ctx.guild.owner_id)).length;
    const trap = all.find((c) => c.id === ctx.ch['dont-type-here']), info = all.find((c) => c.type === 4 && /info/i.test(c.name));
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
]);
console.log('Slash commands registered.');

// 2. info embeds: [channel, embed, old plain-post headers it replaces]
const posts = [
  ['welcome', {
    title: '⚡  Welcome to Quillion', color: RED, thumbnail: icon ? { url: icon } : undefined,
    description: 'Quillion makes your Windows laptop or PC faster for gaming - safely, and every change can be undone.\n​',
    fields: [
      field('🚀  What it does', '› One-click optimize: junk, RAM and startup apps\n› Game Boost and a live FPS overlay\n› Spotify and Discord in the background without eating your RAM\n› Hidden Windows settings you won\'t find anywhere else\n› Uses less than 75 MB RAM itself'),
      field('📥  Download', L('downloads'), true), field('📝  What\'s new', L('changelog'), true), field('📜  Rules', L('rules'), true),
      field('❓  Help', L('help'), true), field('🐞  Bugs', L('bug-reports'), true), field('💡  Ideas', L('ideas'), true),
      field('🌐  Website', `${L('website')} · [quillion-optimizer.pages.dev](https://quillion-optimizer.pages.dev)`, false),
      field('🏷️  Wear our tag', 'Discord settings › **Profiles** › **Server Tag** › Quillion, and ⚡ **QLN** shows next to your name everywhere. Invite friends with **discord.gg/quillion**', false),
    ],
    footer: footer('Have fun!'),
  }, ['# Welcome to Quillion'], [
    { type: 1, components: [{ type: 2, style: 5, label: 'Open the website', url: 'https://quillion-optimizer.pages.dev', emoji: { name: '🌐' } }] },
  ]],
  ['rules', {
    title: '📜  Server rules', color: RED,
    description: [
      '**1 ·** Be kind - no insults, hate or harassment.',
      '**2 ·** No spam, self-promotion or links to "cracked" software.',
      `**3 ·** Only download Quillion from ${L('downloads')} - never from a DM.`,
      '**4 ·** Never share passwords, tokens or personal details.',
      `**5 ·** Keep it on topic: questions in ${L('help')}, bugs in ${L('bug-reports')}, ideas in ${L('ideas')}.`,
      '**6 ·** English only, so everyone can follow along.',
      '**7 ·** Follow Discord\'s Terms of Service.\n​',
    ].join('\n'),
    fields: [field('⚖️  If you break them', 'A warning first, then a timeout or a ban.')],
    footer: footer(),
  }, ['# 📜 Server rules']],
  ['help', [{
    title: '❓  Help & FAQ', color: BLUE,
    description: 'The most common questions - with the fix. Your problem not here? See the bottom of this post.\n​',
    fields: [
      field('🛡️  "Windows protected your PC" when installing', 'Quillion is new and not signed yet. Click **More info › Run anyway**. Only download it from ' + L('downloads') + '.'),
      field('🦠  My antivirus or VirusTotal calls it a virus', 'A few scanners flag it with an AI guess like `Wacatac.B!ml` or *"Static ML"* - a **false alarm** that new, unsigned optimizers often get, because they change Windows settings and other apps\' memory. We reported it to Microsoft.\n› Full explanation: ' + L('is-it-safe') + '\n› The full code is public: ' + L('open-source') + '\n› Every download is built by GitHub from that code - check it with `gh attestation verify`\n› Only download from ' + L('downloads') + ' or GitHub, never from a DM'),
      field('🔒  "Some features need administrator rights"', 'Click **Restart as admin** in Quillion (bottom left) and say **Yes**. Needed for the FPS counter, deep RAM cleaning and system tweaks.'),
      field('🎮  The FPS overlay shows "--" or nothing', '› Restart Quillion as admin\n› Put your game in front (borderless or windowed fullscreen works best)\n› Press **Ctrl + Shift + F** to show or hide it\n› Works with DirectX games (Roblox, Fortnite, Minecraft Bedrock, Valorant, CS2...)'),
      field('🎵  Spotify won\'t play or the mini-player is gone', '› Install the **Spotify desktop app** and log in once\n› Start one song in Spotify, then control it from Quillion\n› Check *Apps › Spotify › Mini-player in the status bar*'),
      field('💬  Discord says "a second Discord runs as administrator"', 'Quit Discord in the tray *(right-click › Quit Discord)* and start it again normally.'),
      field('⏳  A tweak did nothing', 'Some tweaks work after you **sign out or restart** - look for the *Next sign-in* or *Restart Explorer* badge next to it.'),
    ],
  }, {
    color: BLUE,
    fields: [
      field('↩️  I want to undo everything', '› *Optimize › PC* › **Restore defaults**\n› *Optimize › Laptop* › **Undo all**\n› Or use the restore point Quillion made: Start › "Create a restore point" › **System Restore**'),
      field('😴  My laptop goes to sleep while I\'m away', '*Optimize › Laptop › Stay awake & sleep* › **Keep my laptop awake**, or set *Sleep after* to **Never**.'),
      field('⚡  High / Ultimate performance is missing', 'Laptops with Modern Standby hide them in Windows. Quillion builds them for you: *Optimize › Laptop › Power plan*.'),
      field('📦  The installer says Quillion is still open', 'Close Quillion (also the admin window) and run the installer again. New versions close Quillion by themselves.'),
      field('🗑️  How do I remove Quillion?', 'Windows *Settings › Apps › Installed apps* › **Quillion** › **Uninstall**. Your settings can be kept.'),
      field('​', '**Still stuck?**\n› Bug? Post it in ' + L('bug-reports') + ' *(type `/bug` for the template)*\n› Question? Ask in ' + L('general') + '\n› Private? Open a ticket in ' + L('tickets') + '\n› Tip: add a screenshot of *Tools › Activity log*'),
    ],
    footer: footer('Type /help any time'),
  }], ['## ❓ How to get help fast']],
  ['bug-reports', {
    title: '🐞  Reporting a bug', color: ORANGE,
    description: 'Copy the template, fill it in and post it here. Screenshots are gold!\n​',
    fields: [field('Template', BUG)], footer: footer('Type /bug to get this template any time'),
  }, ['## 🐞 Bug report template']],
  ['ideas', {
    title: '💡  Got an idea?', color: YELLOW,
    description: 'Share what Quillion should do next.\n\n› **One idea per message**\n› React with 👍 on ideas you like\n› The most popular ideas get built first',
    footer: footer(),
  }, ['## 💡 Share your ideas!']],
  ['open-source', {
    title: '🔓  Quillion is open source', color: GREEN, url: REPO_URL, thumbnail: icon ? { url: icon } : undefined,
    description: `Every line of Quillion is public on GitHub - nothing hidden. Read the code, check what it does, or build it yourself.\n​`,
    fields: [
      field('📂  The code', `[github.com/${REPO}](${REPO_URL})\nThe app lives in the \`app\` folder.`),
      field('🛡️  Is my download the real one?', `Every \`Quillion Setup.exe\` is built by GitHub from that public code and signed with a build attestation. Check it with:\n\`\`\`\ngh attestation verify "Quillion Setup.exe" --repo ${REPO}\n\`\`\``),
      field('🌐  What goes online?', 'Your Roblox / Minecraft avatar (when you type your username), artist photos for the music player, and once a day the newest version number from GitHub. No accounts, no tracking.'),
      field('🛠️  Build it yourself', `Clone the repo and run \`app\\build.ps1\` on Windows 10/11 - the C# compiler is already part of Windows.`),
      field('💬  Found something?', `Post it in ${L('bug-reports')} or open an issue on GitHub.`),
    ],
    footer: footer('MIT license - free to read, use and change'),
  }, [], [
    { type: 1, components: [
      { type: 2, style: 5, label: 'View the code', emoji: { name: '📂' }, url: REPO_URL },
      { type: 2, style: 5, label: 'All releases', emoji: { name: '📦' }, url: `${REPO_URL}/releases` },
      { type: 2, style: 5, label: 'Report an issue', emoji: { name: '🐞' }, url: `${REPO_URL}/issues` },
    ] },
  ]],
  ['tickets', {
    title: '🎫  Open a ticket', color: BLUE, thumbnail: icon ? { url: icon } : undefined,
    description: 'Need the team privately? Pick what it is about - you get your **own private channel** that only you and the Quillion team can see.\n​',
    fields: [
      field('❓  Help', 'Something in Quillion does not work for you.', true),
      field('🐞  Bug', 'You found something broken.', true),
      field('🚩  Report a member', 'Someone breaks the rules or sends weird DMs.', true),
      field('💬  Other', 'Anything else for the team.', true),
      field('🤝  Partnership', `Your server or project wants to work with Quillion. See ${L('partners')}.`, true),
      field('​', `Quick question? The FAQ in ${L('help')} or a post in ${L('general')} is often faster. One ticket at a time - close it with the button when you're done.`),
    ],
    footer: footer('Tickets are private - nobody else can read them'),
  }, [], [
    { type: 1, components: [
      { type: 2, style: 1, custom_id: 'tk:open:help', label: 'Help', emoji: { name: '❓' } },
      { type: 2, style: 2, custom_id: 'tk:open:bug', label: 'Bug', emoji: { name: '🐞' } },
      { type: 2, style: 4, custom_id: 'tk:open:report', label: 'Report a member', emoji: { name: '🚩' } },
      { type: 2, style: 2, custom_id: 'tk:open:other', label: 'Other', emoji: { name: '💬' } },
      { type: 2, style: 3, custom_id: 'tk:open:partner', label: 'Partnership', emoji: { name: '🤝' } },
    ] },
  ]],
  ['is-it-safe', [{
    title: '🛡️  Is Quillion safe? Why does my antivirus flag it?', color: GREEN, thumbnail: icon ? { url: icon } : undefined,
    description: 'Short answer: **yes, it is safe** - and you don\'t have to take our word for it. Here is why some scanners still warn, and how you can check everything yourself.\n​',
    fields: [
      field('🤖  What kind of warning is it?', 'Most warnings look like `Trojan:Win32/Wacatac.B!ml`, *"Static ML"*, *"Static AI - Suspicious PE"* or *"Generic"*. The **ml / ML / AI** means it is **not** a real virus signature - it is a computer **guess** based on what a file *looks like*. Brand-new programs from small makers get these guesses a lot.'),
      field('🔍  Why does Quillion look "suspicious" to a guess?', [
        '› It is **new** and **not signed** yet (a signing certificate costs a lot of money) - so Windows has no reputation for it',
        '› An optimizer changes **Windows settings**, the **registry** and **power plans**',
        '› It lowers the **memory of other apps** (Discord, Spotify, browsers) so your game gets more RAM',
        '› It can make a **restore point** with PowerShell and hide the Spotify window',
        '› The installer puts a program in your user folder and makes shortcuts',
        'Real malware does some of these things too - so an automatic guess sometimes mixes them up. **The difference is what the code really does - and ours is public.**',
      ].join('\n')),
      field('✅  Why it is safe', [
        '› **Open source:** every line of code is public on GitHub - ' + L('open-source'),
        '› **Built by GitHub, not on someone\'s PC:** every download is made by GitHub straight from that public code',
        '› **No hidden internet:** only your game avatar (when you type your name), music artist photos and song covers (from Deezer) and once a day the newest version number',
        '› **No accounts, no tracking, no remote control** - and you can undo every change',
      ].join('\n')),
    ],
    footer: footer(),
  }, {
    color: GREEN,
    fields: [
      field('🧪  Check it yourself', 'Every download has a **build certificate** from GitHub. With the GitHub tool (`gh`) installed, run:\n```\ngh attestation verify "Quillion Setup.exe" --repo ' + REPO + '\n```\nIt says **Verification succeeded** when the file is exactly what GitHub built from the public code - not changed by anyone.'),
      field('📊  About VirusTotal', 'VirusTotal runs your file through ~70 scanners. A few **AI/ML** hits on a new, unsigned file are normal. Look at **how many** flag it and **what name** they give: a handful of `ML`/`Generic`/`Static AI` results = a guess, not a virus.'),
      field('🛠️  What we do about it', '› Every new version is sent to **Microsoft** as a false positive, so Defender stops guessing\n› We are applying for a **free code-signing certificate** for open source projects - signed files get far fewer warnings'),
      field('🚑  Defender removed or blocked it?', '1. Open **Windows Security › Virus & threat protection › Protection history**\n2. Click the Quillion entry › **Actions › Restore** (or **Allow on device**)\n3. "Windows protected your PC" when installing? Click **More info › Run anyway**'),
      field('⚠️  Stay safe', 'Only download Quillion from ' + L('downloads') + ' or our GitHub. **Never** run a "Quillion" someone sends you in a DM - the team never does that. Something odd? Open a ticket in ' + L('tickets') + '.'),
    ],
    footer: footer('Questions? Ask in ' + 'general'),
  }], []],
  ['roles', {
    title: '🎭  Pick your roles', color: PURPLE,
    description: 'Click a button to **get** a role - click it again to **remove** it. Only you see the answer.\n​',
    fields: [
      field('🔔  Update pings', 'Get a ping when a new Quillion version is out.', true),
      field('🎉  Giveaway pings', `Get a ping when a giveaway starts in ${L('giveaways')}.`, true),
      field('💻 / 🖥️  Laptop or PC', 'What you use Quillion on (pick one).', true),
      field('🎮 🎧 🌙 🚀 🥔  Your vibe', 'Gamer, Music Lover, Night Owl, FPS Hunter, Potato PC - as many as you like.', true),
    ],
    footer: footer('You can change these any time'),
  }, [], [
    { type: 1, components: [
      { type: 2, style: 3, custom_id: 'rl:updates', label: 'Update pings', emoji: { name: '🔔' } },
      { type: 2, style: 3, custom_id: 'rl:giveaways', label: 'Giveaway pings', emoji: { name: '🎉' } },
      { type: 2, style: 2, custom_id: 'rl:laptop', label: 'Laptop', emoji: { name: '💻' } },
      { type: 2, style: 2, custom_id: 'rl:pc', label: 'PC', emoji: { name: '🖥️' } },
    ] },
    { type: 1, components: [
      { type: 2, style: 2, custom_id: 'rl:gamer', label: 'Gamer', emoji: { name: '🎮' } },
      { type: 2, style: 2, custom_id: 'rl:music', label: 'Music Lover', emoji: { name: '🎧' } },
      { type: 2, style: 2, custom_id: 'rl:night', label: 'Night Owl', emoji: { name: '🌙' } },
      { type: 2, style: 2, custom_id: 'rl:fps', label: 'FPS Hunter', emoji: { name: '🚀' } },
      { type: 2, style: 2, custom_id: 'rl:potato', label: 'Potato PC', emoji: { name: '🥔' } },
    ] },
  ]],
  ['partners', {
    title: '🤝  Quillion Partners', color: 0x5865f2, thumbnail: icon ? { url: icon } : undefined,
    description: 'Servers and projects we work together with - check them out below! 👇\n​',
    fields: [
      field('✨  What partners get', '› A post here with a **Join** button for your server\n› The **🤝 Partner** role and a private ' + L('partner-chat') + ' with the team\n› Shoutouts in our announcements and joint **giveaways**', false),
      field('📋  What we look for', '› An **active, friendly** community (gaming, Minecraft, PC, tech...)\n› Follows the **Discord rules** - no NSFW, scams or "free nitro"\n› You share Quillion with your members too (a post or a #partners spot)', false),
      field('📨  Want to partner?', 'Click the button below - you get a **private ticket** with the team. Tell us about your server and add your invite link.', false),
    ],
    footer: footer('Partners are added by the Quillion team'),
  }, [], [
    { type: 1, components: [{ type: 2, style: 3, custom_id: 'tk:open:partner', label: 'Apply for partnership', emoji: { name: '🤝' } }] },
  ]],
  ['giveaways', {
    title: '🎉  Giveaways', color: 0xfacc15, thumbnail: icon ? { url: icon } : undefined,
    description: 'Free stuff! Every giveaway is posted here.\n​',
    fields: [
      field('🙋  How to join', 'Click the **🎉** under a giveaway. That\'s it - click it again to leave.', false),
      field('🏆  Winners', 'When the time is up, the bot picks the winners **at random** and pings them here. Won? Open a ticket in ' + L('tickets') + ' within **48 hours** to claim your prize.', false),
      field('🔔  Never miss one', 'Get the **Giveaway pings** role in ' + L('roles') + '.', false),
      field('⚠️  Be careful', 'The team will **never** ask for your password or payment. Prizes only come from the team through a ticket - not from strangers in your DMs.', false),
    ],
    footer: footer('Good luck!'),
  }, []],
  ['website', {
    title: '🌐  quillion-optimizer.pages.dev', url: 'https://quillion-optimizer.pages.dev', color: 0x6cb6ff, image: { url: 'https://quillion-optimizer.pages.dev/img/dashboard.png?v=2' },
    description: 'The official Quillion website - share it with your friends!\n\n› **Features** and screenshots\n› **Changelog** with every update so far\n› **Is it safe?** and the FAQ\n› The newest **download**\n​',
    fields: [field('📦  Newest version', '…', true), field('⬇️  Downloads', '…', true), field('👥  Discord', '…', true)],
    footer: footer('Updates by itself'),
  }, [], [
    { type: 1, components: [
      { type: 2, style: 5, label: 'Open the website', url: 'https://quillion-optimizer.pages.dev', emoji: { name: '🌐' } },
      { type: 2, style: 5, label: 'Changelog', url: 'https://quillion-optimizer.pages.dev/changelog.html', emoji: { name: '📝' } },
      { type: 2, style: 5, label: 'Download', url: 'https://github.com/rhenoboy/quillion/releases/latest/download/Quillion.Setup.exe', emoji: { name: '📥' } },
    ] },
  ]],
  ['tiktok', {
    title: '📱  Quillion on TikTok', url: 'https://www.tiktok.com/@quillion_optemizer', color: 0xfe2c55, thumbnail: icon ? { url: icon } : undefined,
    description: 'Short videos about Quillion: tips for more FPS, new features and what is coming next.\n\nEvery new video shows up in this channel - **follow us** so you never miss one!\n​',
    footer: footer('@quillion_optemizer'),
  }, [], [
    { type: 1, components: [{ type: 2, style: 5, label: 'Follow on TikTok', url: 'https://www.tiktok.com/@quillion_optemizer', emoji: { name: '📱' } }] },
  ]],
  ['dont-type-here', {
    title: '🚫  Do NOT type in this channel', color: RED,
    description: 'This channel is a **trap for spam bots and raiders**.\n\nAnything posted here - by anyone - is removed and the sender automatically gets:\n› a **5 hour mute**\n› **no access to the server** for 5 hours\n\nJust don\'t type here. 🙂 Want to chat? Go to ' + L('general') + '.',
    footer: footer('Automatic - the team can lift it early'),
  }, []],
  ['setups', {
    title: '📸  Show your setup', color: PURPLE,
    description: 'Post a photo of your laptop, PC or desk!\n\n› What you play on it\n› Your FPS before and after Quillion\n› Your Quillion style *(Settings › Style)*',
    footer: footer(),
  }, []],
];

await allowBotToPost(ctx, posts.map((p) => p[0]).filter((k) => !ctx.forum[k]).concat(['downloads', 'changelog', 'announcements']));
// the admin panel (private channel for Owner + Moderators); the buttons are answered by the Cloudflare Worker
const button = (custom_id, label, emoji, style = 2) => ({ type: 2, style, custom_id, label, emoji: { name: emoji } });
posts.push(['admin-panel', {
  title: '🛠️  Quillion Admin Panel', color: RED, thumbnail: icon ? { url: icon } : undefined,
  description: 'Your control room for the server and the app. Only the Owner and Moderators can use these buttons - and what a button shows is only visible to whoever clicked it.\n​',
  fields: [
    field('📊  Server stats', 'Members, who is online, boosts, channels and open forum posts.', true),
    field('📦  App stats', 'Newest Quillion version and how often it was downloaded.', true),
    field('​', '​', true),
    field('🐞  Open bugs', `Every post in ${L('bug-reports')} that isn't fixed yet.`, true),
    field('💡  Top ideas', `The ideas in ${L('ideas')} with the most 👍.`, true),
    field('📢  Announce', `Write a message - the bot posts it as an embed in ${L('announcements')}.`, true),
    field('🔇  Mute', 'Pick someone and how long - they can read but not type or talk.', true),
    field('🔨  Ban', 'Pick someone - they are removed and cannot come back.', true),
    field('👻  Invisible', 'Pick someone - they stay in the server but see no channel at all.', true),
    field('🛡️  Raid mode', 'Turn on during a raid: new members need a verified phone number. Click again to turn it off.', false),
    field('🤝  Add partner', `Fill in the server, invite and contact - the bot posts it in ${L('partners')} and gives the contact the Partner role.`, true),
    field('📋  Partners', 'All partners at a glance - and remove one (post + role).', true),
    field('🎉  Giveaway', `Prize, how long and how many winners - posted in ${L('giveaways')} with a ping. Winners are drawn automatically.`, true),
    field('🎁  Giveaways', 'See running and ended giveaways - end one early or reroll a winner.', true),
    field('📱  TikTok', `Paste the link of a new TikTok - the bot posts it in ${L('tiktok')}.`, true),
  ],
  footer: footer('Admin only'),
}, [], [
  { type: 1, components: [button('ap:stats', 'Server stats', '📊'), button('ap:app', 'App stats', '📦'), button('ap:bugs', 'Open bugs', '🐞'), button('ap:ideas', 'Top ideas', '💡')] },
  { type: 1, components: [button('ap:announce', 'Announce', '📢', 1), button('ap:mute', 'Mute', '🔇'), button('ap:ban', 'Ban', '🔨', 4), button('ap:invis', 'Invisible', '👻'), button('ap:raid', 'Raid mode', '🛡️')] },
  { type: 1, components: [button('ap:partner', 'Add partner', '🤝', 3), button('ap:partners', 'Partners', '📋'), button('ap:giveaway', 'Giveaway', '🎉', 1), button('ap:giveaways', 'Giveaways', '🎁'), button('ap:tiktok', 'TikTok', '📱')] },
]]);

for (const [key, embed, oldHeaders, components] of posts) {
  if (!ctx.ch[key]) { console.log(`No ${key} channel - skipped`); continue; }
  if (ctx.forum[key]) { console.log(`${key} is a forum - its rules live in the forum guidelines`); continue; }
  await removeOldPlainPosts(ctx, key, oldHeaders);
  const body = { embeds: Array.isArray(embed) ? embed : [embed], components: components || [], allowed_mentions: { parse: [] } };
  const mine = (await botMessages(ctx, key)).filter((m) => m.embeds.length);
  if (mine.length) await api('PATCH', `/channels/${ctx.ch[key]}/messages/${mine[mine.length - 1].id}`, body); // oldest bot post = the info post
  else await api('POST', `/channels/${ctx.ch[key]}/messages`, body);
  console.log(`${key}: ${mine.length ? 'updated' : 'posted'}`);
}

// 3. channel ids for the Worker (it can't ask Discord itself)
writeFileSync(new URL('./channels.json', import.meta.url), JSON.stringify({ guild: ctx.guild.id, icon, channels: ctx.ch }, null, 2) + '\n');
console.log('channels.json written.');

// run after invite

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
