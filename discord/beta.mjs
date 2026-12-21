// New versions are for the Beta testers first. After BETA_HOURS they come out for everyone by themselves.
//   node discord/beta.mjs post      right after the build: puts the files in the private #beta-testers channel
//   node discord/beta.mjs publish   every 15 minutes (.github/workflows/beta.yml): is the time over? Then the release goes public
//   node discord/beta.mjs posted    after the post in Discord. Until then the notes hold a mark, so a post that failed is tried again
// <!-- not latest --> in the notes: it comes out for everyone, but the standard download stays the older version (see latest.yml).
// Until then the release is a draft on GitHub, which only the owner of the repository can see. The apps and the website look
// at public releases, so they do not know about a beta. The end time is written in the notes of the draft.
// The code of Quillion is public, so someone could always build a new version from it. This only keeps our own files private.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const BETA_HOURS = 24;
const MARK = /<!-- beta until (\d{13}) -->/, TODO = '<!-- discord post waiting -->';
export const notLatest = (rel) => /<!--\s*not latest\s*-->/i.test(rel.body || '');
/** A release that is public, but whose post in Discord did not work out yet. */
export const unposted = (rels) => rels.filter((r) => !r.draft && (r.body || '').includes(TODO)).reduce((a, r) => (a && newer(a.tag_name, r.tag_name) ? a : r), null);
export const mark = (now) => `<!-- beta until ${now + BETA_HOURS * 3600000} -->`;
export const until = (rel) => Number(((rel.body || '').match(MARK) || [])[1]) || 0;
const nums = (tag) => tag.replace(/^v/i, '').split('.').map(Number);
export const newer = (a, b) => { const x = nums(a), y = nums(b); for (let i = 0; i < 3; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0); return false; };
/** The beta that is waiting: only the newest one counts, so a fixed beta takes the place of the one with the bug. */
export function waiting(rels) {
  const out = rels.filter((r) => !r.draft && !r.prerelease).reduce((a, r) => (a && newer(a.tag_name, r.tag_name) ? a : r), null);
  return rels.filter((r) => r.draft && until(r) && (!out || newer(r.tag_name, out.tag_name))).reduce((a, r) => (a && newer(a.tag_name, r.tag_name) ? a : r), null);
}

/** Betas that a newer one replaced before they came out, oldest first. */
export function skipped(rels) {
  const top = waiting(rels);
  return rels.filter((r) => r.draft && until(r) && top && newer(top.tag_name, r.tag_name)).sort((a, b) => (newer(a.tag_name, b.tag_name) ? 1 : -1));
}

const repo = process.env.GITHUB_REPOSITORY, hub = async (method, path, body, raw) => {
  const r = await fetch(`https://api.github.com/repos/${repo}${path}`, { method, body: body && JSON.stringify(body), headers: { Authorization: `Bearer ${process.env.GH_TOKEN}`, Accept: raw ? 'application/octet-stream' : 'application/vnd.github+json', 'User-Agent': 'quillion-bot' } });
  if (!r.ok) throw new Error(`GitHub ${method} ${path} -> ${r.status} ${(await r.text()).slice(0, 300)}`); return raw ? Buffer.from(await r.arrayBuffer()) : r.json();
};
const bullets = (body) => (body || '').replace(/<!--[\s\S]*?-->/g, '').trim().slice(0, 3000);

