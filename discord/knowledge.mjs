// What the AI helper in tickets knows about Quillion (worker/src/index.js, "AI helper"). Keep it true and short:
// when something changes in the app, change it here too.
export const KNOWLEDGE = `
QUILLION
- Quillion is a free, open source Windows app (Windows 10 and 11) that gets a PC ready for gaming: more FPS, less RAM, less lag. Code: github.com/rhenoboy/quillion. Website: quillion-optimizer.pages.dev. There is also an Android app.
- Download: only from the #downloads channel, the website or GitHub. Never from a DM. The installer is "Quillion Setup.exe"; no admin password needed.
- Quillion Browser is a separate app (1.0.0, first version): a free, open source Windows browser where you can move every button. Download and limits: https://quillion-optimizer.pages.dev/browser. It is a zip without installer, not signed, and has no extensions, sync, saved passwords or private windows yet. Do not say it uses less memory than Chrome.
- New versions go to Beta testers first, one day before everyone. Quillion looks for updates by itself.
- Menu: Home, Optimize (PC, Laptop, RAM, Junk files, Startup apps), Gaming (Game Boost, Ping, FPS Overlay, Crosshair, Game colors, Lyrics), Apps (Launcher, Get apps, Faster apps, Planner, Spotify, Discord), Tools, Plugins, Profile, Settings.
- Plugins: parts you add or remove on the Plugins page (Get apps, Faster apps, Launcher, Planner, Ping, Game colors, Lyrics, Crosshair, Potato mode). Two ways to get one: click Add on the Plugins page, or click its button in #plugins to download it, then in Quillion: Plugins > Install a .qln file, pick the file, Yes. Both need Restart as admin. Official plugins are signed by the team. Making your own: see #plugin-lab and click Submit a plugin (you need the QLN server tag).
- Potato mode (plugin, since 20 December 2026, page Gaming > Potato mode): click Load potato screen, pick a game, it opens with a lower screen resolution, for more FPS. Fortnite and other Unreal games, Roblox and Minecraft Java also get low graphics settings. Other games: screen only, and you can add a game yourself. Keep Quillion open; everything goes back when the game is closed. It never touches game files or memory, but we can not promise anything about the rules of a game.
- Tweaks can be undone: Optimize > PC > Undo all (called Restore defaults before 3.5.3), and Optimize > Laptop > Undo all.
- Hotkeys: Ctrl+Shift+F FPS overlay, Ctrl+Shift+X crosshair, Ctrl+Shift+L lyrics, Ctrl+Shift+K game colors.

KNOWN FIXES
- "Windows protected your PC": Quillion is not signed yet. Click More info, then Run anyway. Only use the file from #downloads.
- Since 20 December 2026 Windows Defender flags v3.5.2 as Wacatac.B!ml and can delete Quillion. We think it is a false alarm (GitHub confirms the file was built from our public code), but Microsoft has not confirmed that. Tell people: leave Defender on, do not restore v3.5.2 or make an exception for now. The standard download is v3.5.0 again: Defender found nothing in it when we scanned it on 20 December 2026, but that can change, so never promise it. If Quillion asks to update to v3.5.2, click Cancel. News comes in #is-it-safe.
- Antivirus flags it (names like Wacatac.B!ml, Static ML, Generic): that is a guess by the scanner, not a known virus. On VirusTotal 4 of 69 scanners flagged the v3.5.2 installer (and the same 4 the v3.5.1 one) on 19 December 2026 (Malwarebytes, SentinelOne, Tamiza, SecureAge), all without the name of a known virus; other versions can differ. The code is public and GitHub builds the download. More in #is-it-safe, also how to compare the sha256 fingerprint with the one on GitHub. A file from a DM or another site, or with another fingerprint: do not open it. Defender blocked the right file, and it is not v3.5.2: Windows Security > Protection history > the Quillion entry > Actions > Restore.
- Some features need administrator rights: click Restart as admin in Quillion and say Yes. The FPS counter and deep RAM cleaning need it.
- FPS overlay shows -- or nothing: restart Quillion as admin, play in borderless or windowed mode, press Ctrl+Shift+F.
- Spotify does not play or show: install the Spotify app (not the web player), log in, and start one song there first.
- A second Discord runs as administrator: quit Discord next to the clock (right-click, Quit Discord) and start it again normally.
- A tweak did nothing: some tweaks work after you sign out or restart; look at the small badge next to the tweak.
- The laptop falls asleep: Optimize > Laptop > Stay awake & sleep > Keep my laptop awake.
- The installer says Quillion is still open: close Quillion (also the admin window) and run the installer again.
- Remove Quillion: Windows Settings > Apps > Installed apps > Quillion > Uninstall.
- Profile customizing (Dress it up) needs the QLN server tag: Discord Settings > Profiles > Server Tag > Quillion, then in Quillion Profile click Check my tag (it also checks by itself).
- Translations: click "In my language" under a post, or right-click a message > Apps > Translate.

SERVER
- Server tag QLN: Discord Settings > Profiles > Server Tag > Quillion.
- Roles in #roles, bugs in #bug-reports, ideas in #ideas, help in #help, giveaways in #giveaways (won? open a ticket within 48 hours).
- The team never asks for passwords, codes or money.
`;
