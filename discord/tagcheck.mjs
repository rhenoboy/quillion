// Plugins made by members stay public only while their maker wears our server tag (QLN). A plugin with "maker" in its
// plugin.json (a Discord user id) is left out of the public list when that person does not wear the tag.
//   node discord/tagcheck.mjs site/plugins      (the website build: removes them from index.json and the folder)
import { readFileSync, writeFileSync, rmSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { api } from './lib.mjs';

const guild = JSON.parse(readFileSync(new URL('./channels.json', import.meta.url), 'utf8')).guild;
const seen = new Map();
/** Does this person wear the tag of our server? (asked once per run) */
export async function wears(id) {
  if (!/^\d{15,22}$/.test(String(id || ''))) return true; // no maker: a plugin of our own team
  if (!seen.has(id)) seen.set(id, api('GET', `/users/${id}`).then((u) => { const t = u.primary_guild || u.clan || {}; return Boolean(t.identity_enabled && t.identity_guild_id === guild); }).catch(() => true)); // can not ask: keep it
  return seen.get(id);
}

if (process.argv[2]) {
  const dir = process.argv[2], file = join(dir, 'index.json');
  if (!existsSync(file)) { console.log('No plugin list to check.'); process.exit(0); }
  const list = JSON.parse(readFileSync(file, 'utf8')), keep = [];
  for (const p of list.plugins || []) {
    if (await wears(p.maker)) { keep.push(p); continue; }
    rmSync(join(dir, `${p.id}.qln`), { force: true });
    console.log(`::notice title=Plugin not public::${p.name} - its maker does not wear the QLN tag.`);
  }
  writeFileSync(file, JSON.stringify({ ...list, plugins: keep }, null, 2));
  console.log(`${keep.length} of ${(list.plugins || []).length} plugins are public.`);
}
