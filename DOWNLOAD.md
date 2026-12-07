# 다운로드·설치 방법

## 1. 무엇을 받나요?

[최신 릴리스](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/releases/latest) 페이지 아래쪽 **Assets**에서 하나만 받으면 됩니다.

| 파일 | 이런 분께 |
| --- | --- |
| **`Onimusha-Haptics.exe`** (권장) | 대부분의 사용자. .NET 설치가 필요 없습니다. |
| `Onimusha-Haptics-Lite.exe` | 이미 [.NET 9 Windows Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/9.0)가 설치된 PC에서 작은 파일을 원할 때 |
| `*.sha256` | 받은 파일이 손상되지 않았는지 확인용 (선택) |

`Source code (zip)`은 개발자용입니다. 일반 사용자는 받을 필요가 없습니다.

## 2. 준비물

- Windows 10/11 x64
- Steam판 **Onimusha: Way of the Sword**
- 게임에 설치된 [REFramework](https://github.com/praydog/REFramework) (게임 폴더에 `dinput8.dll`이 있어야 합니다)
- **USB로 연결한** DualSense 또는 DualSense Edge (권장)
- 처음 설치할 때 인터넷 연결: 게임 자료 추출 도구를 공식 배포처에서 받고 해시를 검사합니다.
- 여유 공간 수 GB: 처음 한 번 게임 자료를 준비하는 데 필요합니다.

## 3. 설치

1. **게임을 종료**합니다. 예전 햅틱 모드 콘솔도 모두 종료합니다.
2. 받은 `Onimusha-Haptics.exe`를 실행합니다.
   - Windows가 "PC 보호" 창을 띄우면 **추가 정보 → 실행**을 누릅니다. 서명되지 않은 개인 프로그램이라 나오는 창입니다.
3. 게임 폴더를 자동으로 찾아 설치를 시작합니다.
   - 찾지 못하면 **게임 폴더 선택**을 눌러 `OnimushaWotS.exe`가 있는 폴더를 고릅니다.
4. 처음에는 게임 자료 확인·추출·변환과 스피커 자료 준비로 몇 분 걸릴 수 있습니다. **완료될 때까지 창을 닫지 마세요.**
5. "설치 완료"가 나오면 관리창을 닫아도 됩니다.

## 4. 사용

- **Steam에서 게임을 실행**하기만 하면 햅틱·트리거·스피커가 자동으로 시작됩니다.
- 스피커 음량이나 사용 여부는 관리창의 **듀얼센스 스피커 출력** 체크와 음량 막대로 바꿉니다.
- 잠시 쓰고 싶지 않으면 게임을 끈 상태에서 **자동 실행 끄기**를 누릅니다. 다시 쓰려면 **자동 실행 켜기**를 누릅니다.

## 5. 업데이트

1. 게임을 종료합니다.
2. 새 버전의 `Onimusha-Haptics.exe`를 받아 실행합니다.
3. 버전이 바뀐 것을 감지해 자동으로 업데이트합니다. 사용자 설정과 원본 백업은 유지됩니다.

## 6. 제거

게임을 종료하고 관리창의 **제거**를 누릅니다.

- 게임에 추가한 스크립트·플러그인·스피커 사운드 파일을 지웁니다.
- REFramework 파일 로더 설정을 원래대로 돌립니다.
- 음원 캐시(`reframework/Onimusha-Haptics-Assets`)와 설정은 다시 설치할 때를 위해 남깁니다. 용량 정리가 필요하면 [STORAGE.md](docs/STORAGE.md)를 보세요.

## 7. 문제 해결

| 증상 | 확인할 것 |
| --- | --- |
| "REFramework가 필요합니다" | 게임 폴더에 REFramework(`dinput8.dll`)를 먼저 설치하세요. |
| "게임을 종료한 뒤…" | 게임과 예전 햅틱 콘솔이 모두 꺼졌는지 확인하세요. |
| 진동은 되는데 트리거·스피커가 안 됨 | 컨트롤러를 **USB로 한 대만** 연결했는지 확인하세요. 관리창에서 **출력 재시작**을 누르거나 게임을 다시 실행하세요. |
| 스피커만 안 들림 | 관리창의 **듀얼센스 스피커 출력**이 체크되어 있는지, 음량이 0이 아닌지 확인하세요. Windows 소리 설정에서 DualSense 스피커 장치가 사용 안 함으로 되어 있지 않은지도 확인하세요. |
| "지원하지 않는 게임 사운드 버전" | 게임이 업데이트되어 사운드 자료가 바뀐 경우입니다. 새 버전이 나올 때까지 스피커 없이 사용하거나 이슈로 알려 주세요. |
| 그 밖의 오류 | `%LOCALAPPDATA%\OnimushaHaptics\setup.log`의 관련 부분을 첨부해 [이슈](https://github.com/shun9092/onimusha_dualsense_haptic_speaker/issues)로 알려 주세요. |
