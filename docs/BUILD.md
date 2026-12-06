# 소스 빌드와 자동 릴리스

## Windows 로컬 빌드

- .NET 9 SDK x64
- Visual Studio C++ x64 Build Tools와 Windows SDK
- Python 3 (패키지 ZIP 생성은 표준 라이브러리만 사용)
- 최초 NuGet 복원을 위한 인터넷 연결

저장소 루트에서:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1

# 작은 배포본: 실행 PC에 .NET 9 Windows Desktop Runtime x64 필요
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Build.ps1 -Lite
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1 -Lite
```

산출물은 `dist/Onimusha-Haptics.exe` 및 `dist/Onimusha-Haptics-Lite.exe`입니다. 각 파일의 `.sha256`도 생성합니다. `.build`는 빌드/검사 임시 자료이며 Git에 포함하지 않습니다. 첫 빌드는 게임 없이 가능합니다. 실제 자료 추출과 출력은 사용자의 게임·컨트롤러가 필요합니다.

`src/Worker`는 게임 이벤트·햅틱·자료 준비, `src/Manager`는 관리창·설치, `src/Native`는 REFramework의 작은 자동 기동 DLL입니다. `assets`는 설정·Lua·메타데이터·사용자 햅틱 참조·PortAudio 의존성입니다. native PC 미디어·전체 prepared WAV 캐시·개인 테스트 로그는 저장소에 넣지 않습니다.

## GitHub에 올리기

루트의 `README.md`는 GitHub 저장소 첫 화면에 자동으로 표시됩니다. 기능·설치·실행·용량 문서를 바꾸려면 Markdown 파일을 수정하고 커밋하면 됩니다. 별도의 웹페이지 등록은 필요 없습니다.

```powershell
git add .
git commit -m "Describe the change"
git push origin main
```

GitHub 계정의 인증 정보는 저장소에 넣지 않습니다. 토큰 문자열을 소스나 PowerShell 인수에 작성하지 마세요. GitHub 웹 업로드도 가능하지만 소스 빌드와 버전 관리는 Git 사용을 권장합니다.

## 자동 빌드·릴리스

- main push / pull request / 수동 workflow 실행: Windows에서 일반판과 Lite 빌드·격리 검사 후 Actions 아티팩트 업로드.
- `v*` 태그 push: 위 검사를 통과한 일반판/Lite/해시를 GitHub Release에 첨부.
- 릴리스 설명은 `docs/releases/<태그>.md`를 사용하고, 없으면 변경 이력을 기반으로 생성합니다.

```powershell
git tag v3.20.0
git push origin v3.20.0
```

버전 업데이트 시 `Backend.Version`, Manager의 csproj 버전, payload 버전 및 변경 이력을 함께 갱신하세요. 다른 태그를 이미 공개한 커밋에 덮어쓰지 말고 새로운 버전을 사용하세요. Actions 탭에서 빌드 로그와 결과를 확인할 수 있습니다.

자체 검사는 실제 게임·HID를 열지 않습니다. 체크 통과를 실제 인게임·무선·성능 검증 완료로 표시하지 마세요.
