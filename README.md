# 귀무자 DualSense 햅틱

[![Windows build](https://github.com/shun9092/onimusha_haptic_dualsense/actions/workflows/windows.yml/badge.svg)](https://github.com/shun9092/onimusha_haptic_dualsense/actions/workflows/windows.yml)
[다운로드 / Releases](https://github.com/shun9092/onimusha_haptic_dualsense/releases/latest) · [설치·저장 경로](docs/INSTALL.md) · [용량 줄이기](docs/STORAGE.md) · [소스 빌드](docs/BUILD.md)

**Onimusha: Way of the Sword PC판의 DualSense / DualSense Edge 햅틱을 위한 비공식 모드입니다.**
패링·쳐내기·가드·일격·납도·기염 등의 촉감과 어댑티브 트리거를 연결하고, 게임 실행 시 자동 시작 및 출력 프로그램 중단 복구를 제공합니다.

[AInine9/Onimusha-DualSense](https://github.com/AInine9/Onimusha-DualSense)를 바탕으로 사용자 조정 촉감과 이벤트 판별·방향 추정·자동 실행 기능을 더한 프로젝트입니다. **PS5 공식 햅틱을 그대로 재현하거나 PS5 출력 플러그인을 에뮬레이션하는 프로그램은 아닙니다.**

## 빠른 설치

1. 게임에 호환되는 [REFramework](https://github.com/praydog/REFramework)를 설치합니다.
2. 게임과 기존 햅틱/원본 모드 콘솔을 종료합니다.
3. Releases에서 `Onimusha-Haptics.exe`를 받아 **`OnimushaWotS.exe`와 같은 폴더**에 넣고 실행합니다.
4. 최초 실행 시 게임 자료 확인 → 정상 캐시 재사용 또는 추출·변환 → 원본 백업·설치가 자동으로 진행됩니다.
5. 완료 후에는 **Steam에서 게임만 실행**하면 됩니다. 관리창을 닫아도 햅틱은 유지됩니다.

첫 준비에는 도구 다운로드를 위한 인터넷 연결과 수 GB의 임시 공간이 필요합니다. 게임 실행파일·PAK·전체 음원 캐시·PS5 추출 파일은 이 저장소에 포함하지 않습니다. 필요한 PC 게임 자료는 사용자의 설치본에서 로컬로 준비합니다. `assets/data/user`는 튜닝한 햅틱 참조 파형입니다.

## 일반판과 Lite

| 파일 | 용도 | .NET 별도 설치 |
| --- | --- | --- |
| `Onimusha-Haptics.exe` | 준비 과정이 적은 일반 사용자용, 런타임 포함 | 필요 없음 |
| `Onimusha-Haptics-Lite.exe` | 작은 다운로드·설치 크기를 원하는 사용자용 | **.NET 9 Windows Desktop Runtime x64** 필요 |

Lite도 게임 자료 추출과 자동 실행 기능은 같습니다. 일반 .NET Runtime만 설치한 환경에는 Windows Forms가 없을 수 있으므로 **Windows Desktop Runtime**을 사용하세요. 실행 파일 크기가 작아져도 실제 재생용 음원 캐시 용량은 별개입니다.

## 사용과 상태

관리창에는 상태, 설치/업데이트, 게임 실행, 햅틱 중지/재개, 제거가 있습니다. 출력 장애 시 중지 버튼 자리에 출력 재시작이 표시됩니다.

- 설치·업데이트·제거: 게임을 종료한 상태에서 진행합니다.
- 중지·재개: 게임 중에도 가능합니다. 사용자 중지는 현재 게임 실행 동안 유지됩니다.
- 관리창 종료: 햅틱을 중지하지 않습니다. 게임 종료 시 출력이 정리됩니다.
- 원본 Start-Mod나 다른 테스트 출력을 동시에 실행하지 마세요. 중복 출력이 있으면 자동 출력은 기다립니다.
- 새 버전은 게임 종료 후 실행 파일을 교체하고 실행합니다. 기존 설정과 원본 백업을 유지하며 업데이트합니다.

## 기능과 현재 한계

| 항목 | 동작 |
| --- | --- |
| 패링 | 원본 이벤트·음원 진행을 기준으로 충격/마찰을 연결하고 슬로우에 맞춰 진행 |
| 방향·굴림 | 카메라와 관절/무기 움직임 및 센서 후보를 이용한 방향·회전 질감 추정 |
| 쳐내기·가드·투사체 | 판별된 방어 종류에 따라 충격과 잔향 구성 |
| 일격 | 확인된 공격 결과를 기준으로 충격 재생, 앞선 잔향 교체 |
| 납도 | 검증된 동작·음원 신호에 맞춘 마찰과 끝의 접촉 |
| 기염 | 상태·무기/납도 조건을 반영한 불꽃 촉감 |
| 자동 복구 | 별도 감시/출력 프로세스, 제한된 재시도, 오래된 충격 재생 방지 |

실제 칼날의 연속 접촉 궤적을 물리적으로 확정한 구현은 아닙니다. 모든 적·애니메이션·게임 업데이트에 대한 완전한 검증도 끝난 상태가 아닙니다. 사용자 승인 효과는 유지하며 개선 중입니다.

**USB 연결의 DualSense Edge를 우선 검증했습니다.** Pico 2W/DS5Dongle 무선은 과거 출력 누락이 보고되어 해결 완료로 보지 않습니다. 일반 Bluetooth를 포함한 모든 연결의 동일한 동작을 보장하지 않습니다.

## 저장 위치와 정리

설치본은 `<게임>/reframework/Onimusha-Haptics-Auto`, 신규 캐시는 `<게임>/reframework/Onimusha-Haptics-Assets`입니다. 설치용 임시 자료와 로그는 `%LOCALAPPDATA%/OnimushaHaptics`에 저장합니다.

설치 성공 후 **자체 생성 캐시의 중간 sources/tools와 설치용 packages 복사본을 정리**합니다. 재생용 WAV는 유지합니다. 기존 원본 모드 캐시를 재사용 중이라면 그 폴더는 계속 필요하며 임의로 지우면 안 됩니다. [전체 경로·삭제 영향](docs/INSTALL.md), [측정·절약 방법](docs/STORAGE.md)을 확인하세요.

## 개발·문제 보고

- [빌드·GitHub Actions·릴리스](docs/BUILD.md)
- [구조와 검증 범위](docs/ARCHITECTURE.md)
- [변경 이력](CHANGELOG.md)
- [문제 보고](https://github.com/shun9092/onimusha_haptic_dualsense/issues)

문제 보고에는 버전, USB/Pico 등 연결 방식, 문제가 발생한 동작, `%LOCALAPPDATA%/OnimushaHaptics/setup.log`의 관련 부분을 적어주세요. 계정 정보나 전체 게임 파일은 올리지 마세요.

## 라이선스·기여 원본

코드는 [MIT License](LICENSE)를 따릅니다. 원본 프로젝트와 구성요소 출처는 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)에 있습니다. CAPCOM·Sony의 공식 제품이나 지원을 받는 프로젝트가 아닙니다.
