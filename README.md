# ⚡ Quillion

**A free, open-source Windows optimizer for gaming** - safe, and every change can be undone.

- One-click optimize: junk files, RAM and startup apps
- Game Boost and a live FPS overlay
- Spotify and Discord in the background without eating your RAM
- Hidden Windows settings you won't find anywhere else
- Uses less than 75 MB RAM itself

## 📥 Download

Get **Quillion Setup.exe** from the [newest release](../../releases/latest).
No admin password needed. Remove it any time in *Settings › Apps*.

> **Windows SmartScreen** may say *"Windows protected your PC"* because Quillion isn't code-signed (that costs money).
> Click **More info › Run anyway** - or read the code below and build it yourself.

## 🔍 Is it safe? Check it yourself

Quillion is **100% open source** - everything it does is in [`app/`](app). It is **not** a RAT or any other kind of malware:

| | |
|---|---|
| 🌐 **Internet** | Your Roblox / Minecraft avatar (when you type your username), and artist photos, song covers and song lengths for the music player from Deezer's public API (it only sends the artist and song name). With the lyrics overlay on, the artist and song name also go to LRCLIB (lrclib.net) to find the words. Once a day it reads the newest version number from GitHub (turn off in *Settings › Support*) - it never downloads or runs anything by itself. Nothing else. |
| 📤 **Your data** | No accounts, no tracking, no analytics. Only the lookups above go online. Settings stay on your PC. |
| 🖥️ **Remote control** | None. Quillion opens no ports and connects to no server of its own. |
| 🔑 **Passwords / files** | Never read. The junk cleaner only removes temp files and caches. |
| ↩️ **Changes** | Every tweak can be switched off again, and Quillion offers a System Restore point first. |

Why some antivirus tools are careful with optimizers: they change Windows settings, free the RAM of other apps and can close programs - which is exactly what an optimizer is for.

### Every download is built by GitHub from this code

Releases are built by [GitHub Actions](../../actions) straight from this repository and carry a signed **build provenance** attestation.
You can prove a download came from this exact code:

```
gh attestation verify "Quillion Setup.exe" --repo rhenoboy/quillion
```

## 🛠️ Build it yourself

You only need Windows 10/11 - the C# compiler of the .NET Framework is part of Windows.

```powershell
git clone https://github.com/rhenoboy/quillion
cd quillion
.\app\build.ps1          # makes Quillion.exe
.\app\build-setup.ps1    # makes Quillion Setup.exe
```

## 📁 What's in here

| Folder | What |
|---|---|
| [`app/`](app) | The Quillion app (C# / WPF, .NET Framework 4.8) and its installer |
| [`worker/`](worker), [`discord/`](discord) | The Quillion Discord bot (Cloudflare Worker + GitHub Actions) |
| [`bot-disabled/`](bot-disabled) | The bot's workflows - switched off for now |

## 📄 License

[MIT](LICENSE) - free to use, change and share.
