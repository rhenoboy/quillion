// Everything the server boosts unlock, set up by the bot: emojis, stickers, role icons and gradients, the best voice
// quality and a lounge for boosters. Runs after sync.mjs; only adds what is missing, and skips what the boost level does not allow.
import { readdirSync, readFileSync } from 'node:fs';
import { api, context, field, botMessages } from './lib.mjs';

const ctx = await context(), g = ctx.guild.id, guild = await api('GET', `/guilds/${g}`);
const dir = new URL('./boost/', import.meta.url), files = readdirSync(dir), has = (f) => guild.features.includes(f);
console.log(`Level ${guild.premium_tier}, ${guild.premium_subscription_count} boosts. ${guild.features.join(', ')}`);
const step = async (name, fn) => { try { await fn(); } catch (e) { console.log(`::warning title=Boost perks::${name}: ${e.message.slice(0, 250)}`); } };

// emojis: emoji_<name>.png
const emojis = await api('GET', `/guilds/${g}/emojis`);
for (const f of files.filter((x) => x.startsWith('emoji_'))) {
  const name = f.slice(6, -4);
  if (!emojis.some((e) => e.name === name)) await step(`emoji ${name}`, async () => {
    emojis.push(await api('POST', `/guilds/${g}/emojis`, { name, image: `data:image/png;base64,${readFileSync(new URL(f, dir)).toString('base64')}` }));
    console.log(`emoji :${name}:`);
  });
}
// stickers: sticker_<key>.png
const STICKERS = { boosted: ['Boosted', 'More FPS', 'zap'], gg: ['GG', 'Well played', 'video_game'], nolag: ['No lag', 'Lag? Not today', 'no_entry'], thanks: ['Thanks', 'Thanks for the boost!', 'gem'] };
const stickers = await api('GET', `/guilds/${g}/stickers`);
for (const [key, [name, description, tags]] of Object.entries(STICKERS)) {
  if (stickers.some((s) => s.name === name)) continue;
  await step(`sticker ${name}`, async () => {
    const form = new FormData();
    form.append('name', name); form.append('description', description); form.append('tags', tags);
    form.append('file', new Blob([readFileSync(new URL(`sticker_${key}.png`, dir))], { type: 'image/png' }), `${key}.png`);
    await api('POST', `/guilds/${g}/stickers`, null, form);
    console.log(`sticker ${name}`);
  });
}
// soundboard: sound_<key>.mp3 (made for this server, see the names below)
const SOUNDS = { quillion: ['Quillion', '⚡'], boost: ['Boost', '🚀'], gg: ['GG', '🏆'], nolag: ['No lag', '🚫'] };
const sounds = (await api('GET', `/guilds/${g}/soundboard-sounds`)).items;
for (const [key, [name, emoji_name]] of Object.entries(SOUNDS)) {
  if (!sounds.some((s) => s.name === name)) await step(`sound ${name}`, async () => {
    await api('POST', `/guilds/${g}/soundboard-sounds`, { name, emoji_name, volume: 0.7, sound: `data:audio/mpeg;base64,${readFileSync(new URL(`sound_${key}.mp3`, dir)).toString('base64')}` });
    console.log(`sound ${name}`);
  });
}
// roles: the emoji in front of the name becomes the icon next to people's names; a few get a colour gradient
const booster = guild.roles.find((r) => r.tags && 'premium_subscriber' in r.tags);
const GRADIENT = [[/moderator/i, 0x3ba5ff, 0x7c5cff], [/partner$/i, 0x5865f2, 0x35d0c0], [/beta tester/i, 0x35d07f, 0xc6f04f],
  [/laptop/i, 0x3498db, 0x6fe3ff], [/(?<!potato )pc$/i, 0x9b59b6, 0x5b8cff], [/gamer/i, 0xe91e63, 0xff8a5c], [/music lover/i, 0xf1c40f, 0xff7ac6], [/night owl/i, 0x2f6fd0, 0xa48bfa],
  [/fps hunter/i, 0xe67e22, 0xff4d4d], [/potato pc/i, 0xc27c0e, 0xf2d06b]];
for (const r of guild.roles) {
  if (r.id === g || (r.managed && r !== booster)) continue;
  const icon = r === booster ? '💎' : (r.name.match(/^(\p{Extended_Pictographic}(?:\uFE0F|\u200D\p{Extended_Pictographic})*)/u) || [])[1];
  if (has('ROLE_ICONS') && icon && !r.icon && !r.unicode_emoji) await step(`icon of ${r.name}`, async () => { await api('PATCH', `/guilds/${g}/roles/${r.id}`, { unicode_emoji: icon }); console.log(`icon ${icon} for ${r.name}`); });
  if (!has('ENHANCED_ROLE_COLORS') || (r.colors && r.colors.secondary_color)) continue;
  const grad = GRADIENT.find(([re]) => re.test(r.name));
  const colors = r === booster ? { primary_color: 11127295, secondary_color: 16759788, tertiary_color: 16761760 } // Discord's holographic style
    : grad ? { primary_color: grad[1], secondary_color: grad[2], tertiary_color: null } : null;
  if (colors) await step(`colours of ${r.name}`, async () => { await api('PATCH', `/guilds/${g}/roles/${r.id}`, { colors }); console.log(`gradient for ${r.name}`); });
}
// voice: the best quality this level allows
const best = [96000, 128000, 256000, 384000][guild.premium_tier];
const chans = await api('GET', `/guilds/${g}/channels`);
for (const c of chans.filter((x) => x.type === 2 && x.bitrate < best)) await step(`sound of ${c.name}`, async () => { await api('PATCH', `/channels/${c.id}`, { bitrate: best }); console.log(`${c.name}: ${best / 1000} kbps`); });

