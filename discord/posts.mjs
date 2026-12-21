// The info panel of every channel, all in one calm style (Discord "components v2"): a banner (site/dc/b/<name>.png),
// a title, lines with our own line icons (discord/icons, uploaded as the bot's emoji) and the button right next to them.
// Change a text here, push, and Discord updates itself. Button ids (dl:, rl:, tk:, ap:) are answered by worker/src/index.js.
export const SITE = 'https://quillion-optimizer.pages.dev', BRAND = 0x6cb6ff;
export const COLOR = { gold: 0xffc94d, green: 0x5fd39a, red: 0xff6b6b, pink: 0xff8fd0 };
/** The banner of a channel (also used under release and news posts). */
export const art = (name) => ({ url: `${SITE}/dc/b/${name}.gif?v=4` }); // moving banners in the colour of the channel (tiktok/dcbanner.html)
import { TINT } from './v2.mjs';
export const V2 = 1 << 15; // message flag: the message is made of components

// ---- our own icons: sync.mjs uploads discord/icons/*.png as the bot's emoji and tells us their ids
let EM = {};
export const setEmojis = (m) => { EM = m || {}; };
export const ic = (k) => (EM[k] ? `<:${EM[k].name}:${EM[k].id}>` : '');
const be = (k) => (EM[k] ? { id: EM[k].id, name: EM[k].name } : undefined);

// ---- building blocks
export const text = (...lines) => ({ type: 10, content: lines.flat().join('\n') });
export const sep = (big) => ({ type: 14, divider: true, spacing: big ? 2 : 1 });
const media = (name) => ({ type: 12, items: [{ media: { url: art(name).url } }] });
/** A line with an icon, a bold title and a short text, and its button on the right. */
export const sec = (icon, title, body, button) => ({ type: 9, components: [text(`${ic(icon)} **${title}**${body ? '\n' + body : ''}`)], accessory: button });
export const item = (icon, title, body) => text(`${ic(icon)} **${title}**${body ? '\n' + body : ''}`);
export const link = (label, url, icon) => ({ type: 2, style: 5, label, url, emoji: be(icon) });
export const btn = (custom_id, label, icon, style = 1) => // full blue; links stay grey (Discord decides that)
  ({ type: 2, style, custom_id, label, emoji: be(icon) });
export const row = (...components) => ({ type: 1, components });
/** One panel: the banner, then the parts. Send as { flags: V2, components: panel(...) }. */
export const panel = (banner, ...parts) => [{ type: 17, accent_color: TINT[banner] || BRAND, components: [...(banner ? [media(banner)] : []), ...parts.flat(), translateRow()] }];
/** Under every panel: only you see the translation, in the language of your country (worker: tr:). */
export const translateRow = () => row(btn('tr:msg', 'In my language', 'globe'));
export const head = (title, ...intro) => text(`## ${title}`, ...intro);
export const foot = (...lines) => text(lines.map((l) => `-# ${l}`));

/** Download buttons are buttons of the bot (worker/src/index.js remembers who clicked), so this note always stands near them. */
export const DL_NOTE = 'The team can see who clicks Download. Names are deleted after 30 days.';
export const download = (from) => btn(`dl:${from}`, 'Download', 'download', 1);

const PLUGIN_ICON = { ping: 'wifi', colors: 'palette', lyrics: 'music', crosshair: 'crosshair', getapps: 'download', fasterapps: 'rocket', launcher: 'gamepad', planner: 'calendar', potato: 'laptop',
  aimready: 'crosshair', aimlab: 'star', fncomp: 'gamepad', cs2config: 'code', robloxfps: 'rocket', fivemfix: 'setup', shaderclean: 'bolt', gamemodeplus: 'rocketlaunch', sessionstats: 'clock', serverpicker: 'globe' };

