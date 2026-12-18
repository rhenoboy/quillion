// node worker/test.mjs - every test of the bot, against a pretend Discord. Nothing here reaches the real server.
// Makes one plain file of the Worker (the html pages as text, some inner functions exported) and runs the tests next to it.
import { readFileSync, writeFileSync, mkdtempSync, rmSync, readdirSync, copyFileSync } from 'node:fs'; import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os'; import { join, dirname } from 'node:path'; import { fileURLToPath, pathToFileURL } from 'node:url';
const here = dirname(fileURLToPath(import.meta.url)), root = dirname(here), dir = mkdtempSync(join(tmpdir(), 'qbot')), page = (n) => JSON.stringify(readFileSync(join(here, 'src', n), 'utf8'));
const inner = 'reviewPanel, statusPanel, reviewOf, readPluginToken, pluginToken, pluginApi, pluginButtons, statusLine, tickets, translate, helpOne, callTeam, teamAnswer, askAi, panelTicketAct, ticketHelper, ticketPdf, releaseQuarantine, embedOf';
let src = readFileSync(join(here, 'src', 'index.js'), 'utf8');
src = src.replace("import PANEL_HTML from './panel.html';", () => `const PANEL_HTML = ${page('panel.html')};`).replace("import PLUGIN_HTML from './plugin.html';", () => `const PLUGIN_HTML = ${page('plugin.html')};`)
  .replaceAll("'../../discord/", `'${pathToFileURL(join(root, 'discord')).href}/`);
writeFileSync(join(dir, 'w.mjs'), `${src}\nexport { ${inner} };\nexport const setOrigin = (o) => { ORIGIN = o; };\nexport const T = { aiCheck, betaWatch, chatCode, downloadButton, makeToken };\n`);
const tests = readdirSync(here).filter((f) => f.endsWith('.test.mjs')); for (const f of tests) copyFileSync(join(here, f), join(dir, f));
const run = (f) => new Promise((done) => { let out = ''; const p = spawn(process.execPath, [join(dir, f), root], { cwd: root }); for (const s of [p.stdout, p.stderr]) s.on('data', (d) => { out += d; }); p.on('close', (code) => done({ f, code, out })); });
const all = await Promise.all(tests.map(run)), bad = all.filter((r) => r.code);
for (const r of all) console.log(`${r.code ? 'FAIL' : 'ok  '} ${r.f}${r.code ? '\n' + r.out.slice(-3000) : ''}`);
rmSync(dir, { recursive: true, force: true }); process.exit(bad.length ? 1 : 0);