async function post() {
  const { api, context } = await import('./lib.mjs'), { BRAND, art } = await import('./posts.mjs');
  const rel = waiting(await hub('GET', '/releases?per_page=30')); if (!rel) throw new Error('There is no beta waiting.');
  const ctx = await context(), chan = ctx.ch['beta-testers']; if (!chan) throw new Error('The #beta-testers channel is missing. Run the workflow "Update server" first.');
  const ver = rel.tag_name.replace(/^v/i, ''), end = Math.floor(until(rel) / 1000), role = ctx.guild.roles.find((r) => /beta tester/i.test(r.name)), quiet = /<!--\s*no ping\s*-->/i.test(rel.body || ''), ping = role && !quiet;
  const files = []; for (const a of rel.assets.filter((x) => /\.(exe|apk)$/i.test(x.name))) files.push([a.name.replace(/\./g, ' ').replace(/ (exe|apk)$/i, '.$1'), await hub('GET', `/releases/assets/${a.id}`, null, true)]);
  const form = new FormData();
  form.append('payload_json', JSON.stringify({ flags: quiet ? 4096 : 0, content: ping ? `<@&${role.id}>` : undefined, allowed_mentions: { roles: ping ? [role.id] : [] }, attachments: files.map(([filename], id) => ({ id, filename })), embeds: [{
    title: `🧪 Beta: Quillion v${ver}`, color: BRAND, image: art('downloads'), footer: ctx.footer(`Beta v${ver}`),
    description: `**Only for you, until <t:${end}:f>.** That is <t:${end}:R>. Then it comes out for everyone by itself.\n\nFound a bug? Tell us in this channel. Please do not share the files.\n\n${bullets(rel.body)}`,
  }] }));
  files.forEach(([name, data], i) => form.append(`files[${i}]`, new Blob([data]), name));
  await api('POST', `/channels/${chan}/messages`, null, form); console.log(`Beta v${ver} posted with ${files.map((f) => f[0]).join(' and ')}, until ${new Date(end * 1000).toISOString()}.`);
}

async function publish() {
  const rels = await hub('GET', '/releases?per_page=30'), rel = waiting(rels), now = process.env.NOW === '1', say = (x, out = 'no') => { console.log(x); if (process.env.GITHUB_OUTPUT) writeFileSync(process.env.GITHUB_OUTPUT, `out=${out}\n`, { flag: 'a' }); };
  if (!rel || (!now && until(rel) > Date.now())) {
    const again = unposted(rels); // the last run made it public, and then the post in Discord failed
    if (again) { writeFileSync('event.json', JSON.stringify({ release: again })); return say(`${again.tag_name} is public, but not posted in Discord yet.`, 'yes'); }
  }
  if (!rel) return say('No beta is waiting.');
  if (!now && until(rel) > Date.now()) return say(`Beta ${rel.tag_name} has ${Math.ceil((until(rel) - Date.now()) / 3600000)} hours left.`);
  if (now) for (const r of skipped(rels)) { await hub('PATCH', `/releases/${r.id}`, { draft: false, make_latest: 'false', body: r.body.replace(MARK, '').trim() + '\n' }); console.log(`${r.tag_name} is public too.`); }
  const done = await hub('PATCH', `/releases/${rel.id}`, { draft: false, make_latest: notLatest(rel) ? 'false' : 'true', body: `${rel.body.replace(MARK, '').trim()}\n${TODO}\n` });
  writeFileSync('event.json', JSON.stringify({ release: done })); say(`${done.tag_name} is out for everyone${notLatest(rel) ? ', but it is not the standard download' : ''}.`, 'yes'); // release.mjs posts it in Discord after this
}

/** The post in Discord worked: take the mark away. */
async function posted() {
  const { release } = JSON.parse(readFileSync('event.json', 'utf8')); if (!(release.body || '').includes(TODO)) return;
  await hub('PATCH', `/releases/${release.id}`, { body: release.body.replace(TODO, '').trim() + '\n' }); console.log(`${release.tag_name} is posted.`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const what = process.argv[2];
  if (what === 'mark') { const f = process.argv[3], t = readFileSync(f, 'utf8'); writeFileSync('notes.md', `${t.trim()}\n${mark(Date.now())}\n`); }
  else if (what === 'post') await post(); else if (what === 'publish') await publish(); else if (what === 'posted') await posted(); else throw new Error('Say post, publish, posted or mark.');
}
