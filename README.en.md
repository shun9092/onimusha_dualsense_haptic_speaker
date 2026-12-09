# Onimusha DualSense Haptics & Speaker

[한국어](README.md) · **English**

[![Windows build](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/actions/workflows/windows.yml/badge.svg)](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/actions/workflows/windows.yml)

**[⬇ Download & install](DOWNLOAD.en.md)** · [Latest release](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest) · [How the DualSense speaker works](docs/DUALSENSE-SPEAKER.en.md) · [PS5 haptic choice](docs/PS5-HAPTICS.en.md) · [Installed files](docs/INSTALL.en.md) · [Building from source](docs/BUILD.md)

**An unofficial DualSense / DualSense Edge mod for the PC (Steam) version of Onimusha: Way of the Sword.**

- **Haptics & adaptive triggers:** tuned vibration and L2/R2 resistance for parry, deflect, guard, Issen, sheathing, Ki/Kien, soul absorption, bow and more.
- **DualSense speaker:** the sounds the PS5 version plays through the controller speaker also play through the controller speaker on PC: parry, guard, deflect, slashes, soul absorption, Kien, menus/UI, items and more.
- **Per-feedback PC / PS5 choice:** for the 112 feedbacks that exist in both versions, choose the PC mod feel or the original PS5 feel one by one. Feedback that exists in only one version has a simple on/off switch, on by default (61 PS5-only: sustained Kien/skill rumble, soul absorption, items, menus… / about 280 PC-only: guard, swings, footsteps, sheathing…). Try each sample on the controller before choosing.
- **English / Korean UI:** the manager can be switched between English and Korean (link at the right of the window).
- **Auto start:** install once and it starts automatically whenever you launch the game from Steam. The manager window lets you turn it off/on or remove it completely.

