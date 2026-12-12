// Collects every post in #bug-reports and #ideas for the maker of Quillion, encrypted: this repository is public,
// but only the laptop with the private key can read the result (feedback-key.pub.pem can only lock, not open).
// No names or user ids are stored - only what was written, the tags and the votes.
import { readFileSync, writeFileSync } from 'node:fs';
import { randomBytes, createCipheriv, publicEncrypt, constants } from 'node:crypto';
import { api, context } from './lib.mjs';

const ctx = await context();
const active = (await api('GET', `/guilds/${ctx.guild.id}/threads/active`)).threads;
const out = { made: new Date().toISOString(), posts: [] };
for (const kind of ['bug-reports', 'ideas']) {
  const id = ctx.ch[kind];
  if (!id) { console.log(`No ${kind} channel.`); continue; }
  const forum = await api('GET', `/channels/${id}`);
  const tags = Object.fromEntries((forum.available_tags || []).map((t) => [t.id, t.name]));
  const old = (await api('GET', `/channels/${id}/threads/archived/public?limit=100`)).threads;
  const threads = [...new Map([...active.filter((t) => t.parent_id === id), ...old].map((t) => [t.id, t])).values()];
  for (const t of threads) {
    const msgs = (await api('GET', `/channels/${t.id}/messages?limit=100`)).reverse();
    const first = msgs.find((m) => m.id === t.id);
    out.posts.push({
      kind, id: t.id, title: t.name, tags: (t.applied_tags || []).map((x) => tags[x]).filter(Boolean),
      made: new Date(Number((BigInt(t.id) >> 22n) + 1420070400000n)).toISOString(), closed: !!(t.thread_metadata && t.thread_metadata.locked),
      votes: first ? (first.reactions || []).reduce((n, r) => n + (r.emoji.name === '👍' ? r.count : 0), 0) : 0,
      messages: msgs.filter((m) => m.content || (m.attachments || []).length).map((m) => ({
        by: m.author.bot ? 'bot' : m.author.id === t.owner_id ? 'poster' : 'someone else', at: m.timestamp,
        text: m.content.replace(/<@!?\d+>/g, '@someone'), files: (m.attachments || []).map((a) => a.url),
      })),
    });
  }
  console.log(`${kind}: ${threads.length} post(s)`);
}
const key = randomBytes(32), iv = randomBytes(12), c = createCipheriv('aes-256-gcm', key, iv);
const data = Buffer.concat([c.update(JSON.stringify(out), 'utf8'), c.final()]);
const lock = publicEncrypt({ key: readFileSync(new URL('./feedback-key.pub.pem', import.meta.url)), padding: constants.RSA_PKCS1_OAEP_PADDING, oaepHash: 'sha256' }, key);
writeFileSync('feedback.enc.json', JSON.stringify({ key: lock.toString('base64'), iv: iv.toString('base64'), tag: c.getAuthTag().toString('base64'), data: data.toString('base64') }));
