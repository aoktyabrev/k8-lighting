# K8 Lighting

A Windows tray utility for the **Keychron K8 RGB** running the custom firmware
[keychron-k8-qmk-bluetooth](https://github.com/aoktyabrev/keychron-k8-qmk-bluetooth).
It drives the per-key lighting from profiles kept on the computer and shows
the active input language on the keyboard itself, so you know the layout
without looking at the screen.

![Lighting tab](docs/lighting.png)

## Requirements

- **Keyboard:** Keychron K8 RGB, ANSI (87 keys), with the firmware
  [keychron-k8-qmk-bluetooth](https://github.com/aoktyabrev/keychron-k8-qmk-bluetooth)
  v1.0.0-beta.3 or later. The utility uses that firmware's OpenRGB interface:
  with the stock Keychron firmware or other QMK builds it does not find the
  keyboard. White-backlight and ISO models are not supported.
- **Connection:** USB cable. Over Bluetooth the firmware does not accept
  lighting commands.
- **System:** Windows 10 or 11, x64. There are no builds for Linux or macOS:
  the window, the HID access and the layout, program and modifier detection
  are Windows-specific.
- **Languages:** English, Russian and Ukrainian layouts. The window is in
  English by default; Russian can be chosen under Settings → Language.

## Download

Releases: <https://github.com/aoktyabrev/k8-lighting/releases>. Each release
has `K8Lighting.exe` (self-contained, no .NET install needed) and
`SHA256SUMS`. Check the file, then run it; it lives in the tray:

```powershell
Get-FileHash K8Lighting.exe -Algorithm SHA256
```

The executable is not code-signed, so Windows SmartScreen may ask for
confirmation on first start.

## Privacy

The utility asks Windows which keyboard layout is active, which program owns
the window in front, and (for shortcut hints) whether Ctrl, Alt, Shift or Win
is held. It does not read, hook or record any other key, and it sends nothing
over the network. Settings and profiles stay in `%LOCALAPPDATA%\K8Lighting`.

## Status

Pre-release. Tested by the author on a K8: profiles, colours per
language, language switching, game profiles and shortcut hints. Not yet
confirmed: windows run as administrator, every switch effect at every
setting, console windows other than the classic console.
`TESTING.ru.md` is the author's test checklist (in Russian).

## What it does

- Keeps lighting profiles on the computer (`%LOCALAPPDATA%\K8Lighting`):
  a colour for each key group, per-key colours, brightness.
- A profile can give EN, RU and UA their own group and key colours on top of
  the common ones. Precedence: the language's key colour, the common key
  colour, the language's group colour, the common group colour. The letter
  extension uses the Letters colour of the language.
- Watches the keyboard layout of the window in focus. It asks Windows which
  layout is active; it does not read or hook keystrokes.
- Shortcut hints (`Hints` tab, screenshot below): while Ctrl, Alt or Win is held longer than a
  delay (300 ms by default), the keys of frequent combinations light up in
  the hint colour; other keys can be kept, dimmed or turned off, and hints
  can blink instead. Sets: Windows (everywhere), PhpStorm (`phpstorm64.exe`),
  and your own for any program; each set's keys are chosen by clicking the
  on-screen keyboard. For this the utility polls only the state of Ctrl,
  Alt, Shift and Win (`GetAsyncKeyState`); no other key is read, hooked or
  recorded. Hints can be turned off, globally or per profile; game
  templates have them off.
- `All settings` shows the fine settings as well: dimming level, blink
  period, held-key colour, Shift-only hints, more combinations, a set that
  replaces the common ones in its program, the quick-switch threshold.
- On a language switch:
  - every key that types a letter in the new language takes the Letters
    colour (Russian and Ukrainian have more letter keys than English);
  - the letter keys flash once in the language colour;
  - an indicator key (Esc by default, any key can be chosen) stays in the
    language colour.
- The switch can run one of four effects: a letter flash, a double flash, a
  wave of the language colour from the indicator key, or a smooth change.
  Effects start from what the keyboard shows, so quick switches stay smooth.
- Caps Lock can light its key or every letter key in a chosen colour.
- Programs can have their own profile while they are in the foreground
  (`Games and programs` tab), with game templates for WASD games, Minecraft and
  Half-Life that follow the games' default key bindings.
- The lighting can go off while the screen is off or the PC sleeps (two
  settings). Locking alone keeps it on, so the keys stay readable at the
  sign-in screen; it comes back on waking, before the password is entered.
- Letter keys come from the layouts installed in Windows (`ToUnicodeEx`),
  with the standard layouts as a fallback. Console windows are asked for their
  layout through the console API, as their thread does not report it.

![Hints tab](docs/hints.png)

![Games and programs tab](docs/games.png)

## Colours on the K8

The SN32F24xB LED driver of the firmware scans 6 key rows × 3 colour channels, one channel of
one row at a time (`drivers/led/sn32/rgb_matrix_sn32f24xb.c`). By the timer
settings in that driver a full scan repeats about 128 times a second (computed,
not measured). The red, green and blue parts of a key therefore light at
different moments:

- one channel (red, green, blue) is the calmest;
- two channels (yellow, cyan, magenta, orange) are usually fine;
- three channels (white, pastels) are visibly composite and may flicker;
- a faint tint (a channel below 1/8 of the strongest, e.g. `#E01010`) hardly
  changes the colour but adds short, flickering pulses.

The utility rates every colour (⚠ on composite ones), offers a palette of
one- and two-channel colours, removes faint tints on request, and warns when
a language colour is too close to the Letters colour for its flash to be seen.
The built-in profiles use no white or composite colours; **Reset** gives a
built-in profile its original colours back. Built-in profiles saved with older
factory colours (no `preset` version in the file) are replaced by the current
ones at start; user profiles and copies are never changed.

## How it talks to the keyboard

The firmware's OpenRGB protocol (0x0D) on the RAW HID interface
(usage page `FF60`, usage `61`), with 65-byte reports:

- At connection it checks the protocol version, 87 LEDs and the LED
  coordinates against its key map, and remembers the current mode and colours.
- It selects Direct mode with `save = 0`; nothing is written to the keyboard's
  EEPROM or Flash. Only changed LEDs are sent.
- On pause and on exit it puts the previous colours and mode back.
- If a profile or mode is chosen on the keyboard itself, the utility steps
  aside and waits for Resume.

To keep a lighting for Bluetooth use, save it on the keyboard with
Fn+Shift+4…7 while on cable (firmware feature).

## Build

.NET SDK 10 (see `global.json`). Building on Linux works through
`EnableWindowsTargeting`.

```bash
dotnet build K8Lighting.slnx -c Release
dotnet run --project tests/K8Lighting.Tests -c Release
dotnet publish src/K8Lighting.App -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o artifacts/win-x64
```

Command-line options of `K8Lighting.exe`:

| Option | Purpose |
| --- | --- |
| `--minimized` | start in the tray (used by autostart) |
| `--probe FILE` | read-only check: interfaces, firmware, mode, letters per language |
| `--snapshot FILE [EN\|RU\|UA\|warn\|langs\|picker\|programs\|hints\|hints-all]` | render the window (or the colour picker) to PNG without a keyboard or saved data |

## Layout

| Project | Contents |
| --- | --- |
| `K8Lighting.Core` | key map, languages, profiles, renderer, protocol, device session, engine |
| `K8Lighting.Windows` | HID (SetupAPI/hid.dll), layout monitor, letters from Windows layouts, autostart |
| `K8Lighting.App` | WinForms window, keyboard view, tray |
| `tests/K8Lighting.Tests` | tests against a firmware model |

## Limitations

- USB only. Over Bluetooth the firmware does not accept OpenRGB commands.
- Windows only.
- The utility must be running for the language indication.
- Layouts other than EN/RU/UA leave the lighting unchanged.

## License

GPL-2.0-or-later. See `LICENSE`.
