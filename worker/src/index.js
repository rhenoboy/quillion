// Quillion bot - Cloudflare Worker that answers the slash commands 24/7 (free, no server needed).
// Discord sends every /command here as an HTTP request; we check its signature and reply with an embed.
// The newest version comes straight from the GitHub releases of this repository.

const RED = 0xff2e4d, GREEN = 0x3ddc84, BLUE = 0x4f9bff, ORANGE = 0xf5a524;

export default {
  async fetch(request, env, ctx) {
    if (request.method === 'GET') return new Response('Quillion bot is running.');
    if (request.method !== 'POST') return new Response('Method not allowed', { status: 405 });

    const body = await request.text();
    if (!(await verify(request, body, env.DISCORD_PUBLIC_KEY))) return new Response('Bad signature', { status: 401 });
    const i = JSON.parse(body);
    if (i.type === 1) return json({ type: 1 }); // PING from Discord

    if (i.type === 2) {
      const [release, cfg] = await Promise.all([latestRelease(env.REPO), channels(env.REPO)]);
      const { embed, ephemeral } = answer(i.data.name, release, cfg);
      return json({ type: 4, data: { embeds: [embed], flags: ephemeral ? 64 : 0, allowed_mentions: { parse: [] } } });
    }

    // admin panel: buttons (type 3) and the announcement form (type 5) - only for Owner / Moderators
    if (i.type === 3 || i.type === 5) {
      if (!isStaff(i)) return json({ type: 4, data: { content: '🔒 Only the Quillion team can use this panel.', flags: 64 } });
      if (i.data.custom_id === 'ap:announce') return json({ type: 9, data: announceForm() });
      ctx.waitUntil(panel(i, env).catch((e) => edit(i, { content: `⚠️ Something went wrong: ${e.message}` })));
      return json({ type: 5, data: { flags: 64 } }); // "thinking..." - the answer follows (only the clicker sees it)
    }
    return json({ type: 4, data: { content: 'Unknown command.', flags: 64 } });
  },
};

// ------------------------------------------------------------ admin panel
const ADMINISTRATOR = 0x8n, MANAGE_MESSAGES = 0x2000n;
/** Owner (Administrator) and Moderators (Manage Messages) - checked on every click, not only by who can see the channel. */
function isStaff(i) {
  try { const p = BigInt((i.member && i.member.permissions) || '0'); return (p & ADMINISTRATOR) !== 0n || (p & MANAGE_MESSAGES) !== 0n; }
  catch { return false; }
}

async function dapi(env, method, path, body) {
  if (!env.DISCORD_TOKEN) throw new Error('the bot token is missing on Cloudflare');
  const r = await fetch('https://discord.com/api/v10' + path, {
    method, headers: { Authorization: `Bot ${env.DISCORD_TOKEN}`, 'Content-Type': 'application/json', 'User-Agent': 'DiscordBot (https://github.com, 1.0) QuillionBot' },
    body: body ? JSON.stringify(body) : undefined,
  });
  if (!r.ok) throw new Error(`Discord said ${r.status}`);
  return r.status === 204 ? null : r.json();
}
const edit = (i, data) => fetch(`https://discord.com/api/v10/webhooks/${i.application_id}/${i.token}/messages/@original`, {
  method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ allowed_mentions: { parse: [] }, ...data }),
});
const when = (iso) => `<t:${Math.floor(Date.parse(iso) / 1000)}:R>`;
const snowDate = (id) => Number((BigInt(id) >> 22n) + 1420070400000n);

function announceForm() {
  const input = (custom_id, label, style, max_length, placeholder) => ({ type: 1, components: [{ type: 4, custom_id, label, style, max_length, placeholder, required: true }] });
  return {
    custom_id: 'ap:announce-form', title: 'Post an announcement',
    components: [input('title', 'Title', 1, 200, 'Quillion v2.5 is coming!'), input('text', 'Message', 2, 3500, 'What do you want to tell everyone?')],
  };
}

async function forumPosts(env, guild, forumId) {
  if (!forumId) return [];
  const { threads } = await dapi(env, 'GET', `/guilds/${guild}/threads/active`);
  return threads.filter((t) => t.parent_id === forumId);
}

