// node discord/posts.test.mjs - every panel must fit in one Discord message, also with more plugins than we have now. Reaches nothing.
import { readdirSync, existsSync, readFileSync } from 'node:fs'; import { infoPosts, parts, letters, setEmojis } from './posts.mjs';
setEmojis(Object.fromEntries(readdirSync(new URL('./icons/', import.meta.url)).filter((f) => f.endsWith('.png')).map((f) => [f.slice(0, -4), { id: '1234567890123456789', name: 'q_' + f.slice(0, -4) }]))); // our icons count as letters too
let bad = 0; const ok = (n, c, x = '') => { if (!c) bad++; console.log((c ? 'ok   ' : 'FAIL ') + n, c ? '' : x); };
const root = new URL('../plugins/', import.meta.url), json = (f) => JSON.parse(readFileSync(new URL(f, root), 'utf8').replace(/^\ufeff/, ''));
const PLUGINS = readdirSync(root).filter((d) => existsSync(new URL(`${d}/plugin.json`, root))).map((d) => json(`${d}/plugin.json`)), SOON = json('soon.json');
const make = (list) => infoPosts({ L: (k) => '#' + k, U: (k) => 'https://x.test/' + k, REPO: 'a/b', REPO_URL: 'https://x.test', PLUGINS: list, SOON });
for (const [key, first, , second] of make(PLUGINS)) for (const p of [first, second].filter(Boolean)) ok(`${key}: ${parts(p)} parts, ${letters(p)} letters`, parts(p) <= 40 && letters(p) <= 4000);
const more = (n) => [...PLUGINS, ...Array.from({ length: n }, (_, i) => ({ ...PLUGINS[i % PLUGINS.length], id: 'extra' + i, name: 'Extra ' + i }))];
for (const n of [1, 2, 5, 11]) { const p = make(more(n)).find(([k]) => k === 'plugins')[1]; ok(`plugins, ${PLUGINS.length + n} of them: ${parts(p)} parts, ${letters(p)} letters`, parts(p) <= 40 && letters(p) <= 4000); ok('  each one can be downloaded', more(n).every((x) => JSON.stringify(p).includes(`/plugins/${x.id}.qln`))); }
console.log(bad ? bad + ' FAILED' : 'ALL GOOD'); process.exit(bad ? 1 : 0);
