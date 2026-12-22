# AzerothPocket V1.1 — In-Game Helper for Azeroth Survivors

**Language / 语言 / Idioma / Język / 言語:**  
**English** · [简体中文](README.zh-CN.md) · [Português (BR)](README.pt-BR.md) · [Polski](README.pl.md) · [日本語](README.ja.md)

> **Important — Scope & Restrictions:** **Co-op mode is NOT supported.** To avoid affecting game balance, this tool is intended **only for local, single-player gear farming, save experimentation and skill testing**. Do not use it in co-op sessions or any mode shared with other players.

A tiny (~170 KB), single-file, double-click-to-run in-game memory helper. It does only three things: **edit Gold, Reroll count, and Banish count**.

---

## Supported Game & Runtime

| Item | Detail |
| --- | --- |
| Game | Azeroth Survivors (by Aethus, `wow.aethus.pl`) |
| **Verified version** | **v0.148.0 (Windows x64)** |
| OS | Windows 10 / 11 x64 |
| Runtime | **.NET Framework 4.8 (built into Windows)** — no .NET 10 / runtime installation needed |
| Other game versions | Untested; game updates may change field offsets or the character layout and require re-locating |

---

## Features

- **Gold** — overwrite with any integer
- **Reroll count** — shared by skill and equipment rerolls
- **Banish count**
- **Double-click to run** — no installer, no extra runtime
- **Always on top** — keep the helper above a fullscreen game
- **Relocate** — manually rescan the current character in game memory
- **Single-field write** — press Enter inside any input box to write just that field
- **Write all** — click *Apply Values* to write all three at once
- **Auto re-locate** — if the game restarted (PID changed) or the character address became stale, the helper re-locates automatically and replays the pending write
- **Readback verification** — every write is read back to confirm; results appear in the status bar only, no popups interrupting the game
- **5 languages** — English, 简体中文, Português (BR), Polski, 日本語; switch from the top-right language button, or let first launch detect your system UI language (defaults to English)

---

## How to Use

1. Start the game and **enter a run** (the character structure only exists during a run).
2. Double-click `AzerothPocket.exe`. Tick *Always on top* if you play fullscreen.
3. Wait for the status bar to turn green: **"Located. Edit values and click Apply."**
   - If it says "Locating…", wait a few seconds.
   - If it says "Character not found…", enter a run and click *Relocate*.
4. Enter the values you want:
   - Click **Apply Values** to write all three fields, or
   - Press **Enter** in a single input box to write only that field.
5. Check the status bar: *"Applied all three"* means success. If the readback value differs, see below.

---

## If a Write Does Not Take Effect

Usually this means the helper locked onto the wrong character structure (game memory can hold several structures that pass validation, including leftovers from a previous run).

1. **Bring up the skill choice or equipment choice screen** (the three-choice upgrade screen).
2. Click **Relocate** in the helper and wait for the status bar to turn green.
3. Go back to the input boxes and **click Apply Values again**.

Re-locating on the skill/equipment choice screen makes the helper lock onto the currently active character structure, avoiding a stale one (symptom: PID/base points to a discarded character, readback matches but the game does not change).

> Re-locating once before writing is also recommended after switching class, restarting the game, or starting a new run.

---

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| "Game not running" / "Game closed" | Start the game and enter a run |
| Stuck on "Locating…" | First full-memory scan takes a few seconds; if it never finishes, click *Relocate* |
| "Cannot open process (permission denied?)" | Run the helper as Administrator |
| Write reports success but the game does not change | See *If a Write Does Not Take Effect*: re-locate on the skill/equipment choice screen and write again |
| Window freezes | Close and reopen the helper |

Log file: `gui.log` next to the executable (records locating and writes; attach it when reporting an issue).  
Language preference is saved in `lang.txt` next to the executable.

---

## Technical Notes (for maintainers)

All offsets are relative to the character structure base (measured on v0.148.0):

| Field | Offset | Note |
| --- | --- | --- |
| Level | `0x4D8` | used for validation |
| Gold | `0x4F0` | writable |
| Reroll | `0x5A4` | writable, shared by skills/equipment |
| Banish | `0x14F4` | writable. **`0xBE0` is a derived "display value + 1" field — writing it has no effect** |

- The character structure is located via an AOB signature (`1.0, 0.0, 1.0, 1.0, [36 bytes], -1.0`).
- Multiple candidates may pass validation; the **highest address** is chosen as the active character (the live character sits in the high main heap; discarded structures sit lower).
- The Banish offset was confirmed by differential testing: writing 8 then clicking Banish once changes it to 7.
- Source: `Program.cs` (WinForms) + `I18n.cs` (language table), project `AzerothPocket.csproj` targeting `net48`.

Build (Windows, .NET SDK):

```bash
dotnet build AzerothPocket.csproj -c Release
```

Output: `bin\Release\net48\AzerothPocket.exe` (single standalone exe).

---

## Credits

Based on the original trainer by **Ffive55**:  
[github.com/Ffive55/azeroth-survivors-trainer](https://github.com/Ffive55/azeroth-survivors-trainer) (supports game 0.119.0 / build 77b20bb3).

AzerothPocket is a lightweight rework for game **0.148.0**, keeping only the three in-run resource fields; offsets and locating logic were re-measured from scratch. Thanks to Ffive55 for the original open-source work.

---

## Disclaimer

For personal learning and local single-player use only. **Not for co-op mode.** Do not use it to disrupt online fairness or violate any game terms of service.