Based on [AInine9/Onimusha-DualSense](https://github.com/AInine9/Onimusha-DualSense), with user-tuned haptics, event detection, auto start and the DualSense speaker added. Not affiliated with CAPCOM or Sony.

## Quick start

1. Install a compatible [REFramework](https://github.com/praydog/REFramework) for the game.
2. Download `Onimusha-Haptics.exe` from [Releases](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest).
3. With the game closed, run it. It finds the game folder and installs automatically.
4. From then on, **just launch the game from Steam**; haptics and speaker start on their own.

Step-by-step instructions and troubleshooting: **[DOWNLOAD.en.md](DOWNLOAD.en.md)**.

## Manager window

![Manager window](docs/images/main-en.png)

The window follows the Windows display language on first run (Korean → Korean, otherwise English). Switch with the **한국어 / English** link.

| Button | What it does |
| --- | --- |
| Install / Update | First install or update to a new version (game must be closed) |
| Launch game | Launches the game through Steam |
| Stop / Resume haptics | Pauses or resumes output for the current game session only |
| Auto-start off / on | Off removes every file added to the game and restores settings; On reinstalls instantly from the kept copy (game must be closed) |
| Uninstall | Restores the original files/settings and **deletes everything this program installed** (scripts, plugins, speaker sound files, audio cache, settings, logs). Other mods and original game files are untouched. Installing again is a clean install |
| DualSense speaker | Speaker volume (0–100%, default 50%). **0% turns the speaker off.** Changing it during play restarts the output so it applies immediately |
| Vibration strength | Scales every vibration at once (0–100%). **50% is the default**; applies at once, even in game. The output ceiling stays, so at 100% strong vibrations may not get stronger |
| Haptic versions | Opens the window below to pick PC or PS5, on/off and strength per feedback |

### Haptic versions window

![Haptic versions](docs/images/versions-en.png)

- **Both PC and PS5 (112):** switch left = PC mod, right = PS5. Everything starts as PC.
- **PS5 only / PC only:** one version only, so the switch is just **on/off** (on by default). PC mod basics such as sheathing and Kien activation (sparks) can be switched off here too. Adaptive triggers are unchanged.
- **Strength:** every row has a strength bar. 50% is the default; drag it or use the mouse wheel, double-click returns to 50%. **All 50%** resets them all.
- **About:** each row's **About** button shows what the feedback is, when it fires and how often it vibrated in game. The full list is in [Feedback list](docs/FEEDBACK-LIST.en.md).
- **Window size:** resizable in every direction. Esc closes it.
- **Live in game:** change switches while the game runs and they apply at once; no restart needed.
- **▶ Try:** for both-version feedback, plays PS5 then PC and shows which one is playing. Works while the game runs too, even paused (USB), at the strength you set.
- **What really vibrated:** each row shows "N times → M felt"; hover it for why it did not vibrate and what fired together with it. Zero felt is shown in red.
- **In-game counts:** each row shows how many times it fired this run and when; rows that just went up turn yellow. **Reset** → use the same move a few times → the rows that went up are that move. Click a name to rename it.
- Click a group title to expand or collapse it. Single-version groups start collapsed.

![Groups](docs/images/versions-groups-en.png)

## Steam game files are not modified

- The game executable and PAK files (`re_chunk_000.pak`, etc.) are **never modified.**
- **Speaker:** in the PC sound data, the mixers that feed the controller speaker are set to -96 dB (silent). The PS5 version uses 0 / -9 / -12 dB.
  - At install time the mod extracts the 15 affected sound banks **from your own PC game** and changes only 32 volume values to the PS5 values.
  - The patched copies are **added** under `natives/stm/sound/wwise`, and the REFramework loose file loader reads them instead of the originals.
  - Originals and results are checked with SHA-256; if your game version differs, the speaker part is not installed.
  - This repository and the release files contain **no game data**: only paths, hashes, offsets and volume values ([speaker_bank_patches.json](assets/bin/speaker_bank_patches.json)).
- Only the REFramework setting `LooseFileLoader_Enabled` is turned on; turning the mod off or removing it restores the previous value.
- If a different file with the same name already exists, it is never overwritten or deleted.

- **PS5 haptics:** only **numbers** derived from the PS5 data (which event sends which sound to the haptics, at how many dB) are in [ps5_haptics_spec.json](assets/bin/ps5_haptics_spec.json).
  - The haptic waves are made at install time **from your own PC game's sounds**, with that level and the PS5 haptics filter applied, on your PC.
  - No PS5 files or game audio are distributed, and you do not need the PS5 version. Game files are not modified.

Details of the PS5 data analysis: [docs/DUALSENSE-SPEAKER.en.md](docs/DUALSENSE-SPEAKER.en.md) and [docs/PS5-HAPTICS.en.md](docs/PS5-HAPTICS.en.md).

## Release file

A single `Onimusha-Haptics.exe`. The .NET runtime is included, so nothing else needs to be installed.

## Test & build environment

This project was built and tested in the actual game on the developer's own PC.

| Component | Specification |
| --- | --- |
| OS | Windows 11 26H2 (build 26300.9974) |
| CPU | AMD Ryzen 7 9800X3D |
| Memory | 96 GB |
| GPU | NVIDIA GeForce RTX 5090 |
| Controller | DualSense Edge (wired USB) |
| Game | Onimusha: Way of the Sword (Steam) + REFramework |

> **Notice:** Testing and builds were done only in the environment above. Operation on every PC is not guaranteed. Results may vary with hardware, Windows version, drivers, game or REFramework updates, and other installed mods.

## Tested scope and limits

- Haptics, triggers and speaker were confirmed on a **USB-connected DualSense Edge**.
- Wireless (Pico 2W / DS5Dongle, plain Bluetooth) is not guaranteed to behave the same.
- Works with **Steam Input enabled**: the output program is started through Windows Explorer, outside the game process tree, because Steam hides the real controller from processes inside the game.
- Object destruction sounds are, according to the data, not speaker sounds on PS5 either.
- This is not a physically exact blade-contact simulation, and it has not been verified against every enemy, animation or future game update.

## Development & issues

- [Build, GitHub Actions, releases](docs/BUILD.md) · [Architecture and verification](docs/ARCHITECTURE.md) · [Changelog](CHANGELOG.md) (Korean)
- [Report an issue](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/issues): include the version, connection type (USB etc.), what went wrong, and the relevant part of `%LOCALAPPDATA%/OnimushaHaptics/setup.log`. Do not upload account information or game files.

## License

Code is under the [MIT License](LICENSE). Upstream project and component notices: [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt).
