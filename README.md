# 귀무자 DualSense 햅틱·스피커

**한국어** · [English](README.en.md)

[![Windows build](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/actions/workflows/windows.yml/badge.svg)](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/actions/workflows/windows.yml)

**[⬇ 다운로드·설치 방법](DOWNLOAD.md)** · [최신 릴리스](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest) · [듀얼센스 스피커 원리](docs/DUALSENSE-SPEAKER.md) · [PS5판 햅틱 선택](docs/PS5-HAPTICS.md) · [설치·저장 경로](docs/INSTALL.md) · [소스 빌드](docs/BUILD.md)

**Onimusha: Way of the Sword(귀무자 검의 길) PC판을 위한 DualSense / DualSense Edge 비공식 모드입니다.**

- **햅틱·어댑티브 트리거:** 패링·쳐내기·가드·일격·납도·기염·혼 흡수·활 등의 촉감과 L2/R2 장력을 연결합니다.
- **듀얼센스 스피커:** PS5판에서 컨트롤러 스피커로 나오는 소리를 PC에서도 스피커로 출력합니다. 패링·가드·쳐내기·베기·혼 흡수·기염·메뉴·UI·아이템 등이 해당됩니다.
- **피드백별 PC판 / PS5판 선택:** PC·PS5 둘 다 있는 피드백 112개는 PC 모드 촉감과 PS5판 원본 촉감 중에서 하나씩 고를 수 있습니다. 한쪽에만 있는 피드백은 그 버전으로 고정되어 항상 적용됩니다(PS5에만 있는 61개: 기염·스킬 지속 진동, 혼 흡수, 아이템, 메뉴 등 / PC 모드에만 있는 약 280개: 가드·휘두르기·발소리 등). 샘플을 직접 느껴보고 고르면 됩니다.
- **한국어 / English:** 관리 프로그램 화면 언어를 바꿀 수 있습니다(관리창 오른쪽의 English / 한국어).
- **자동 실행:** 한 번 설치하면 Steam에서 게임을 켤 때 자동으로 시작합니다. 관리창에서 켜기/끄기와 제거를 할 수 있습니다.

