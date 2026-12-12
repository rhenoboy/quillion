// Run on the maker's laptop: node discord/feedback-read.mjs   -> all bugs and ideas from Discord, newest first
import { readFileSync } from 'node:fs';
import { createDecipheriv, privateDecrypt, constants } from 'node:crypto';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { execFileSync } from 'node:child_process';
const pem = readFileSync(process.env.FEEDBACK_KEY || join(homedir(), 'Documents', 'Quillion feedback key', 'feedback-private.pem'));
const repo = new URL('..', import.meta.url);
execFileSync('git', ['fetch', '-q', 'origin', '+feedback:refs/remotes/origin/feedback'], { cwd: repo });
const j = JSON.parse(execFileSync('git', ['show', 'origin/feedback:feedback.enc.json'], { cwd: repo, maxBuffer: 1 << 28 }));
const b = (x) => Buffer.from(x, 'base64');
const key = privateDecrypt({ key: pem, padding: constants.RSA_PKCS1_OAEP_PADDING, oaepHash: 'sha256' }, b(j.key));
const d = createDecipheriv('aes-256-gcm', key, b(j.iv)); d.setAuthTag(b(j.tag));
const all = JSON.parse(Buffer.concat([d.update(b(j.data)), d.final()]).toString('utf8'));
console.log(`Collected ${all.made} - ${all.posts.length} post(s)`);
for (const p of all.posts.sort((a, z) => (a.made < z.made ? 1 : -1))) {
  console.log(`\n[${p.kind}] ${p.title}  (${p.made.slice(0, 10)}, votes ${p.votes}${p.tags.length ? ', ' + p.tags.join('/') : ''}${p.closed ? ', closed' : ''})`);
  for (const m of p.messages) console.log(`  ${m.by}: ${m.text}${m.files.length ? `  [${m.files.length} file(s): ${m.files.join(' ')}]` : ''}`);
}
