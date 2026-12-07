# 설치·실행·저장 경로

**한국어** · [English](INSTALL.en.md)

## 준비물

Windows x64, 지원하는 PC 게임 자료 버전, 게임에 호환되는 REFramework, DualSense 또는 Edge가 필요합니다. USB와 활성화된 컨트롤러 오디오 장치를 우선 사용하세요. 배포 파일에 .NET 런타임이 포함되어 있습니다.

프로그램과 같은 폴더의 `OnimushaWotS.exe`를 우선 확인하고, 상위 폴더·이전 선택·Steam 설치 정보도 확인합니다. 찾지 못하면 게임 폴더 선택을 누르세요. 최초 설치나 필요한 버전 업데이트는 게임 종료 상태에서 자동 진행됩니다.

## 생성하는 파일

| 위치 | 내용 | 삭제 영향 |
| --- | --- | --- |
| `<게임>/reframework/autorun/onimusha_direction_probe.lua` | 게임 상태·관절·이벤트 수집 | 기능 중지 |
| `<게임>/reframework/autorun/onimusha_dualsense_bridge.lua` | 원본 기반 이벤트 전달 | 기능 중지 |
| `<게임>/reframework/autorun/onimusha_haptics_automation.lua` | 선택적으로 쓰는 REF 제어 메뉴 | 외부 관리창은 별도 |
| `<게임>/reframework/plugins/OnimushaHapticsLoader.dll` 및 `.ini` | 자동 기동과 감시 프로그램 연결 | 자동 실행 중지 |
| `<게임>/reframework/Onimusha-Haptics-Auto/bin` | 출력 워커와 의존성 | 게임 햅틱 실행 불가 |
| `<게임>/reframework/Onimusha-Haptics-Auto/config.json` | 사용자 강도·경로 설정 | 재설정 필요 |
| `<게임>/reframework/Onimusha-Haptics-Auto/backup` | 원래 Lua·플러그인 백업 | 제거 시 원본 복원 불가 |
| `<게임>/reframework/Onimusha-Haptics-Auto/data` | 프로필·상태·간단한 진단 기록 | 종류에 따라 재설치 필요 |
| `<게임>/reframework/Onimusha-Haptics-Assets/data/waves` | 신규 준비한 재생용 PCM 캐시 | 재셋업 전까지 재생 불가 |
| `<게임>/reframework/Onimusha-Haptics-Assets/data/native` | 로컬 PC 게임에서 준비한 추가 햅틱 | 재셋업 필요 |
| `<게임>/reframework/plugins/OnimushaEngineSpeaker.dll` | 게임 엔진 스피커 버스를 USB 듀얼센스 스피커로 연결 | 스피커 출력 중지 |
| `<게임>/natives/stm/sound/wwise/*.sbnk.1.x64*` (15개) | 스피커 믹서 음량을 PS5 값으로 고친 사운드 뱅크 사본 | 스피커 소리 무음 (원본 PAK로 동작) |
| `<게임>/re2_fw_config.txt`의 `LooseFileLoader_Enabled` | 위 사본을 읽도록 켬. 끄기·제거 시 원래 값 복원 | 스피커 소리 무음 |
| `<게임>/reframework/Onimusha-Haptics-Assets/data/speaker_banks` | 설치 시 준비한 스피커 뱅크 사본 (켜기용 보관) | 재설치 시 다시 준비 |
| `%LOCALAPPDATA%/OnimushaHaptics/setup.log` | 설치 기록 | 문제 분석 기록 소실 |
| `%LOCALAPPDATA%/OnimushaHaptics/settings.json` | 마지막 게임 폴더 선택 | 다음 실행 때 다시 탐색 |
| `%LOCALAPPDATA%/OnimushaHaptics/packages` | 설치용으로 푼 실행 자료 | 설치 성공 후 자동 정리, 필요하면 재생성 |

기존 원본 모드의 `Onimusha-DualSense*/data/waves`를 재사용할 수 있습니다. 실제 재생용 루트는 설치본 `config.json`의 **`original_mod`** 값입니다. 원본 모드 폴더를 통째로 삭제하기 전에 이 값을 확인하세요. 추가 native 자료는 자체 캐시에서 준비할 수 있습니다.

자료 준비 도중에는 `Onimusha-Haptics-Assets.pending-*`, 기존 자체 캐시 보존 시에는 `.previous-*`가 생길 수 있습니다. 관리창의 제거를 누르면 함께 삭제됩니다.

## 최초 준비 과정

1. REFramework·게임 실행파일·쓰기 권한·중복 출력 확인.
2. 내장 설치 파일 및 내려받는 도구의 고정 SHA256 확인.
3. 필요한 PAK 리소스만 추출하여 지원 버전의 해시인지 확인.
4. 기존 캐시의 WAV 헤더·PCM 해시·트리거 자료 검사.
5. 없거나 손상되었으면 임시 캐시에 추출·변환·추가 햅틱 준비.
6. 준비가 끝난 후 원본 백업 및 설치. 기존 설정은 병합 보존.
7. 성공 후 자체 생성 중간 자료와 설치용 복사본 정리.

게임 자료 버전이 다르면 추측해서 설치하지 않고 중단합니다. 오류 메시지와 setup.log를 확인하세요. 쓰기 권한이 필요할 때만 관리자 실행을 안내합니다.

## 제거와 전체 정리

게임을 종료하고 관리창에서 제거를 누르면 관리 대상 원본 파일과 `LooseFileLoader_Enabled` 값을 복원한 뒤, 위 표의 이 프로그램 소유 자료(실행본·백업·자체 캐시와 `.pending-*`/`.previous-*`·스피커 사운드 파일·로더 설정 파일·`reframework/data`의 상태 파일·`%LOCALAPPDATA%\OnimushaHaptics`)를 모두 삭제합니다. 다른 모드 파일, 게임 원본, 외부 원본 모드 캐시(`Onimusha-DualSense*`)는 삭제하지 않습니다. 설치 후 직접 바뀐 파일이 있으면 제거를 멈추고 보존합니다.

제거 후 다시 설치하면 필요한 자료를 처음부터 다시 준비합니다(클린 설치). REFramework 자체를 제거했다면 먼저 다시 설치해야 합니다. 관리창 EXE를 삭제하는 것만으로 설치된 자동 실행 플러그인이 제거되지는 않습니다.
