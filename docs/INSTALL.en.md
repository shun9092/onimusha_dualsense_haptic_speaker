# Installed files and paths

[한국어](INSTALL.md) · **English**

## Requirements

Windows x64, a supported PC game data version, REFramework compatible with the game, and a DualSense or DualSense Edge. Prefer USB with the controller audio device enabled. The release file includes the .NET runtime.

The manager looks for `OnimushaWotS.exe` next to itself, in parent folders, in the previously chosen folder and in Steam's library information. If none is found, use **Select game folder**. First install and version updates run automatically while the game is closed.

## Files created

| Location | Purpose |
| --- | --- |
| `<game>/reframework/autorun/onimusha_direction_probe.lua` | Collects game state, joints and events |
| `<game>/reframework/autorun/onimusha_dualsense_bridge.lua` | Event bridge based on the original mod |
| `<game>/reframework/autorun/onimusha_haptics_automation.lua` | Optional in-game REF control menu |
| `<game>/reframework/plugins/OnimushaHapticsLoader.dll` and `.ini` | Auto start and supervisor connection |
| `<game>/reframework/plugins/OnimushaEngineSpeaker.dll` | Connects the game's speaker bus to the USB DualSense speaker |
| `<game>/natives/stm/sound/wwise/*.sbnk.1.x64*` (15) | Sound bank copies with speaker mixer volumes set to PS5 values |
| `LooseFileLoader_Enabled` in `<game>/re2_fw_config.txt` | Turned on so the copies above are read; restored on off/remove |
| `<game>/reframework/Onimusha-Haptics-Auto/` | Output program (`bin`), user settings (`config.json`), original backups (`backup`), profiles and status (`data`) |
| `<game>/reframework/Onimusha-Haptics-Assets/` | Playback PCM cache, extra native haptics and speaker bank copies prepared from the local game |
| `<game>/reframework/data/onimusha_*.json` | Runtime status files of this mod |
| `%LOCALAPPDATA%/OnimushaHaptics/` | Install log, last game folder, temporary install packages |

An existing original mod cache `Onimusha-DualSense*/data/waves` may be reused; the active playback root is `original_mod` in the installed `config.json`. During preparation, `Onimusha-Haptics-Assets.pending-*` or `.previous-*` folders can appear.

## First-time preparation

1. Checks REFramework, the game executable, write access and duplicate output programs.
2. Verifies the embedded payload and the pinned SHA-256 of downloaded tools.
3. Extracts only the needed PAK resources and checks they match a supported version.
4. Checks the existing cache (WAV headers, PCM hashes, trigger data).
5. If missing or damaged, extracts, converts and prepares extra haptics in a temporary cache.
6. Backs up originals and installs; existing settings are merged and kept.
7. Cleans up its own intermediate files and install copies.

If the game data version differs, it stops instead of guessing. See the error message and setup.log.

## Removal

Close the game and click **Uninstall**. The managed original files and `LooseFileLoader_Enabled` are restored, then everything owned by this program listed above (program, backups, own cache including `.pending-*`/`.previous-*`, speaker sound files, loader settings file, status files in `reframework/data`, `%LOCALAPPDATA%\OnimushaHaptics`) is deleted. Other mods, original game files and an external original mod cache (`Onimusha-DualSense*`) are not deleted. If one of our files was changed after install, removal stops and keeps it.

Installing again afterwards prepares everything from scratch (clean install). Deleting only the manager EXE does not remove the installed auto-start plugin; use **Uninstall**.