[AInine9/Onimusha-DualSense](https://github.com/AInine9/Onimusha-DualSense)를 바탕으로 사용자 조정 촉감, 이벤트 판별, 자동 실행, 듀얼센스 스피커 기능을 더한 프로젝트입니다. CAPCOM·Sony의 공식 제품이 아닙니다.

## 빠른 시작

1. 게임에 호환되는 [REFramework](https://github.com/praydog/REFramework)를 설치합니다.
2. [Releases](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest)에서 `Onimusha-Haptics.exe`를 받습니다.
3. 게임을 종료한 상태에서 실행하면 게임 폴더를 찾아 자동으로 설치합니다.
4. 이후에는 **Steam에서 게임만 실행**하면 햅틱과 스피커가 자동으로 시작됩니다.

자세한 순서와 문제 해결은 **[DOWNLOAD.md](DOWNLOAD.md)** 를 보세요.

## 관리창

![관리창](docs/images/main-ko.png)

| 버튼 | 동작 |
| --- | --- |
| 설치 / 업데이트 | 처음 설치 또는 새 버전으로 업데이트 (게임 종료 상태) |
| 게임 실행 | Steam으로 게임 실행 |
| 햅틱 중지 / 재개 | 게임 중 현재 세션에서만 멈춤·재개 |
| 자동 실행 끄기 / 켜기 | 끄면 게임에 추가한 파일을 모두 빼고 설정을 원래대로 돌립니다. 켜면 보관한 사본으로 즉시 다시 설치합니다 (게임 종료 상태) |
| 제거 | 원래 파일·설정을 복원하고, 이 프로그램이 설치한 자료(스크립트·플러그인·스피커 사운드 파일·음원 캐시·설정·기록)를 **모두 삭제**. 다른 모드와 게임 원본은 건드리지 않음. 다시 설치하면 처음부터 새로 설치 |
| 듀얼센스 스피커 출력 / 음량 | 스피커 사용 여부와 음량(0~100%). 게임 중 변경하면 출력을 다시 시작해 바로 적용 |
| 햅틱 버전 선택… | 새 창에서 피드백마다 PC판 / PS5판 선택. 아래 설명 참고 |
| English / 한국어 | 화면 언어 전환 |

### 햅틱 버전 선택 창

![햅틱 버전 선택](docs/images/versions-ko.png)

- **PC·PS5 둘 다 있음 (112개):** 스위치 왼쪽 = PC 모드, 오른쪽 = PS5판. 처음에는 모두 PC입니다.
- **PS5에만 있음 / PC에만 있음:** 하나뿐이라 그 버전으로 고정되어 항상 적용됩니다. 어댑티브 트리거도 항상 적용됩니다.
- **▶ 샘플:** 두 버전이면 PS5판 → PC 모드 순서로 재생하고 지금 어떤 버전인지 표시합니다(게임 종료, USB 연결).
- **게임 중 횟수:** 줄마다 이번 게임에서 난 횟수와 마지막 시각을 보여주고, 방금 늘어난 줄은 노란색으로 표시합니다. **횟수 0으로** → 같은 기술을 몇 번 → 올라간 줄이 그 기술입니다. 이름을 눌러 직접 이름을 붙일 수 있습니다.
- 분류 제목을 누르면 펼치고 접습니다. 한쪽에만 있는 분류는 처음에 접혀 있습니다.

![분류 목록](docs/images/versions-groups-ko.png)

## Steam 원본 파일을 바꾸지 않습니다

- 게임 실행 파일과 PAK(`re_chunk_000.pak` 등)는 **수정하지 않습니다.**
- **스피커:** PC판 사운드 데이터에는 컨트롤러 스피커로 가는 믹서 음량이 -96dB(무음)로 들어 있습니다. PS5판은 0/-9/-12dB입니다.
  - 설치할 때 **사용자 PC의 게임에서** 해당 사운드 뱅크 15개를 꺼내 음량 값 32곳만 PS5 값으로 고칩니다.
  - 고친 사본은 `natives/stm/sound/wwise` 폴더에 **추가**하고, REFramework 파일 로더가 원본 대신 읽습니다.
  - 원본과 결과는 SHA-256으로 검사하며, 게임 버전이 다르면 설치하지 않습니다.
  - 이 저장소와 배포 파일에는 **게임 데이터가 들어 있지 않습니다.** 위치·해시·음량 값 목록([speaker_bank_patches.json](assets/bin/speaker_bank_patches.json))만 있습니다.
- REFramework 설정 `LooseFileLoader_Enabled`만 켜고, 끄기·제거 시 원래 값으로 되돌립니다.
- 같은 이름의 다른 파일이 이미 있으면 덮어쓰거나 지우지 않습니다.

- **PS5판 햅틱:** PS5판 데이터에서 분석한 **숫자 정보**(어떤 이벤트가 어떤 소리를 몇 dB로 진동에 보내는지)만 [ps5_haptics_spec.json](assets/bin/ps5_haptics_spec.json)에 들어 있습니다.
  - 진동 파형은 설치할 때 **사용자 PC판 게임의 소리**에 그 세기와 PS5 햅틱 필터를 적용해 그 PC 안에서 만듭니다.
  - PS5 파일과 게임 소리는 배포하지 않으며, 사용자에게 PS5판이 필요하지 않습니다. 게임 파일은 바꾸지 않습니다.

원리와 PS5 데이터 분석 결과는 [docs/DUALSENSE-SPEAKER.md](docs/DUALSENSE-SPEAKER.md)와 [docs/PS5-HAPTICS.md](docs/PS5-HAPTICS.md)에 정리했습니다.

## 배포 파일

`Onimusha-Haptics.exe` 하나입니다. .NET 런타임이 들어 있어 따로 설치할 것이 없습니다.

## 테스트·빌드 환경

이 프로젝트는 개발자 본인의 PC 한 대에서 빌드하고 실제 게임으로 테스트했습니다.

| 항목 | 사양 |
| --- | --- |
| 운영체제 | Windows 11 26H2 (빌드 26300.9974) |
| CPU | AMD Ryzen 7 9800X3D |
| 메모리 | 96 GB |
| 그래픽 | NVIDIA GeForce RTX 5090 |
| 컨트롤러 | DualSense Edge (USB 유선 연결) |
| 게임 | Steam판 Onimusha: Way of the Sword + REFramework |

> **안내:** 위 환경에서만 테스트·빌드했으며, 모든 PC 환경에서의 동작을 보장하지 않습니다. 하드웨어 구성, Windows 버전, 드라이버, 게임·REFramework 업데이트, 다른 모드와 함께 쓰는 경우 등에 따라 결과가 다를 수 있습니다.

## 확인된 범위와 한계

- **USB 연결 DualSense Edge**에서 햅틱·트리거·스피커 동작을 확인했습니다.
- Pico 2W/DS5Dongle 무선과 일반 Bluetooth는 같은 동작을 보장하지 않습니다.
- **Steam Input이 켜진 환경**에서도 동작하도록, 출력 프로그램은 Windows 탐색기를 통해 게임 프로세스 밖에서 실행합니다. 게임 프로세스 안에서는 Steam이 실제 컨트롤러를 숨기기 때문입니다.
- PS5판 햅틱은 데이터 분석과 PC 재현입니다. PS5 실기에서 측정한 값이 아니며, PS5 시스템의 진동 세기 설정은 반영하지 않습니다(디지털 최대 = 진동 최대로 가정). 반복 효과는 최대 3초로 줄였습니다.
- 오브젝트 파괴음은 PS5판에서도 스피커 출력 대상이 아닌 것으로 분석했습니다(데이터 기준).
- 실제 칼날 접촉 궤적을 물리적으로 확정한 구현은 아닙니다. 모든 적·애니메이션·게임 업데이트에 대한 완전한 검증도 끝나지 않았습니다.

## 개발·문제 보고

- [빌드·GitHub Actions·릴리스](docs/BUILD.md) · [구조와 검증 범위](docs/ARCHITECTURE.md) · [변경 이력](CHANGELOG.md)
- [문제 보고](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/issues): 버전, 연결 방식(USB 등), 문제가 난 동작, `%LOCALAPPDATA%/OnimushaHaptics/setup.log`의 관련 부분을 적어 주세요. 계정 정보나 게임 파일은 올리지 마세요.

## 라이선스

코드는 [MIT License](LICENSE)를 따릅니다. 원본 프로젝트와 구성요소 출처는 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)에 있습니다.
