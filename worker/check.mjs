// After a deploy: asks the live bot to improve one example text, to see that the AI still answers.
// The pass it makes is of the kind 'check'. It works for one minute and only for this, never for the admin panel.
import { createHmac } from 'node:crypto';
const url = process.argv[2], key = createHmac('sha256', process.env.DISCORD_TOKEN.trim()).update('quillion admin panel v1').digest();
const body = Buffer.from(JSON.stringify({ k: 'check', u: '000000000000000000', e: Math.floor(Date.now() / 1000) + 60 })).toString('base64url');
const pass = `${body}.${createHmac('sha256', key).update(body).digest('base64url')}`, line = (x) => String(x).replace(/%/g, '%25').replace(/\r?\n/g, '%0A');
const samples = [
  { kind: 'news', style: 'normal', emoji: true, title: 'overlays', text: 'hey guys we make 2 seperate overlays now one for fps and one for music u asked for it. it comes in the next update, tell us in ideas what u want more' },
  { kind: 'news', style: 'short', emoji: false, title: 'nieuwe website', text: 'de website is vernieuwd, hij is sneller en cleaner. kijk op https://quillion-optimizer.pages.dev en zeg wat je ervan vindt' },
  { kind: 'partner', style: 'hype', emoji: true, title: '', text: 'minecraft server with smp and bedwars, friendly ppl, around 200 members' },
];
for (const v of samples) {
  let d = {};
  for (let i = 0; i < 4 && !d.text; i++) {
    if (i) await new Promise((r) => setTimeout(r, 4000));
    try { d = await (await fetch(url + '/panel/api', { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + pass }, body: JSON.stringify({ op: 'check', v }) })).json(); } catch (e) { d = { error: e.message }; }
  }
  // not fatal: the bot and the panel work without the AI too
  console.log(d.text ? `::notice title=AI works (${v.style})::${line(`${d.title}\n\n${d.text}\n\nCheck: ${JSON.stringify(d.check)}`)}` : `::warning title=AI does not answer::${line(`${d.error || 'no answer'} ${d.why || ''}`)}`);
}
