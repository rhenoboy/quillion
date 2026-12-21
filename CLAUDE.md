# Quillion

Free, open source Windows optimizer for gaming. This repository is public: never put private details, keys or tokens in it.

## Rules
- Ask the owner first, every time: pushing, tagging, releasing, posting in Discord, deleting for good. Pushing main puts the website, the bot and the Discord texts online.
- Never read, show or commit keys or tokens. Never turn Windows Defender off, add exclusions, or hide the app from a scanner.
- One topic per branch. Commit only the files of that topic. Every fix gets a test when that is possible.
- Say it when something is not tested.
- Plugins: free and legal only, no cheats. They must work in 3.5.0, so they use only the public `Q` in `app/PluginApi.cs`.
- Texts in the app, Discord and the website are in simple English. Look: ink `#101317`, one blue `#6cb6ff`, flat, no gradients, Instrument Sans.

## Build and test
```powershell
.\tools\check.ps1            # builds everything and runs every test
.\tools\check.ps1 -Quick     # without the long app test
.\tools\check.ps1 -Release   # also checks numbers, notes, video and Defender
```
The app is C# 5 on .NET Framework 4.8, built with the compiler of Windows: a new file goes in the list in `app/build.ps1`.
New inner functions of the bot that a test needs go in the export list in `worker/test.mjs`.

## Where things are
`app/` Windows app, `plugins/` official plugins, `worker/` Discord bot, `discord/` server texts and setup, `site/` website, `chat/` chat server (closed test), `android/` phone app, `store/` the list behind Get apps, `silent-works/` another website.

## Release
1. Number in `app/App.cs` and `app/Setup.cs`, text in `app/RELEASE_NOTES.md`, before/after video in `site/video/` and `index.json`.
2. `.\tools\check.ps1 -Release`
3. After a yes: push main, then the tag. Beta testers get it first. After 24 hours it comes out for everyone and becomes the standard download, by itself.
4. `<!-- not latest -->` in the notes: it comes out, but the standard download stays the older version.
5. Look at the real result afterwards, not only at a green run.
