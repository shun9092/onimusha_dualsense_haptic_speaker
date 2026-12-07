# Download & install

[한국어](DOWNLOAD.md) · **English**

## 1. What to download

On the [latest release](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest) page, download **one** file from **Assets**.

| File | Who it is for |
| --- | --- |
| **`Onimusha-Haptics.exe`** (recommended) | Most users. No .NET install needed. |
| `*.sha256` | Optional, to verify the download is not corrupted |

`Source code (zip)` is for developers; regular users do not need it.

## 2. Requirements

- Windows 10/11 x64
- **Onimusha: Way of the Sword** on Steam
- [REFramework](https://github.com/praydog/REFramework) installed in the game (`dinput8.dll` must be in the game folder)
- DualSense or DualSense Edge **connected by USB** (recommended)
- Internet on first install: the game-data extraction tool is downloaded from its official source and its hash is checked.
- A few GB of free space for the one-time data preparation.

## 3. Install

1. **Close the game**, and any older haptics mod console.
2. Run the downloaded `Onimusha-Haptics.exe`.
   - If Windows shows "Windows protected your PC", click **More info → Run anyway**. It appears because this personal program is not code-signed.
3. It finds the game folder and starts installing.
   - If it cannot find it, click **Select game folder** and choose the folder containing `OnimushaWotS.exe`.
4. The first install checks, extracts and converts game data and prepares the speaker files; it can take a few minutes. **Do not close the window until it finishes.**
5. When it shows **Installed**, you can close the window.

## 4. Use

- **Just launch the game from Steam.** Haptics, triggers and speaker start automatically.
- Use the **DualSense speaker** checkbox and volume slider to change the speaker.
- Click **Haptic versions…** to pick PC or PS5 per feedback. With the game closed, **▶ Try** lets you feel the PS5 version and then the PC version. Click **Save** when done. Everything starts as PC.
- To stop using it for a while, close the game and click **Turn auto-start off**. Click **Turn auto-start on** to use it again.

## 5. Update

1. Close the game.
2. Download and run the new `Onimusha-Haptics.exe`.
3. It detects the new version and updates automatically. Your settings and original backups are kept.

## 6. Remove

Close the game and click **Uninstall** in the manager window.

- Original files and the REFramework loose file loader setting are restored to how they were before installing.
- **Everything this program installed is deleted**, nothing left behind:
  - 3 scripts, 2 plugins and the loader settings file, 15 speaker sound files (and the `natives` folders if they become empty)
  - `reframework/Onimusha-Haptics-Auto` (program and backups), `reframework/Onimusha-Haptics-Assets` (audio cache)
  - this mod's status files in `reframework/data`, and `%LOCALAPPDATA%\OnimushaHaptics` (settings and install log)
- **Other mods, original game files and an existing original mod folder (`Onimusha-DualSense*`) are not deleted.**
- To use it again, click **Install / Update**; it performs a fresh clean install.

> For the tested environment and what is not guaranteed, see [Test & build environment](README.en.md#test--build-environment).

## 7. Troubleshooting

| Symptom | What to check |
| --- | --- |
| "Install a REFramework build compatible with the game first." | Install REFramework (`dinput8.dll`) in the game folder first. |
| "Close the game normally before…" | Make sure the game and any older haptics console are closed. |
| Vibration works but triggers/speaker do not | Make sure **exactly one** controller is connected **by USB**. Click **Restart output** or restart the game. |
| Only the speaker is silent | Check that **DualSense speaker** is checked and the volume is not 0. Also check that the DualSense speaker device is not disabled in Windows sound settings. |
| Speaker data check failed / unsupported game sound version | The game was updated and its sound data changed. Use it without the speaker until a new version is released, or open an issue. |
| Other errors | Attach the relevant part of `%LOCALAPPDATA%\OnimushaHaptics\setup.log` to an [issue](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/issues). |
