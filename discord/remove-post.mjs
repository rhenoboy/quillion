// Removes the bot's posts in one channel whose embed title contains some text.
//   node discord/remove-post.mjs changelog "v2.5.1"
import { api, context } from './lib.mjs';
const [key, text] = process.argv.slice(2);
const ctx = await context();
const id = ctx.ch[key];
if (!id) throw new Error(`No #${key} channel`);
let n = 0;
for (const m of await api('GET', `/channels/${id}/messages?limit=30`)) {
  if (m.author.id !== ctx.me.id || !(m.embeds || []).some((e) => (e.title || '').includes(text))) continue;
  await api('DELETE', `/channels/${id}/messages/${m.id}`);
  n++;
}
console.log(`#${key}: removed ${n} post(s) with "${text}".`);
