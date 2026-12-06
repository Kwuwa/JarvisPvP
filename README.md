<p align="center"><img src="images/icon.png" width="128" alt="Jarvis PvP icon"></p>

<h1 align="center">Jarvis PvP</h1>

<p align="center"><b>Clear plates for every player in FFXIV PvP: HP, MP, Limit Break, debuffs, signs and who has you as their target.</b><br>
A Dalamud plugin, based on <a href="https://github.com/Petra105/PvPTopPlates">PvP TopPlates</a> by Petra105.</p>

<p align="center">
<img src="https://img.shields.io/badge/Dalamud%20API-15-blue" alt="Dalamud API 15">
<img src="https://img.shields.io/badge/version-1.3.2-gold" alt="Version 1.3.2">
<img src="https://img.shields.io/badge/licence-MIT-green" alt="MIT licence">
<a href="https://boosty.to/aloyb"><img src="https://img.shields.io/badge/support-Boosty-f15f2c" alt="Support on Boosty"></a>
<a href="https://hipolink.net/aloyb"><img src="https://img.shields.io/badge/support-Hipolink-6b5cf2" alt="Support on Hipolink"></a>
</p>

---

## What it does

Every player in PvP gets a plate that terrain and walls cannot hide, drawn from the character's position in the world:

- **HP bar** with the barrier drawn in its own colour, **MP bar** and the **Limit Break gauge** of every player
  (read from the Crystalline Conflict team lists; blinks when full).
- **Job icon** (party list style, gold glyph or light tile) that fills up while the player drinks a
  Standard-issue Elixir.
- **Debuffs** on enemies, allies and yourself, each with its own position (under or over the plate, at its sides),
  with time left and an optional border around your own debuffs.
- **Signs** (attack 1-8, bind, ignore, shapes) moved above the whole plate.
- **Enemies targeting you**: a role-colour dot under them, their job icons above your head, a red glow and crossed
  swords on their job icon.
- **Name and HP text** in several formats. Five name fonts (Axis, Jupiter, Trump Gothic, Noto Sans, Inconsolata)
  and a name colour for enemies, party, alliance, other friendly players and yourself.
- **Text outline** for names and for HP text (timers follow it), set apart for you, the target and allies, each
  with its own colour and thickness.
- The plate sits above the head (following each character's height) or under the feet and follows jumps and
  dashes exactly, steady even with the camera close.
- **Click a plate to target** the player, with the game's own magnifier cursor over it.

### The settings window (`/jpvp`)

- Pages: Preview, General, Bars, Text, Icons, Debuffs & signs, Targeting me, Queue, Appearance, Changelog,
  Diagnostics, About.
- **Profiles for each PvP mode** (outside matches, Crystalline Conflict, Frontline, Rival Wings): every mode keeps its
  own settings, they switch with the mode, and each one can be shared with a settings code.
- **Queue page** (optional, everything off by default): queue again after a match for the mode you pick, commence when
  the match is ready, leave the match right after the result, commend the first ally; delays of 0 to 5 s.
- A **live preview** of you, your target and an ally, animated. On each settings page it shows only what that page
  sets.
- **Test in world**: a sample enemy plate above your own character, to set everything up without a match.
- Every slider has a number field, - / + buttons and a reset arrow; right-click a colour to put it back to its
  default.
- A **Changelog** page with the changes of every version.
- Themes: Midnight blue, Black, Light and Crystal (classic blue Final Fantasy menu).
- **Share your settings**: copy a settings code (it starts with `JPVP1:`), send it to a friend, and they import it
  with one click. An import can be undone. The language and theme of the window are not part of the code.
- Interface in English, French, German and Japanese with the official game terms of each language, and in Russian
  (game terms stay in English, as the game has no Russian client).

## What it does for you, and what it does not

- The plates only **show what the game already knows** (HP, statuses, targets, the team lists). Clicking a plate
  targets that player, like clicking the character.
- The **Queue page** acts in the game for you (queueing, commencing, leaving, commending). It is off until you tick
  it. Like any automation it is against the game's rules, so use it at your own risk.
- **No network requests.** The log and reports stay on your PC until you paste them somewhere yourself.
- The game's own UI is never changed, except that a sign over a player can be hidden while Jarvis PvP draws it above
  the plate (option).

## Installing

1. In game, open `/xlsettings` → **Experimental**.
2. Under **Custom Plugin Repositories**, add this URL, tick **Enabled** and press **Save**:

   ```
   https://raw.githubusercontent.com/Kwuwa/JarvisPvP/main/repo.json
   ```

3. Open `/xlplugins`, search for **Jarvis PvP**, install it and type `/jpvp`.

Updates arrive through the plugin installer like for any other plugin.

> If you use the original PvP TopPlates, turn it off: both draw plates for the same players.

## Commands

| Command | What it does |
|---|---|
| `/jpvp` | Opens or closes the settings |
| `/jpvp on` / `off` / `toggle` | Turns the plates on, off or switches them |

## Something not working?

1. Open `/jpvp` → **Diagnostics**. For problems with the Elixir fill or targeting, turn on **Record game events**
   first and make the problem happen again.
2. Press **Report a problem**: the report (version, settings, log) is copied and a new GitHub issue opens. Describe
   what happened and paste the report with Ctrl+V.

Recorded events contain character names, so look over the report before sending it.

## Support

Jarvis PvP is free. If you like it, you can support me on [Boosty](https://boosty.to/aloyb) or
[Hipolink](https://hipolink.net/aloyb). News about the plugin: [X @kwuwa_x](https://x.com/kwuwa_x).

## Credits

- Original plugin: [PvP TopPlates](https://github.com/Petra105/PvPTopPlates) by Petra105 (MIT licence).
- Made with the help of the AI Claude (Anthropic): ideas and the creation of features.
- Thanks to the Dalamud and FFXIVClientStructs teams.

## Building from source

.NET 10 SDK: `dotnet build PvPTopPlates.sln -c Release`. The plugin is in `PvPTopPlates/bin/x64/Release/`
(`JarvisPvP.dll`); add it under `/xlsettings` → Experimental → Dev Plugin Locations to load it as a dev plugin.

## Licence

MIT, see [LICENSE](LICENSE). Copyright (c) 2026 Petra105, copyright (c) 2026 Kwuwa for the Jarvis PvP changes.

FINAL FANTASY XIV © SQUARE ENIX. Jarvis PvP is not affiliated with or endorsed by Square Enix.
