// Runs when a GitHub release is published: posts the download (with the .exe), the changelog and an announcement.
import { readFileSync, existsSync } from 'node:fs';
import { api, context, field, removeOldPlainPosts, botMessages, allowBotToPost, RED, GREEN } from './lib.mjs';
import { BRAND, art } from './posts.mjs';

const ev = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8'));
const rel = ev.release;
if (!rel) throw new Error('This workflow must run on a release.');
const ver = rel.tag_name.replace(/^v/i, '');
const asset = (rel.assets || []).find((a) => a.name.toLowerCase().endsWith('.exe'));
if (!asset) throw new Error('Attach "Quillion Setup.exe" to the release.');
// Quillion Mobile (Android): from this release, or else the newest release that has one, so #downloads always offers it
let apk = (rel.assets || []).find((a) => a.name.toLowerCase().endsWith('.apk'));
if (!apk && process.env.GITHUB_REPOSITORY) {
  try {
    const all = await (await fetch(`https://api.github.com/repos/${process.env.GITHUB_REPOSITORY}/releases?per_page=20`, { headers: { 'User-Agent': 'quillion-bot', ...(process.env.GH_TOKEN ? { Authorization: `Bearer ${process.env.GH_TOKEN}` } : {}) } })).json();
    for (const r of all) { apk = (r.assets || []).find((a) => a.name.toLowerCase().endsWith('.apk')); if (apk) { console.log(`Android app taken from ${r.tag_name}.`); break; } }
  } catch { /* no Android download this time */ }
}

const ctx = await context();
const downloadsOnly = process.env.DOWNLOADS_ONLY === '1'; // only replace the download post (a fixed file), no new changelog/announcement
// "<!-- no ping -->" in the release notes (or NO_PING=1): post everything, but nobody gets a ping or a notification
const quiet = process.env.NO_PING === '1' || /<!--\s*no ping\s*-->/i.test(rel.body || '');
const flags = quiet ? 4096 : 0; // 4096 = Discord's own @silent
const { L, footer, icon, ch } = ctx;
const when = new Date().toISOString();
await allowBotToPost(ctx, ['downloads', 'changelog', 'announcements']);

