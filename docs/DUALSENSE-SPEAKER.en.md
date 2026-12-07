# How the DualSense speaker output works

[한국어](DUALSENSE-SPEAKER.md) · **English**

## What differs between PS5 and PC

The Wwise sound data (bank version 150) of the PS5 and PC versions was compared.

- **Routing:** sounds meant for the controller speaker go to a dedicated bus family (root bus `1334442663`).
  - PS5 outputs this bus to the controller speaker device.
  - PC sends the same bus to `No Output`.
- **Volume:** the **24** Actor-Mixers feeding that bus are authored at **-96 dB** (effectively silent) on PC. On PS5 they are 0 / -9 / -12 dB.
  - 23 sound-effect mixers
  - 1 dialogue mixer

## What this mod does

1. **SoundBank copies:** at install time, 15 sound banks are extracted from the game PAK on the user's PC with [ree-pak-cli](https://github.com/eigeen/ree-pak-rs).
   - 6 regular banks: `hit_cmn`, `gui_cmn`, `pl000_shell`, `pl_cmn_efx`, `item_cmn`, `gm800_100_01`
   - 1 dialogue bank: 9 language variants
2. **Check and patch:** after verifying each original SHA-256, only 32 mixer Volume values (4-byte floats) are changed to the PS5 values, and the result SHA-256 is verified too.
3. **Install:** the results are added to `<game>/natives/stm/sound/wwise/` and read through REFramework's `LooseFileLoader`. The original PAK is unchanged.
4. **Output:** the REFramework plugin `OnimushaEngineSpeaker.dll` adds a USB DualSense speaker output to the game's Wwise engine and connects the speaker bus to it. The game engine plays the sounds itself (no pre-recorded audio).
5. **Controller setup:** the output program enables the DualSense speaker path and volume over HID.

Patch list: [assets/bin/speaker_bank_patches.json](../assets/bin/speaker_bank_patches.json). It contains only paths, hashes, offsets and volumes; no game data.

## Sounds that go to the speaker (per PS5 data)

| Sound bank | Sounds |
| --- | --- |
| `hit_cmn` | Hits such as parry, guard, deflect |
| `hit_blood_spray`, `soul_pl` | Slashes, soul absorption (these routes were already open on PC) |
| `pl_cmn_efx`, `pl000_shell` | Player effects (Kien etc.) |
| `gui_cmn` | Menus, UI, cursor movement, selection |
| `item_cmn` | Items |
| `gm800_100_01` | A specific gimmick |
| `nos002_00_20_dialogue` | Dialogue in a specific scene (TV and speaker at the same time) |

Of the 2,650 PS5 banks, only those above contain a speaker route, and no other bank inherits a speaker mixer. So **environment and object destruction sounds are not speaker sounds on PS5 either.**

## Limits

- If a game update changes these sound banks, the hash check refuses to install the speaker part. A new patch list is needed.
- This was not recorded side by side with real PS5 hardware; it is based on data analysis and listening on PC.
- The older [direct PS5 audio playback experiment](CONTROLLER-SPEAKER-EXPERIMENT.md) (Korean) is not used by the normal install.