async function panel(i, env) {
  const cfg = (await channels(env.REPO)) || { channels: {} };
  const L = (k) => (cfg.channels[k] ? `<#${cfg.channels[k]}>` : `#${k}`);
  const footer = { text: 'Quillion admin panel  •  only you see this', icon_url: cfg.icon || undefined };
  const g = i.guild_id;
  let embed;

  switch (i.data.custom_id) {
    case 'ap:stats': {
      const [guild, chans, active] = await Promise.all([dapi(env, 'GET', `/guilds/${g}?with_counts=true`), dapi(env, 'GET', `/guilds/${g}/channels`), dapi(env, 'GET', `/guilds/${g}/threads/active`)]);
      embed = {
        title: '📊  Server stats', color: BLUE, footer,
        fields: [
          { name: '👥 Members', value: String(guild.approximate_member_count ?? '?'), inline: true },
          { name: '🟢 Online now', value: String(guild.approximate_presence_count ?? '?'), inline: true },
          { name: '💎 Boosts', value: String(guild.premium_subscription_count ?? 0), inline: true },
          { name: '#️⃣ Channels', value: String(chans.filter((c) => c.type !== 4).length), inline: true },
          { name: '🎭 Roles', value: String(guild.roles.length - 1), inline: true },
          { name: '🧵 Open forum posts', value: String(active.threads.length), inline: true },
          { name: '📅 Server created', value: `<t:${Math.floor(snowDate(g) / 1000)}:D>`, inline: true },
        ],
      };
      break;
    }
    case 'ap:app': {
      const r = await fetch(`https://api.github.com/repos/${env.REPO}/releases?per_page=30`, { headers: { 'User-Agent': 'QuillionBot', Accept: 'application/vnd.github+json' } });
      const rels = r.ok ? await r.json() : [];
      const dl = (rel) => (rel.assets || []).reduce((n, a) => n + a.download_count, 0);
      const latest = rels[0];
      embed = latest
        ? {
            title: `📦  Quillion v${latest.tag_name.replace(/^v/i, '')}`, color: RED, url: latest.html_url, footer,
            fields: [
              { name: '⬇️ Downloads (this version)', value: String(dl(latest)), inline: true },
              { name: '⬇️ Downloads (all versions)', value: String(rels.reduce((n, x) => n + dl(x), 0)), inline: true },
              { name: '🏷️ Versions released', value: String(rels.length), inline: true },
              { name: '📅 Released', value: when(latest.published_at), inline: true },
              { name: '🔗 GitHub', value: `[Open the release](${latest.html_url})`, inline: true },
            ],
          }
        : { title: '📦  Quillion', color: RED, description: 'No release on GitHub yet.', footer };
      break;
    }
    case 'ap:bugs': {
      const forumId = cfg.channels['bug-reports'];
      const [forum, posts] = forumId ? await Promise.all([dapi(env, 'GET', `/channels/${forumId}`), forumPosts(env, g, forumId)]) : [null, []];
      const tags = Object.fromEntries(((forum && forum.available_tags) || []).map((t) => [t.id, t.name]));
      const open = posts.filter((t) => !(t.applied_tags || []).some((id) => /fixed/i.test(tags[id] || '')));
      embed = {
        title: `🐞  Open bugs (${open.length})`, color: ORANGE, footer,
        description: open.length
          ? open.slice(0, 20).map((t) => `› <#${t.id}>${(t.applied_tags || []).length ? '  ·  ' + t.applied_tags.map((id) => tags[id]).filter(Boolean).join(', ') : ''}`).join('\n')
          : `No open bugs - nice! 🎉\nNew reports show up in ${L('bug-reports')}.`,
      };
      break;
    }
    case 'ap:ideas': {
      const posts = (await forumPosts(env, g, cfg.channels.ideas)).slice(0, 25);
      const scored = [];
      for (const t of posts) {
        let votes = 0;
        try { const m = await dapi(env, 'GET', `/channels/${t.id}/messages/${t.id}`); votes = ((m.reactions || []).find((r) => r.emoji.name === '👍') || { count: 0 }).count; } catch { /* starter post deleted */ }
        scored.push({ t, votes });
      }
      scored.sort((a, b) => b.votes - a.votes);
      embed = {
        title: '💡  Top ideas', color: 0xfacc15, footer,
        description: scored.length ? scored.slice(0, 10).map((s, n) => `**${n + 1}.** \`${s.votes} 👍\`  <#${s.t.id}>`).join('\n') : `No ideas yet - they show up in ${L('ideas')}.`,
      };
      break;
    }
    case 'ap:announce-form': {
      const value = (id) => i.data.components.flatMap((row) => row.components).find((c) => c.custom_id === id).value;
      const target = cfg.channels.announcements;
      if (!target) throw new Error('no announcements channel found');
      const who = (i.member && i.member.user && (i.member.user.global_name || i.member.user.username)) || 'the team';
      const msg = await dapi(env, 'POST', `/channels/${target}/messages`, {
        allowed_mentions: { parse: [] },
        embeds: [{ title: `📢  ${value('title')}`, description: value('text'), color: RED, timestamp: new Date().toISOString(), footer: { text: `Quillion  •  posted by ${who}`, icon_url: cfg.icon || undefined } }],
      });
      embed = { title: '✅  Announcement posted', color: GREEN, footer, description: `It's live in ${L('announcements')}: https://discord.com/channels/${g}/${target}/${msg.id}` };
      break;
    }
    default:
      embed = { title: 'Unknown button', color: ORANGE, footer };
  }
  await edit(i, { embeds: [embed] });
}

