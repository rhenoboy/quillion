// The info post of every channel, all in one style: a short title, steps and headings, and the channel's own moving
// 3D logo at the bottom (site/dc/<name>.gif, made with tiktok/logos.html). Change a text here, push, and Discord updates itself.
export const SITE = 'https://quillion-optimizer.pages.dev', BRAND = 0x6cb6ff;
export const COLOR = { gold: 0xffc94d, green: 0x5fd39a, red: 0xff6b6b, pink: 0xff8fd0 };
export const art = (name) => ({ url: `${SITE}/dc/${name}.gif?v=1` });
export const card = (logo, title, text, more = {}) => ({ title, description: [].concat(text).join('\n').replace(/\n\n(?=### )/g, '\n'), color: BRAND, image: logo ? art(logo) : undefined, ...more });
const link = (label, url, emoji) => ({ type: 2, style: 5, label, url, emoji: emoji ? { name: emoji } : undefined });
const btn = (custom_id, label, emoji, style = 2) => ({ type: 2, style, custom_id, label, emoji: { name: emoji } });
/** Download buttons are buttons of the bot (worker/src/index.js remembers who clicked), so this note always stands above them. */
export const DL_NOTE = '-# The team can see who clicks Download. Names are deleted after 30 days.';
export const download = (from) => btn(`dl:${from}`, 'Download', '📥', 3);
const row = (...components) => ({ type: 1, components });

/** [channel, embed or embeds, old plain-text posts it replaces, buttons] */
export function infoPosts({ L, REPO, REPO_URL, PLUGINS = [] }) {
  const verify = `\`\`\`\ngh attestation verify "Quillion.Setup.exe" --repo ${REPO}\n\`\`\``;
  return [
    ['welcome', card('welcome', '⚡ Welcome to Quillion', [
      'We make a free, open source app that gets your Windows PC ready for gaming.', '',
      '### 🚀 Get started',
      `**1.** Read the ${L('rules')}`, `**2.** Pick your ${L('roles')}`, `**3.** Get the app in ${L('downloads')}`, `**4.** Say hi in ${L('general')}`,
      '### 🧭 Good to know',
      `**News:** ${L('announcements')} and ${L('changelog')}`, `**Need help:** ${L('help')} or a private ticket in ${L('tickets')}`, `**Found a bug:** ${L('bug-reports')}`, `**Have an idea:** ${L('ideas')}`,
      '### 🏷️ Wear our tag',
      'Discord settings → **Profiles** → **Server Tag** → Quillion. Then `QLN` shows next to your name.', '',
      '**Invite your friends:** `discord.gg/quillion`', '', DL_NOTE,
    ]), ['# Welcome to Quillion'], [row(link('Website', SITE, '🌐'), download('welcome'))]],

    ['rules', card('rules', '📜 Server rules', [
      'Short and simple, so everyone has a good time here.', '',
      '**1.** Be kind. No insults, hate or harassment.',
      '**2.** No spam, ads or links to cracked software.',
      `**3.** Only download Quillion from ${L('downloads')}, never from a DM.`,
      '**4.** Never share passwords, codes or private details.',
      `**5.** Use the right channel: questions in ${L('help')}, bugs in ${L('bug-reports')}, ideas in ${L('ideas')}.`,
      '**6.** English only, so everyone can follow.',
      '**7.** Follow the Discord Terms of Service.',
      '### ⚖️ If you break a rule', 'First a warning, then a timeout or a ban.',
    ]), ['# 📜 Server rules']],

    ['roles', card('roles', '🎭 Pick your roles', [
      'Click a button to get a role. Click it again to remove it.', '',
      '### 🔔 Pings', '**Update pings:** when a new version is out', `**Giveaway pings:** when something starts in ${L('giveaways')}`,
      '### 🎮 About you', '**Laptop** or **PC:** what you play on', '**Your vibe:** pick as many as you like',
    ]), [], [
      row(btn('rl:updates', 'Update pings', '🔔', 3), btn('rl:giveaways', 'Giveaway pings', '🎉', 3), btn('rl:laptop', 'Laptop', '💻'), btn('rl:pc', 'PC', '🖥️')),
      row(btn('rl:gamer', 'Gamer', '🎮'), btn('rl:music', 'Music Lover', '🎧'), btn('rl:night', 'Night Owl', '🌙'), btn('rl:fps', 'FPS Hunter', '🚀'), btn('rl:potato', 'Potato PC', '🥔')),
    ]],

    ['help', [card(null, '❓ Help and questions', [
      'Most problems are fixed in a minute. Find yours below.',
      '### 🛡️ Windows protected your PC', `Quillion is not signed yet, so Windows does not know it. Click **More info** → **Run anyway**. Only use the file from ${L('downloads')}.`,
      '### 🦠 My antivirus flags it', `That is a guess by a scanner, not a known virus. The full story is in ${L('is-it-safe')}.`,
      '### 🔒 Some features need administrator rights', 'Click **Restart as admin** in Quillion and say **Yes**. The FPS counter and deep RAM cleaning need this.',
      '### 🎮 The FPS overlay shows -- or nothing', '**1.** Restart Quillion as admin', '**2.** Play in borderless or windowed mode', '**3.** Press `Ctrl + Shift + F`',
      '### 🎵 Spotify will not play', 'Install the Spotify app, log in, and start one song there first.',
      '### 💬 A second Discord runs as administrator', 'Quit Discord next to the clock (right-click → **Quit Discord**) and start it again normally.',
    ]), card('help', '🔧 More fixes', [
      '### ⏳ A tweak did nothing', 'Some tweaks work after you sign out or restart. Look for the small badge next to the tweak.',
      '### ↩️ I want to undo everything', '*Optimize → PC* → **Restore defaults**, and *Optimize → Laptop* → **Undo all**.',
      '### 😴 My laptop falls asleep', '*Optimize → Laptop → Stay awake & sleep* → **Keep my laptop awake**.',
      '### 📦 The installer says Quillion is still open', 'Close Quillion, also the admin window, and run the installer again.',
      '### 🗑️ How do I remove it?', 'Windows *Settings → Apps → Installed apps* → **Quillion** → **Uninstall**.',
      '### 🙋 Still stuck?', `**Ask everyone:** ${L('general')}`, `**Report a bug:** ${L('bug-reports')}`, `**Talk to the team in private:** ${L('tickets')}`,
    ])], ['## ❓ How to get help fast']],

    ['tickets', card('tickets', '🎫 Open a ticket', [
      'Talk to the team in private. You get your own channel that only you and the team can see.', '',
      '### 📨 How it works', '**1.** Click the button that fits', '**2.** Write what it is about', '**3.** We answer you in your own channel', '',
      `Quick question? ${L('help')} is often faster.`,
    ]), [], [row(btn('tk:open:help', 'Help', '❓', 1), btn('tk:open:bug', 'Bug', '🐞'), btn('tk:open:report', 'Report a member', '🚩', 4), btn('tk:open:other', 'Other', '💬'), btn('tk:open:partner', 'Partnership', '🤝', 3))]],

    ['is-it-safe', card('safe', '🛡️ Is Quillion safe?', [
      '**Yes.** And you do not have to take our word for it.',
      '### 🤖 Why do some scanners warn?', 'Names like `Wacatac.B!ml`, `Static ML` or `Generic` mean a computer is **guessing**. Quillion is new, not signed yet, and it changes Windows settings. That looks strange to an automatic scanner.',
      '### ✅ How you can be sure', `**Open source:** every line of code is public in ${L('open-source')}`, '**Built by GitHub:** the download is made straight from that code', '**No tracking in the app:** no account, and you can undo the tweaks',
      '### 🔍 Check the file yourself', `With the GitHub tool \`gh\` installed:${verify}It says **Verification succeeded** when nobody changed the file.`,
      '### 🚑 Defender blocked it?', '**1.** Open **Windows Security** → **Protection history**', '**2.** Click the Quillion entry', '**3.** Choose **Actions** → **Restore**', '',
      `⚠️ Only download from ${L('downloads')} or our GitHub. The team never sends you files in a DM.`,
    ], { color: COLOR.green }), [], [row(link('What goes online', `${SITE}/privacy`, '🔒'), link('View the code', REPO_URL, '📂'))]],

    ['open-source', card('source', '🔓 Quillion is open source', [
      'Every line of code is public. Read it, check it, or build the app yourself.',
      '### 📂 The code', `[github.com/${REPO}](${REPO_URL}), the app is in the \`app\` folder.`,
      '### 🛠️ Build it yourself', 'Copy the project and run `app\\build.ps1` on Windows 10 or 11. You do not need to install anything else.',
      '### 🔒 What goes online?', `Update checks, and things like song covers, lyrics and your game avatar. [The full list is on our privacy page](${SITE}/privacy).`,
      '### 💬 Found something?', `Tell us in ${L('bug-reports')} or open an issue on GitHub.`,
    ]), [], [row(link('View the code', REPO_URL, '📂'), link('All releases', `${REPO_URL}/releases`, '📦'), link('Report an issue', `${REPO_URL}/issues`, '🐞'))]],

    ['giveaways', card('giveaways', '🎁 Giveaways', [
      'Every giveaway is posted in this channel.', '',
      '### 🙋 How to join', '**1.** Click 🎉 under the giveaway', '**2.** Wait until the time is up', `**3.** Won? Open a ticket in ${L('tickets')} within **48 hours**`,
      '### 🔔 Never miss one', `Get **Giveaway pings** in ${L('roles')}.`, '',
      '⚠️ We never ask for your password or money.',
    ], { color: COLOR.gold }), []],

    ['website', card('website', '🌐 quillion-optimizer.pages.dev', [
      'Our website has a fresh look. Have a look around and share it with your friends.', '',
      '🎯 Try the crosshair right on the page', '📝 Every update so far', '🛡️ How to check that it is safe', '', DL_NOTE,
    ], { url: SITE, fields: [{ name: '📦  Newest version', value: '…', inline: true }, { name: '⬇️  Downloads', value: '…', inline: true }, { name: '👥  Discord', value: '…', inline: true }] }), [],
    [row(link('Open the website', SITE, '🌐'), link('Changelog', `${SITE}/changelog`, '📝'), download('website'))]],

    ['plugins', card('plugins', '🧩 Plugins', [
      'Pick the parts you want in Quillion. What you don\'t use, you leave out.',
      '### ➕ Add a plugin', '**1.** Open Quillion and click **Plugins**', '**2.** Click **Add** next to the plugin you want', '**3.** It shows up under Optimize, Gaming, Apps or Tools',
      '### 📦 Official plugins', ...(PLUGINS.length ? PLUGINS.map((p) => `**${p.name}** · ${p.group}\n-# ${p.about}`) : ['Coming soon.']),
      '### 🛡️ Safe', 'Official plugins are checked and signed by our team. Quillion checks that signature every time it starts.', '',
      '⚠️ Only add plugins in Quillion itself. Never open a .qln file someone sends you.',
      '### 🛠️ Make your own', `Anyone can make one. Ask for help and share your idea in ${L('plugin-lab')}.`,
    ]), [], [row(link('How to make a plugin', `${REPO_URL}/tree/main/plugins`, '🛠️'), download('plugins'))]],

    ['plugin-lab', card('plugins', '🧪 Plugin lab', [
      'Make Quillion plugins together: ideas, questions and help.',
      '### 🔁 From idea to official', '**1.** Share your idea here', '**2.** Build it with the guide below', '**3.** It works on your own PC first, marked *Not checked*', '**4.** Open a pull request on GitHub with your plugin', '**5.** Our team checks and tests it. Approved? Then everyone can add it',
      '### 🚫 No files', 'Do not share .qln files here or in DMs. A plugin runs as administrator, so only plugins our team checked go to everyone. Share a GitHub link instead.',
      '### 📏 Not allowed', 'Cheats, anything that goes around anti-cheat or school filters, and plugins that send data about people without telling them.',
    ]), [], [row(link('How to make a plugin', `${REPO_URL}/tree/main/plugins`, '🛠️'), link('Open a pull request', `${REPO_URL}/pulls`, '📬'))]],

    ['tiktok', card('tiktok', '🎬 Quillion on TikTok', ['Short videos with tips, new features and what is coming next.', '', 'Every new video shows up here by itself.'], { url: 'https://www.tiktok.com/@quillion_optemizer' }), [], [row(link('Follow us', 'https://www.tiktok.com/@quillion_optemizer', '🎬'))]],

    ['partners', card('partners', '🤝 Partners', [
      'Servers and projects we work with. Check them out below.',
      '### ✨ What you get', '**1.** Your own post here with a Join button', `**2.** The Partner role and a private chat with us`, '**3.** Shoutouts and giveaways together',
      '### 📋 What we look for', 'A friendly and active server that follows the Discord rules and shares Quillion too.',
    ]), [], [row(btn('tk:open:partner', 'Become a partner', '🤝', 3))]],

    ['beta-testers', card('downloads', '🧪 Beta testers', [
      'You get every new version **two days before everyone else**, for Windows and Android.', '',
      '### 🔍 How it works', '**1.** A new beta is posted here, with a timer', '**2.** Download it and use it like you always do', '**3.** Something wrong? Tell us here, with your Windows or Android version', '**4.** When the timer is done, it comes out for everyone by itself', '',
      'A beta can still have bugs. Please do not share the files.',
    ]), []],

    ['setups', card('setups', '📸 Show your setup', ['Post a photo of your laptop, PC or desk.', '', '**Tell us:**', '**1.** What do you play on it?', '**2.** What is your FPS before and after Quillion?', '**3.** Which Quillion look do you use?']), []],

    ['dont-type-here', card('trap', '🚫 Do not type here', [
      'This channel catches spam bots.', '', 'If you post anything here, you automatically get:', '**1.** A mute of **5 hours**', '**2.** No access to the server for **5 hours**', '', `Want to chat? Go to ${L('general')}.`,
    ], { color: COLOR.red }), []],
  ];
}

// ---------- where every channel lives: [category, channels in order]. [key, new name] gives a channel another name
export const LAYOUT = [
  ['⚡ | START HERE', /info|start here/i, ['welcome', 'rules', 'roles', 'new-members']],
  ['📢 | NEWS', /\| NEWS/, ['announcements', 'changelog', ['giveaways', '🎁｜giveaways'], ['tiktok', '🎬｜tiktok']]],
  ['📦 | QUILLION', /\| QUILLION/, ['downloads', 'beta-testers', 'plugins', 'website', 'is-it-safe', 'open-source']],
  ['🛟 | SUPPORT', /\| SUPPORT/, ['help', 'tickets', 'bug-reports']],
  ['💬 | COMMUNITY', /\| COMMUNITY/, ['general', 'setups', 'ideas', 'plugin-lab', 'boosters']],
  ['🤝 | PARTNERS', /\| PARTNERS/, ['partners', ['partner-chat', '🔐｜partner-chat']]],
];
