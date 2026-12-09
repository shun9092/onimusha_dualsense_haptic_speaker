# PS5 haptic choice (3.24)

[한국어](PS5-HAPTICS.md) · **English**

For each feedback you can choose the **PC mod feel** or the **original PS5 feel**.

## What changes

The PS5 version also sends some game sounds to a dedicated haptics path, and that sound wave drives the DualSense actuators directly. The PC game contains the same path, but it is blocked in two places:

- the path's output device is "No Output" (PS5: Wwise Motion)
- the 232 sends into the path are at -96 dB (silent)

Instead of the blocked path, this mod renders the same sounds with the PS5 level and filter and plays them through its existing output.

| Group | Count | Content |
| --- | ---: | --- |
| Feedback both versions have | 112 | slash contact 61, menus/UI 43, authored haptic waves 5, parry/deflect 3 |
| PS5-only feedback | 61 | player effects (Kien/skills) 36, menus/UI 11, player actions 6, soul absorption 3, items 3, enemy effects 2 |
| PC-only feedback | about 280 | guard, swings, footsteps, special moves, trigger vibration and more |

- **Adaptive triggers (L2/R2 resistance)** use identical data on PS5 and PC, so there is nothing to choose; they always work.
- **Only the 112 both-version feedbacks are a choice.** They default to PC.
- **Feedback that exists in only one version has an on/off switch (3.24.3, on by default).** When on, the 61 PS5-only feedbacks are added on top of the PC mod, and PC-only feedback (sheathing included) plays from the PC mod. Off silences just that feedback. You can try them.
- **PS5 menu / UI, 43 feedbacks (fixed in 3.24.3):** the PS5 version puts menu haptics on separate sounds the PC game never plays, so up to 3.24.2 choosing PS5 made menus silent. Such feedback now cycles through its PS5 waves.
- **Sustained loops (3.24.4):** PS5 Kien/skill 01 (one sound, infinite loop) and 31 (six short sounds, continuous random) repeat until the game posts their Stop events. They rest while paused and resume, with a 5-minute safety limit. "Fired together with" in the window shows when they happen.
- **PS5 gaps (3.24.4):** a branch the PS5 source leaves without vibration is filled with the PC feedback. With PS5 chosen, your technique effects (issen/dead-heat cuts, blade flick, blade clash, contact sounds during a defense) keep the PC feedback. Since 3.24.6 the deflect and parry sounds themselves follow your choice.
- **Live changes (3.24.4, refined in 3.24.5):** switch changes apply in game at once, and the window shows "Applied in the game" once the game side has read them. ▶ Try vibrates even while the game is paused or the window is in front.
- **Alt+Tab (3.24.5):** feedback arriving within 0.6 s of a window switch (such as the game's pause-menu sound) does not reach the actuators or the speaker.

![Haptic versions](images/versions-en.png)

## How to choose

1. Click **Haptic versions…** in the manager.
2. Flip the switch of a both-version row left (PC) or right (PS5). Single-version rows have no switch.
3. **▶ Try** plays the **PS5 version, then the PC version**, and shows which one is playing (game closed, controller on USB).
4. **All PC / All PS5** and the per-category buttons change many rows at once.
5. Click **Save**. If the game is running, the output restarts so it applies immediately.

### Finding which move a feedback belongs to (3.24.1)

Rows such as "Slash contact 01" are numbered because the game data has no names for them. Slash contacts appear to depend on **what was hit (enemy, armour, material) and attack strength** rather than on the move itself.

1. Open the version window during play (windowed mode recommended) and click **Reset**.
2. Hit the same enemy a few times with the same move.
3. The rows whose count went up (highlighted yellow) are that feedback. **Fired in game only** narrows the list.
4. Click the name to rename it, e.g. "Heavy slash - normal enemy". Clear it to restore the original name.

- Counts restart when the game is launched again.

## How the PS5 feel is made

1. **Analysis (developer):** from the PS5 sound data we found which event sends which sound to the haptics path at how many dB. Only those **numbers** are stored in [assets/bin/ps5_haptics_spec.json](../assets/bin/ps5_haptics_spec.json): event IDs, media IDs, dB, bank paths and SHA-256 hashes.
2. **Install (your PC):** the installer extracts the 11 relevant sound banks from **your PC game's PAK**, verifies their hashes and decodes the sounds.
3. Each sound is scaled by its PS5 send level and filtered with the PS5 haptics EQ (60 Hz high-pass, Q 3); looping effects are cut to 3 s. The 319 haptic waves are created on your PC.
4. **Runtime:** for a shared feedback set to PS5, when the PC mod's normal detection picks a sound (the same branch), the PS5 wave of that sound plays instead. Branches that the PS5 data does not send to haptics stay silent, as on PS5. PS5-only feedback is routed only when switched on.

- **No PS5 files or game audio are distributed.** You do not need the PS5 version.
- Game files (PAK/EXE) are not modified. If a game update changes the sound data, the hash check stops and only the PS5 choice becomes unavailable; PC mode keeps working.
- Publishing these numbers follows the same approach as the speaker feature (`speaker_bank_patches.json`).

## Limits

- This is data analysis and PC reproduction, not a measurement on PS5 hardware. The PS5 system vibration strength setting is unknown; digital full scale is assumed to be full vibration.
- Sounds sent at +7 to +11 dB (deflect, slash contact) clip at full scale.
- Looping effects (Kien etc.) play for up to 3 s rather than following their stop signal.
- In-game feel has not been fully verified yet.