const json = (o) => new Response(JSON.stringify(o), { headers: { 'Content-Type': 'application/json' } });
const hex = (s) => new Uint8Array(s.match(/.{2}/g).map((b) => parseInt(b, 16)));

/** Discord signs every request with Ed25519; requests without a valid signature are refused. */
async function verify(request, body, publicKey) {
  const sig = request.headers.get('X-Signature-Ed25519'), ts = request.headers.get('X-Signature-Timestamp');
  if (!sig || !ts || !publicKey) return false;
  for (const alg of [{ name: 'Ed25519' }, { name: 'NODE-ED25519', namedCurve: 'NODE-ED25519' }]) {
    try {
      const key = await crypto.subtle.importKey('raw', hex(publicKey), alg, false, ['verify']);
      return await crypto.subtle.verify(alg.name, key, hex(sig), new TextEncoder().encode(ts + body));
    } catch { /* try the older algorithm name */ }
  }
  return false;
}

async function getJson(url, ttl) {
  try {
    const r = await fetch(url, { headers: { 'User-Agent': 'QuillionBot', Accept: 'application/vnd.github+json' }, cf: { cacheTtl: ttl, cacheEverything: true } });
    return r.ok ? await r.json() : null;
  } catch { return null; }
}
const latestRelease = (repo) => getJson(`https://api.github.com/repos/${repo}/releases/latest`, 120);
const channels = (repo) => getJson(`https://raw.githubusercontent.com/${repo}/main/discord/channels.json`, 300);

function answer(name, rel, cfg) {
  const L = (k) => (cfg && cfg.channels && cfg.channels[k] ? `<#${cfg.channels[k]}>` : `#${k}`);
  const footer = { text: 'Quillion', icon_url: cfg && cfg.icon ? cfg.icon : undefined };
  const ver = rel ? rel.tag_name.replace(/^v/i, '') : null;
  const asset = rel && (rel.assets || []).find((a) => a.name.toLowerCase().endsWith('.exe'));
  const bug = '```\nWhat happened:\nWhat I expected:\nSteps to make it happen again:\nQuillion version:   (bottom right in the app)\nWindows version:\n```';

  switch (name) {
    case 'download':
      return {
        embed: {
          title: `📥  Quillion${ver ? ' v' + ver : ''}`, color: RED, url: asset ? asset.browser_download_url : undefined,
          description: asset
            ? `[**Download Quillion Setup.exe**](${asset.browser_download_url})  ·  ${(asset.size / 1024).toFixed(0)} KB\n\nOr grab it in ${L('downloads')}.\n\n🛡️ If Windows says *"Windows protected your PC"*: **More info › Run anyway**.`
            : `Find the newest version in ${L('downloads')}.`,
          footer,
        },
      };
    case 'version':
      return {
        embed: {
          title: ver ? `Quillion v${ver}` : 'Quillion', color: GREEN, url: rel ? rel.html_url : undefined,
          description: ver
            ? `The newest version is **v${ver}**${rel.published_at ? `, released <t:${Math.floor(Date.parse(rel.published_at) / 1000)}:R>` : ''}.\nSee what changed in ${L('changelog')}.`
            : `See ${L('changelog')} for the newest version.`,
          footer,
        },
      };
    case 'bug':
      return { ephemeral: true, embed: { title: '🐞  Bug report template', color: ORANGE, description: `Copy this, fill it in and post it in ${L('bug-reports')}:\n${bug}`, footer } };
    default:
      return {
        ephemeral: true,
        embed: {
          title: '❓  Getting help', color: BLUE, footer,
          description: `Most problems are solved in the FAQ: ${L('help')}.\nStill stuck? Ask in ${L('general')} with your Windows version, laptop or PC, and a screenshot.\n\n› \`/download\` - newest version\n› \`/version\` - what's new\n› \`/bug\` - bug template\n› Rules: ${L('rules')}`,
        },
      };
  }
}
