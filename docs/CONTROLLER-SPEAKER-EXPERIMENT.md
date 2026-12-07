> 이전 실험 기록입니다. 현재 설치본의 스피커 출력은 [DUALSENSE-SPEAKER.md](DUALSENSE-SPEAKER.md)의 게임 엔진 방식입니다.

# USB controller speaker experiment

The experimental `src/SpeakerTester` UI and Worker `--speaker` mode use a separate audio bus while retaining the existing haptic output. This is not enabled by the normal manager installer. Local, personally extracted PS5 speaker WAV files and a generated `data/speaker/routes.json` are required; these assets are intentionally not distributed.

Thirty event graphs were matched bank-by-bank against PC metadata; sixteen produced PCM in offline checks. Fourteen remain silent because live state or tonal RTPC values are unavailable. Random container rules are recreated with an independent RNG, not the game's exact random state. Final PS5 DSP, speaker hardware delivery and in-game timing are not verified. Existing approved haptic strengths are unchanged.

Compile the tester with `dotnet publish src/SpeakerTester/SpeakerTester.csproj -c Release`. Place its output beside the Worker DLL in the runtime `bin` folder. USB and .NET 9 Windows Desktop x64 are required. No PS5 game data, full media cache or personal logs belong in this repository.

Version 3.21.1 increases speaker hardware volume to 100 and default software gain to 1.4, adds a 0–100 volume control (default 70), and applies a ±0.70 soft limiter only to speaker channels. Windows endpoint volume and existing haptic/trigger settings are unchanged. Twenty-three offline checks passed; physical loudness remains to be verified.

Version 3.21.2 labels the control as 0–5.0× the initial 3.21.0 software signal (0.35), with default gain 1.75. This is not five times the previous audible level; the previous 100% gain was 2.0. All 44 enabled sources were compared with PC same-bank/media counterparts: identical PCM format/duration, correlation 0.8994–0.9976. Individual gameplay labels such as crate destruction and exact live PS5 random selection remain unverified. Twenty-four checks passed.
