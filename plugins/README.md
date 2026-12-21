# Quillion plugins

A plugin adds pages to Quillion: under Optimize, Gaming, Apps or Tools. People pick the plugins they want on the
**Plugins** page, so Quillion only has what they use. The official ones are online at
`quillion-optimizer.pages.dev/plugins/`.

A plugin is one `.qln` file. It is a zip with:

| File | What it is |
| --- | --- |
| `plugin.json` | Its name, version and pages |
| `plugin.dll` | Its code, built against `Quillion.exe` |
| `signature` | Only in official plugins: our team signs them |

## Official plugins and your own

Plugins run with the same rights as Quillion, so as administrator. That is why Quillion checks the signature of
each plugin every time it starts.

- **Official plugins** are in this folder. GitHub builds and signs them, and they go to
  `quillion-optimizer.pages.dev/plugins/`. Everyone can add them on the Plugins page.
- **Your own plugin** has no signature. It only works on your own PC, after you turn on *Allow my own plugins*
  and say yes to a warning. Quillion remembers that exact file: if anything in it changes, it is not loaded.

Want your plugin to be official? In our Discord, go to **#plugin-lab** and click **Submit a plugin**. You get a
private ticket with a link to upload your files. The AI checks them against the rules first, then our team.
Once it is approved and added here, GitHub signs it and everyone can add it.

You need to wear our server tag (QLN) to send a plugin. A plugin made by a member has `"maker": "<Discord id>"`
in its plugin.json: it stays in the public list only while that person wears the tag.

Not allowed in an official plugin: cheats, anything that goes around anti-cheat, school or work filters, or that
sends data about people without telling them.

## Make one

1. Copy the `ping` folder and give it your own id, for example `plugins/my-thing/`.
2. Change `plugin.json`:

```json
{
  "id": "my-thing",
  "name": "My thing",
  "version": "1.0.0",
  "about": "One sentence about what it does.",
  "by": "Your name",
  "group": "Tools",
  "class": "MyThing.MyPlugin",
  "api": 1,
  "min": "3.5.0",
  "pages": [ { "id": "MyThing", "tab": "My thing", "icon": "\uE945", "title": "My thing", "sub": "What this page is for." } ]
}
```

- `id`: small letters, numbers and `-`.
- `group`: `Optimize`, `Gaming`, `Apps` or `Tools`.
- `pages`: 1 to 4. A page id starts with a capital and must not be the name of another page.
- `icon`: a Segoe Fluent Icons code (optional).

3. Write the code. One class extends `Quillion.Plugin`:

```csharp
using System.Windows.Controls;
using Quillion;

namespace MyThing
{
    public class MyPlugin : Plugin
    {
        public override void Show(string page, StackPanel body)
        {
            var card = Q.Section(body, "Hello");
            card.Children.Add(Q.Text("This is my plugin.", "Small", 2));
            card.Children.Add(Q.Button("Say hi", "Primary", b => Q.Log("Hi!", "ok")));
        }
    }
}
```

What `Plugin` can do: `Start`, `Show`, `Leave`, `GameChanged` (with `WatchGames`), `MusicTick`, `Closing`,
`Tweaks` (switches, like the tweaks of Quillion) and `Test`. What it can use: everything in `Q`, like `Q.Text`,
`Q.Button`, `Q.Section`, `Q.Hotkey` (Ctrl+Shift + a letter), `Q.Boost`, `Q.Game` and `Q.Get`/`Q.Set`. Both are in
[`app/PluginApi.cs`](../app/PluginApi.cs). Use only C# 5, and save settings with keys that start with your id.

A page can also be a `.xaml` file in your folder: it is built into the plugin. Use `DynamicResource` for the styles
of Quillion (`H1`, `Card`, `Primary`, ...).

4. Build it:

```powershell
.\app\build.ps1
.\plugins\build.ps1
```

Your `.qln` is in `dist-plugins\`. In Quillion, turn on *Allow my own plugins* on the Plugins page, then click
*Install a .qln file*, or double-click the file.

## The official plugins

| Plugin | Where |
| --- | --- |
| Get apps, Faster apps, Launcher, Planner | Apps |
| Ping, Game colors, Lyrics, Crosshair, Potato mode | Gaming |
| Aim ready, Aim lab, Fortnite comp, CS2 config, Roblox FPS, FiveM fix | Gaming |
| Shader cleaner, Game mode+, Session stats, Server picker | Gaming |

They use `shared/Kit.cs` with the same helper names as inside Quillion, and may use the inside of Quillion
because they are built from this repository.