/** The news post about Quillion Browser (sync.mjs sends it once). */
export const browserNews = () => panel('announcements',
  head('New: Quillion Browser', 'A browser for Windows that you can rebuild yourself. It is a separate app, next to the Quillion optimizer.'), sep(),
  item('setup', 'Move every button', 'Tabs on the top, bottom, left or right. Add blocks or take them away.'),
  item('palette', 'Make it yours', 'Seven themes, your own background, colors and animations, or your own CSS.'),
  item('clock', 'Tabs go to sleep', 'Tabs you do not use fall asleep and later give their memory back.'),
  { type: 12, items: ['build', 'tower', 'sherbet'].map((n) => ({ media: { url: `${SITE}/img/browser-${n}.webp` } })) }, sep(),
  item('help', 'Good to know', 'This is the first version (1.0.0). No extensions, sync, saved passwords or private windows yet. The app is not signed, so Windows will probably warn you. It is a zip: unzip it and open **Quillion Browser.exe**.'),
  row(link('Open the page', `${SITE}/browser`, 'globe'), link('View the code', 'https://github.com/rhenoboy/quillion-browser', 'github')),
  foot('Free and open source. Only download it from our website.'));

/** [channel, panel, old plain-text posts it replaces, a second panel under it] */
/** How many parts Discord counts in a message (it allows 40), and how many letters (4000). */
export const parts = (cs) => (cs || []).reduce((n, c) => n + 1 + parts(c.components) + (c.accessory ? 1 : 0), 0);
export const letters = (cs) => (cs || []).reduce((n, c) => n + (c.type === 10 ? c.content.length : 0) + letters(c.components), 0);