/** "### New" + "- item" lines of the release text -> embed fields. */
function notes(body) {
  const fields = []; let title = null, lines = [];
  const flush = () => { if (title && lines.length) fields.push(field(title, lines.join('\n').slice(0, 1020))); lines = []; };
  for (const raw of (body || '').split(/\r?\n/)) {
    const l = raw.trim();
    if (l.startsWith('#')) { flush(); title = l.replace(/^#+\s*/, ''); }
    else if (/^[-*]\s+/.test(l)) { title ??= 'Changes'; lines.push('› ' + l.replace(/^[-*]\s+/, '')); }
  }
  flush();
  return fields.slice(0, 20);
}
const changes = notes(rel.body);

const SITE = 'https://quillion-optimizer.pages.dev';
const siteButtons = (v) => [{ type: 1, components: [
  { type: 2, style: 5, label: 'Website', url: SITE, emoji: { name: '🌐' } },
  { type: 2, style: 5, label: `What's new in v${v}`, url: `${SITE}/changelog.html#v${v}`, emoji: { name: '📝' } },
] }];

// 1. download: the newest version with the installer attached; older download posts are removed
if (ch.downloads) {
  await removeOldPlainPosts(ctx, 'downloads', ['# 📥 Quillion v']);
  const file = Buffer.from(await (await fetch(asset.browser_download_url)).arrayBuffer());
  const apkFile = apk ? Buffer.from(await (await fetch(apk.browser_download_url)).arrayBuffer()) : null;
  const embed = {
    title: `📥 Quillion v${ver}`, color: BRAND, timestamp: when, url: rel.html_url, image: art('downloads'),
    description: apk
      ? 'The newest version - for your **PC** and your **Android phone**. Download the file below for your device.\n​'
      : 'The newest version - download **Quillion Setup.exe** below and run it.\n​',
    fields: [
      field('💻  PC - Quillion Setup.exe', '› Run it - no admin password needed\n› Windows may say *"Windows protected your PC"*: click **More info › Run anyway**\n› Remove it any time in Settings › Apps'),
      ...(apk ? [field('📱  Android - Quillion.apk', '› Open this channel **on your phone** and tap **Quillion.apk**\n› Allow your browser or Discord to *"install unknown apps"* when asked\n› Play Protect may warn because it\'s not from the Play Store: **More details › Install anyway**\n› Android 8 or newer · iPhone is not supported')] : []),
      field('📝  What\'s new', L('changelog'), true), field('📦  Size', `PC ${Math.round(file.length / 1024)} KB${apkFile ? ` · Android ${Math.round(apkFile.length / 1024)} KB` : ''}`, true),
    ],
    footer: footer('Released'),
  };
  const old = await botMessages(ctx, 'downloads');
  const form = new FormData();
  const attachments = [{ id: 0, filename: 'Quillion Setup.exe' }];
  if (apkFile) attachments.push({ id: 1, filename: 'Quillion.apk' });
  form.append('payload_json', JSON.stringify({ embeds: [embed], attachments, flags, components: siteButtons(ver) }));
  form.append('files[0]', new Blob([file]), 'Quillion Setup.exe');
  if (apkFile) form.append('files[1]', new Blob([apkFile]), 'Quillion.apk');
  var posted = await api('POST', `/channels/${ch.downloads}/messages`, null, form);
  for (const m of old) await api('DELETE', `/channels/${ch.downloads}/messages/${m.id}`);
  console.log(`Download posted, ${old.length} old download post(s) removed.`);
}
const jump = posted ? `https://discord.com/channels/${ctx.guild.id}/${ch.downloads}/${posted.id}` : rel.html_url;

// 2. changelog (kept as history)
if (ch.changelog && !downloadsOnly) {
  await removeOldPlainPosts(ctx, 'changelog', ['# 📝 Quillion v']);
  const post = { flags, embeds: [{
    title: `📝 Quillion v${ver}`, image: art('changelog'), color: BRAND, timestamp: when, url: rel.html_url,
    description: changes.length ? '​' : (rel.body || `A new version is out - see ${L('downloads')}.`).slice(0, 4000),
    fields: [...changes, field('​', `[**Download v${ver}**](${jump})`)],
    footer: footer(),
  }], components: siteButtons(ver) };
  // a before/after video for this version (site/video/v2.6.1.mp4) goes along with the changelog
  // Discord shows a video at its real size, so the chat gets the small one (v2.6.1-small.mp4); the website has full HD
  const small = new URL(`../site/video/v${ver}-small.mp4`, import.meta.url);
  const video = existsSync(small) ? small : new URL(`../site/video/v${ver}.mp4`, import.meta.url);
  if (existsSync(video)) {
    const name = `Quillion-v${ver}-before-after.mp4`, form = new FormData();
    form.append('payload_json', JSON.stringify({ ...post, attachments: [{ id: 0, filename: name }] }));
    form.append('files[0]', new Blob([readFileSync(video)], { type: 'video/mp4' }), name);
    await api('POST', `/channels/${ch.changelog}/messages`, null, form);
  } else await api('POST', `/channels/${ch.changelog}/messages`, post);
  console.log('Changelog posted.');
}

// 3. announcement
if (ch.announcements && !downloadsOnly) {
  const top = changes.length ? changes[0].value.split('\n').slice(0, 3).join('\n') + '\n\n' : '';
  const ping = quiet ? null : ctx.guild.roles.find((r) => /update pings/i.test(r.name)); // members who asked for a ping in #roles
  await api('POST', `/channels/${ch.announcements}/messages`, { flags, content: ping ? `<@&${ping.id}>` : undefined, allowed_mentions: { roles: ping ? [ping.id] : [] }, embeds: [{
    title: `🚀 Quillion v${ver} is out`, image: art('announcements'), color: BRAND, timestamp: when, url: jump,
    description: `${top ? 'Highlights:\n' + top : ''}📥 **Download:** ${L('downloads')}\n📝 **Everything new:** ${L('changelog')}`,
    footer: footer(),
  }], components: siteButtons(ver) });
  console.log('Announcement posted.');
}