// 💎 boosters: a lounge only boosters and the team can see
if (booster) await step('boosters channel', async () => {
  let ch = chans.find((c) => c.type === 0 && /boosters$/.test(c.name));
  if (!ch) {
    const cat = chans.find((c) => c.type === 4 && /community/i.test(c.name)), allow = String(0x400 | 0x800 | 0x10000 | 0x8000 | 0x4000 | 0x40);
    const team = guild.roles.filter((r) => /owner|moderator/i.test(r.name));
    ch = await api('POST', `/guilds/${g}/channels`, { name: '💎｜boosters', type: 0, parent_id: cat && cat.id, topic: 'Thank you for boosting Quillion! Only boosters and the team can see this.',
      permission_overwrites: [{ id: g, type: 0, allow: '0', deny: '1024' }, ...[booster, ...team].map((r) => ({ id: r.id, type: 0, allow, deny: '0' }))] });
    console.log('made the boosters channel');
  }
  ctx.ch.boosters = ch.id;
  const old = (await botMessages(ctx, 'boosters')).filter((m) => m.embeds.length).pop();
  const e = (n) => { const x = emojis.find((y) => y.name === n); return x ? `<:${x.name}:${x.id}>` : ''; };
  await api(old ? 'PATCH' : 'POST', `/channels/${ch.id}/messages${old ? `/${old.id}` : ''}`, { embeds: [{
    title: '💎  Thank you for boosting!', color: 0xa48bfa, thumbnail: ctx.icon ? { url: ctx.icon } : undefined,
    description: 'Your boosts give this server its banner, emojis, stickers, the best call quality and our own link: **discord.gg/quillion**\n​',
    fields: [
      field(`${e('q_diamond')}  What you get`, `› This private lounge with the team\n› ${has('ENHANCED_ROLE_COLORS') ? 'A holographic name and the' : 'The'} 💎 icon next to your name\n› First look at new Quillion features`, false),
      field(`${e('q_boost')}  Wear the QLN tag`, 'Open your Discord settings › **Profiles** › **Server Tag** and pick Quillion: ⚡ **QLN** shows next to your name in every server. Everyone here can use it.', false),
      field(`${e('q_mic')}  Say what you think`, 'Tell us here what you would like to see next - we read everything.', false),
    ], footer: ctx.footer('You are awesome') }] });
});
// The QLN tag news: posted once, silently. The date makes sure it can never come back later.
if (Date.now() < Date.parse('2026-12-14')) await step('tag news', async () => {
  const title = '⚡  Our own server tag: QLN';
  if ((await botMessages(ctx, 'announcements')).some((m) => m.embeds.some((x) => x.title === title))) return;
  await api('POST', `/channels/${ctx.ch.announcements}/messages`, { flags: 4096, allowed_mentions: { parse: [] }, embeds: [{
    title, color: 0xa48bfa, thumbnail: ctx.icon ? { url: ctx.icon } : undefined,
    description: 'Thanks to everyone who boosted, Quillion now has its own tag. Wear it and ⚡ **QLN** shows next to your name in every server.',
    fields: [
      field('🏷️  How to wear it', 'Discord settings › **Profiles** › **Server Tag** › pick **Quillion**', false),
      field('✨  Also new', '› 12 emojis, 4 stickers and 4 soundboard sounds\n› Colour gradients and icons for the roles\n› The best call quality Discord has\n› A private lounge for boosters', false),
      field('🔗  Invite your friends', '**discord.gg/quillion**', false),
    ], footer: ctx.footer('Thank you for boosting') }] });
  console.log('tag news posted');
});
// The new website video: posted once, silently. The date makes sure it can never come back later.
if (Date.now() < Date.parse('2026-12-15')) await step('website news', async () => {
  const title = 'The website has a new look';
  if ((await botMessages(ctx, 'announcements')).some((m) => m.embeds.some((x) => x.title === title))) return;
  const form = new FormData();
  form.append('payload_json', JSON.stringify({ flags: 4096, allowed_mentions: { parse: [] }, embeds: [{
    title, url: 'https://quillion-optimizer.pages.dev', color: 0x6cb6ff,
    description: 'Calmer, one colour, and real pictures of the app. Watch the video to see what changed.',
    fields: [
      field('New on the site', '› Try the crosshair right on the page\n› A privacy page that shows what goes online\n› Works properly on your phone', false),
      field('Tell us what you think', ctx.L('general'), false),
    ], footer: ctx.footer('quillion-optimizer.pages.dev') }] }));
  form.append('files[0]', new Blob([readFileSync(new URL('./media/new-website.mp4', import.meta.url))], { type: 'video/mp4' }), 'quillion-new-website.mp4');
  await api('POST', `/channels/${ctx.ch.announcements}/messages`, null, form);
  console.log('website news posted');
});
console.log('Boost perks done.');