export function infoPosts({ L, U, REPO, REPO_URL, PLUGINS = [], SOON = [] }) {
  const verify = `\`\`\`\ngh attestation verify "Quillion.Setup.exe" --repo ${REPO}\n\`\`\``;
  // one text per group and the buttons under it: a message can have 40 parts, and this way about 20 plugins fit
  // more plugins than that? Then the name is the download link and there are no buttons, and with even more only the names:
  // Discord refuses a panel that is too big, and then nothing of it changes any more
  const plugs = (title, list, buttons, about = true) => (list.length ? [text(`### ${title}`, ...list.map((p) => `${ic(PLUGIN_ICON[p.id] || 'plugin')} ${buttons ? `**${p.name}**` : `**[${p.name}](${SITE}/plugins/${p.id}.qln)**`}${about ? `\n${p.about}` : ''}`)),
    ...(!buttons ? [] : Array.from({ length: Math.ceil(list.length / 5) }, (_, i) => row(...list.slice(i * 5, i * 5 + 5).map((p) => link(p.name, `${SITE}/plugins/${p.id}.qln`, 'download'))))), sep()] : []);
  const fits = (make) => [make(true, true), make(true, false), make(false, false)].find((p) => parts(p) <= 40 && letters(p) <= 4000) || make(false, false, false);
  return [
    ['welcome', panel('welcome',
      head('Welcome to Quillion', 'A free, open source app that gets your Windows PC ready for gaming.'), sep(),
      sec('rules', 'Read the rules', 'Short and simple, so everyone has a good time.', link('Rules', U('rules'), 'link')),
      sec('roles', 'Pick your roles', 'Update pings, giveaways and more.', link('Roles', U('roles'), 'link')),
      sec('download', 'Get Quillion', 'The newest version, built straight from our code.', download('welcome')),
      sec('help', 'Need help?', `Ask in ${L('help')}, or talk to the team in private.`, btn('tk:open:help', 'Open ticket', 'ticket')),
      sep(), item('tag', 'Wear our tag', 'Discord settings, **Profiles**, **Server Tag**, Quillion. Then `QLN` shows next to your name.'),
      sep(), foot('Invite your friends: discord.gg/quillion', DL_NOTE)), ['# Welcome to Quillion']],

    ['rules', panel('rules',
      head('Server rules', 'Short and simple, so everyone has a good time here.'), sep(),
      text('**1.** Be kind. No insults, hate or harassment.', '**2.** No spam, ads or links to cracked software.', `**3.** Only download Quillion from ${L('downloads')}, never from a DM.`,
        '**4.** Never share passwords, codes or private details.', `**5.** Use the right channel: questions in ${L('help')}, bugs in ${L('bug-reports')}, ideas in ${L('ideas')}.`,
        '**6.** English only, so everyone can follow.', '**7.** Follow the Discord Terms of Service.'),
      sep(), item('stop', 'If you break a rule', 'First a warning, then a timeout or a ban.')), ['# 📜 Server rules']],

    ['roles', panel('roles',
      head('Roles', 'Click a button to get a role. Click it again to remove it.'), sep(),
      sec('bell', 'Update pings', 'When a new version of Quillion is out.', btn('rl:updates', 'Update pings', 'bell', 1)),
      sec('gift', 'Giveaway pings', `When something starts in ${L('giveaways')}.`, btn('rl:giveaways', 'Giveaway pings', 'gift', 1)),
      sep(), item('setup', 'What you play on'), row(btn('rl:laptop', 'Laptop', 'laptop'), btn('rl:pc', 'PC', 'setup')),
      item('members', 'About you', 'Pick as many as you like.'),
      row(btn('rl:gamer', 'Gamer', 'gamepad'), btn('rl:music', 'Music Lover', 'music'), btn('rl:night', 'Night Owl', 'star'), btn('rl:fps', 'FPS Hunter', 'rocket'), btn('rl:potato', 'Potato PC', 'laptop'))), []],

    ['help', panel('help',
      head('Help', 'Most problems are fixed in a minute. Find yours below.'), sep(),
      item('shield', 'Windows protected your PC', `Quillion is not signed yet, so Windows does not know it. Click **More info**, then **Run anyway**. Only use the file from ${L('downloads')}.`),
      item('bug', 'My antivirus flags it', `That is a guess by a scanner, not a known virus. The full story is in ${L('is-it-safe')}.`),
      item('key', 'Some features need administrator rights', 'Click **Restart as admin** in Quillion and say **Yes**. The FPS counter and deep RAM cleaning need this.'),
      item('gamepad', 'The FPS overlay shows -- or nothing', 'Restart Quillion as admin, play in borderless or windowed mode, and press `Ctrl + Shift + F`.'),
      item('music', 'Spotify will not play', 'Install the Spotify app, log in, and start one song there first.'),
      item('chat', 'A second Discord runs as administrator', 'Quit Discord next to the clock (right-click, **Quit Discord**) and start it again normally.'),
      sep(),
      item('changelog', 'A tweak did nothing', 'Some tweaks work after you sign out or restart. Look for the small badge next to the tweak.'),
      item('check', 'I want to undo everything', '*Optimize, PC*: **Restore defaults**, and *Optimize, Laptop*: **Undo all**.'),
      item('laptop', 'My laptop falls asleep', '*Optimize, Laptop, Stay awake & sleep*: **Keep my laptop awake**.'),
      item('download', 'The installer says Quillion is still open', 'Close Quillion, also the admin window, and run the installer again.'),
      sep(),
      sec('ticket', 'Still stuck?', `Ask everyone in ${L('general')}, report a bug in ${L('bug-reports')}, or talk to the team in private.`, btn('tk:open:help', 'Open ticket', 'ticket', 1))), ['## ❓ How to get help fast']],

    ['tickets', panel('tickets',
      head('Talk to the team', 'A private channel that only you and the team can see.'), sep(),
      sec('help', 'Help with Quillion', 'Crashes, errors, slow games, or something that does not work.', btn('tk:open:help', 'Open ticket', 'ticket', 1)),
      sec('bug', 'Report a bug', 'What did you do, and what happened? Add your Quillion and Windows version.', btn('tk:open:bug', 'Open ticket', 'ticket')),
      sec('stop', 'Report a member', 'Who, what happened, and where. Links help.', btn('tk:open:report', 'Open ticket', 'ticket', 4)),
      sec('partners', 'Partnership', 'Work together, shoutouts or giveaways with your server.', btn('tk:open:partner', 'Open ticket', 'ticket')),
      sec('chat', 'Something else', 'Anything that is not in the list above.', btn('tk:open:other', 'Open ticket', 'ticket')),
      sep(), foot(`Quick question? ${L('help')} is often faster. We never ask for your password or money.`)), []],

    ['is-it-safe', panel('safe',
      head('Is Quillion safe?', 'We say yes, but you do not have to believe us. Here is what a scanner can flag, why, and how to check it yourself.'), sep(),
      text(`### ${ic('stop')} 20 December 2026: Windows Defender can remove v3.5.2`,
        'Defender now flags v3.5.2 as `Wacatac.B!ml`, and it can delete Quillion from your PC. It happened to us too.',
        '**What we know:** GitHub confirms that this file was built from our public code. We think it is a false alarm, but we can not promise that until Microsoft has looked at it.',
        '**What to do:** leave Defender on. Do not restore Quillion and do not make an exception for now. The download is **v3.5.0** again. Defender found nothing in it when we scanned it on 20 December, but that can change. Does Quillion ask to update to v3.5.2? Click **Cancel**. We post here when there is news.'),
      sep(),
      text(`### ${ic('help')} What the names mean`,
        '**`!ml`, `Static ML`, `AI`, `Heur`**: a computer is guessing. The file looks a bit like something bad, but it matches no known virus. Example: `Wacatac.B!ml`.',
        '**`Generic`, `Gen`, `Suspicious`**: a broad rule that also catches many normal apps.',
        '**`PUA`, `PUP`, `Riskware`, `HackTool`**: not called a virus, but a tool that changes the PC. Optimizers get this often.',
        '**"Windows protected your PC"**: this is SmartScreen, not a virus alert. It shows up for new apps without a paid signature.'),
      sep(), text(`### ${ic('news')} Yes, some scanners flag Quillion`,
        'We do not hide it. We scanned the installer of **v3.5.2** on VirusTotal on 19 December 2026: **4 of 69** scanners flagged it, 65 did not. v3.5.1 got the same four.',
        '**Malwarebytes**: `MachineLearning/Anomalous.95%`', '**SentinelOne**: `Static AI - Suspicious PE`', '**Tamiza**: `ML:MSIL/Generic.T5`', '**SecureAge**: `Malicious`',
        'Three of them say it in the name: machine learning or AI, so a guess. The fourth gives no reason. None of them names a known virus. `MSIL` only means the app is made with .NET, the toolkit of Microsoft.',
        'A new version can get a different number, because it is a new file. A scan never proves that a file is safe, so also do the checks below.'),
      row(link('Scan of v3.5.2', 'https://www.virustotal.com/gui/file/0778b213c753a663479488fd3516dba039da2086f047c3c2c5d57b8649532ed5', 'shield'), link('Scan of v3.5.1', 'https://www.virustotal.com/gui/file/5f3870a41fabe9c637afd2ea984675384dc42a23ee9d89f99cc16858dd60ee4f', 'shield')),
      sep(), text(`### ${ic('bolt')} What in Quillion can set it off`,
        '**Not signed, and new each time.** A certificate costs money, and every update is a new file that no scanner knows yet.',
        '**Asks for admin.** Some tweaks, the FPS counter and deep RAM cleaning need it.',
        '**Changes Windows settings.** Registry, power plan, startup apps. That is what a tweak is.',
        '**Works with other apps.** It frees their RAM, gives your game priority, and closes apps when you ask for it.',
        '**Cleans files.** Temporary files and caches that you tick.',
        '**Draws over your game.** The FPS overlay and the crosshair are see-through windows on top.',
        '**Uses shortcuts.** Like `Ctrl + Shift + F`. Windows tells Quillion about that shortcut only, not about what you type.',
        '**Downloads and opens installers.** Get apps does this after you click Install, and checks the file first.',
        '**Loads plugins.** Extra code while it runs. Official ones are signed by our team and checked at every start.'),
      sep(), text(`### ${ic('stop')} What Quillion does not do`,
        '- Turn off your antivirus or firewall, or tell you to do that',
        '- Read your passwords, or record what you type',
        '- Put code in your games, or read their memory',
        '- Mine crypto, show ads or sell data'),
      foot('All of this can be read in the public code. How to check your own file is right below.')), [], panel('',
      head('Check it yourself'), sep(),
      item('check', '1. Compare the fingerprint', 'Open **PowerShell** in the folder with your download and run:\n```\nGet-FileHash "Quillion.Setup.exe"\n```Open **The newest release** below and look at the `sha256` next to the file. The same letters and numbers? Then it is exactly our file. (Is your file named `Quillion Setup.exe`? Type it like that.)'),
      item('github', '2. See that GitHub built it', `The download is built by GitHub from the public code, not on someone's PC. With the GitHub tool \`gh\`, signed in:${verify}It must say **Verification succeeded**.`),
      item('shield', '3. Ask many scanners at once', 'Upload the file to **virustotal.com**. A few guesses with names like the ones above are normal for a new app without a signature. Look at the names, not only at the number.'),
      sep(), text(`### ${ic('bug')} When you should worry`,
        '- The fingerprint is different from the one on GitHub',
        '- You got the file in a DM, from YouTube or from another website',
        '- Many big scanners give the same exact virus name, without `ml` or `Generic`',
        `Then do not open it, delete it, and tell us in ${L('tickets')}. The same if you are not sure.`),
      sep(), item('download', 'Defender took the file away?', 'Is it v3.5.2? Leave it and see the warning at the top. Another version: do check 1 or 2 first on a new download. Is it right? **Windows Security**, **Protection history**, the Quillion entry, **Actions**, **Restore**. You never have to turn Defender off.'),
      item('gamepad', 'And anti-cheat?', 'Quillion does not change game files and does not read the memory of a game. Still, every game has its own rules and we can not promise anything for them. Does your game not allow overlays or a crosshair? Leave those off.'),
      item('globe', 'What goes online?', 'Update checks, plugins, song covers, lyrics, your game avatar and the server tag check. The full list is on our privacy page. You do not need an account.'),
      item('clock', 'Want it gone?', 'Undo the tweaks in *Optimize* first, then remove Quillion in **Windows Settings**, **Apps**.'),
      sep(), row(link('The newest release', `${REPO_URL}/releases/latest`, 'download'), link('View the code', REPO_URL, 'github'), link('Privacy', `${SITE}/privacy`, 'globe')),
      row(link('VirusTotal', 'https://www.virustotal.com/gui/home/upload', 'shield'), btn('tk:open:help', 'Ask the team', 'ticket', 1)),
      foot(`Only download from ${L('downloads')}, our website or our GitHub. The team never sends you files in a DM.`))],

    ['open-source', panel('source',
      head('Open source', 'Every line of code is public. Read it, check it, or build the app yourself.'), sep(),
      sec('github', 'The code', `github.com/${REPO}. The app is in the \`app\` folder.`, link('View the code', REPO_URL, 'link')),
      sec('code', 'Build it yourself', 'Copy the project and run `app\\build.ps1` on Windows 10 or 11. Nothing else to install.', link('All releases', `${REPO_URL}/releases`, 'link')),
      sec('globe', 'What goes online?', 'Update checks, and things like song covers, lyrics and your game avatar.', link('Privacy', `${SITE}/privacy`, 'link')),
      sec('bug', 'Found something?', `Tell us in ${L('bug-reports')} or open an issue on GitHub.`, link('Report an issue', `${REPO_URL}/issues`, 'link'))), []],

    ['giveaways', panel('giveaways',
      head('Giveaways', 'Every giveaway is posted in this channel.'), sep(),
      item('gift', 'How to join', `Click 🎉 under the giveaway and wait until the time is up. Won? Open a ticket in ${L('tickets')} within **48 hours**.`),
      sec('bell', 'Never miss one', 'Get pinged when a giveaway starts.', btn('rl:giveaways', 'Giveaway pings', 'bell', 1)),
      sep(), foot('We never ask for your password or money.')), []],

    ['website', panel('website',
      head('quillion-optimizer.pages.dev', 'Our website. Have a look around and share it with your friends.'), sep(),
      item('crosshair', 'Try the crosshair', 'Right on the page, before you download.'), item('changelog', 'Every update so far', 'With a short video for each one.'), item('shield', 'Is it safe?', 'How to check the download yourself.'),
      sep(), { type: 10, id: 50, content: '-# Newest version, downloads and members: updated by the bot.' },
      row(link('Open the website', SITE, 'globe'), link('Changelog', `${SITE}/changelog`, 'changelog'), download('website')), foot(DL_NOTE)), []],

    ['plugins', fits((games, apps, about) => panel('plugins',
      head('Plugins', 'Pick the parts you want in Quillion. You need Quillion 3.5 or newer.'), sep(),
      item('setup', 'How to install one', '**1.** Click the plugin you want below, then you get a .qln file\n**2.** Open Quillion and go to **Plugins**\n**3.** Click **Install a .qln file**, pick the file and say **Yes**\n-# Or skip the file: click **Add** next to the plugin in Quillion. Both need **Restart as admin** (bottom left).'),
      sep(), ...plugs('Gaming', PLUGINS.filter((p) => p.group === 'Gaming'), games, about), ...plugs('Apps and more', PLUGINS.filter((p) => p.group !== 'Gaming'), apps, about),
      ...(SOON.length ? [text(`### ${ic('lab')} Coming soon`), ...SOON.map((p) => item(p.icon || 'plugin', p.name, `${p.about}${p.group ? `\n-# ${p.group}` : ''}`))] : [text(`### ${ic('lab')} Coming soon`, `New plugins we are working on show up here. Ideas go in ${L('plugin-lab')}.`)]), // one part when empty: the panel has 19 plugins and Discord allows 40 parts
      sep(), row(link('How to make a plugin', `${REPO_URL}/tree/main/plugins`, 'code')),
      foot('Official plugins are checked and signed by our team. Quillion checks that every time it starts.', 'Only download plugins here or in Quillion. Never open a .qln file someone sends you.'))), []],

    ['plugin-lab', panel('lab',
      head('Plugin lab', 'Make Quillion plugins together: ideas, questions and help.'), sep(),
      item('idea', '1. Share your idea here'), item('code', '2. Build it', 'With the guide on GitHub.'), item('setup', '3. Try it on your own PC', 'It shows as *Not checked* until our team looked at it.'),
      item('ticket', '4. Submit it here', 'Wear our server tag (**QLN**), then click **Submit a plugin**: you get a private ticket with a link to upload your files.'), item('check', '5. The AI and our team check it', 'Approved? Then everyone can add it.'),
      sep(), item('stop', 'No files here', 'A plugin runs as administrator, so do not share .qln files here or in DMs. Share a GitHub link instead.'),
      item('shield', 'Not allowed', 'Cheats, anything that goes around anti-cheat or school filters, and plugins that send data about people without telling them.'),
      item('tag', 'Wear the tag', 'Your plugin stays public only while you wear our server tag.'),
      sep(), sec('plugin', 'Submit a plugin', 'Upload it, the AI checks the rules, then our team. Follow it live in your ticket.', btn('tk:open:plugin', 'Submit a plugin', 'plugin', 1)),
      row(link('How to make a plugin', `${REPO_URL}/tree/main/plugins`, 'code'), link('Team status', U('status'), 'status'))), []],

    ['tiktok', panel('tiktok',
      head('Quillion on TikTok', 'Short videos with tips, new features and what is coming next.'), sep(),
      sec('video', 'Every new video shows up here', 'By itself, right after it is posted.', link('Follow us', 'https://www.tiktok.com/@quillion_optemizer', 'link'))), []],

    ['partners', panel('partners',
      head('Partners', 'Servers and projects we work with. Check them out below.'), sep(),
      item('star', 'What you get', 'Your own post here with a Join button, the Partner role, a private chat with us, and shoutouts and giveaways together.'),
      item('check', 'What we look for', 'A friendly and active server that follows the Discord rules and shares Quillion too.'),
      sep(), sec('partners', 'Want to partner?', 'Tell us about your server in a ticket.', btn('tk:open:partner', 'Become a partner', 'partners', 1))), []],

    ['beta-testers', panel('beta',
      head('Beta testers', 'You get every new version **one day before everyone else**, for Windows and Android.'), sep(),
      item('download', '1. A new beta is posted here', 'With a timer.'), item('setup', '2. Use it like you always do'),
      item('bug', '3. Something wrong?', 'Tell us here, with your Windows or Android version.'), item('changelog', '4. When the timer is done', 'It comes out for everyone by itself.'),
      sep(), foot('A beta can still have bugs. Please do not share the files.')), []],

    ['setups', panel('setups',
      head('Show your setup', 'Post a photo of your laptop, PC or desk.'), sep(),
      item('gamepad', 'What do you play on it?'), item('rocket', 'Your FPS before and after Quillion?'), item('palette', 'Which Quillion look do you use?')), []],

    ['why-quillion', panel(null,
      head('Why I made Quillion'), sep(),
      item('heart', 'Everything got expensive', 'A new PC costs a lot. I want to help you get more out of the one you have.'),
      item('gamepad', 'Free, for everyone', 'No ads, no paid version, no account. The code is open for everyone to read.'),
      item('idea', 'My first app', 'I made it with the help of AI and learned a lot. You can help make it better.'),
      item('chat', 'Made with you', `Many updates came from you. Ideas go in ${L('ideas')}, bugs in ${L('bug-reports')}.`)), []],

    ['plans', panel(null,
      head('Plans', 'What you write here shows in #why-quillion under What is coming, within 5 minutes.'), sep(),
      item('idea', 'One plan per message', 'The first line is the name, like **Aim lab**. The lines under it are a short text.'),
      item('stop', 'Done or cancelled?', 'Delete the message. A plugin also leaves the list by itself once it is online.'),
      sep(), foot('Only the team can see this channel. Write in English: everyone reads it.')), []],

    ['dont-type-here', panel('trap',
      head('Do not type here', 'This channel catches spam bots.'), sep(),
      item('stop', 'If you post anything here', 'You automatically get a mute of **5 hours**, and no access to the server for **5 hours**.'),
      sep(), foot(`Want to chat? Go to ${L('general')}.`)), []],
  ];
}

// ---------- where every channel lives: [category, test for its name, channels in order]
export const LAYOUT = [
  ['START HERE', /info|start here/i, ['welcome', 'why-quillion', 'rules', 'roles', 'status', 'new-members']],
  ['NEWS', /\bnews\b/i, ['announcements', 'changelog', 'giveaways', 'tiktok']],
  ['QUILLION', /^\W*\|?\s*quillion$/i, ['downloads', 'plugins', 'beta-testers', 'website', 'is-it-safe', 'open-source']],
  ['SUPPORT', /\bsupport\b/i, ['help', 'tickets', 'bug-reports']],
  ['COMMUNITY', /\bcommunity\b/i, ['general', 'setups', 'ideas', 'plugin-lab', 'boosters']],
  ['PARTNERS', /\bpartners\b/i, ['partners', 'partner-chat']],
];
