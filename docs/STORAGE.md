# 설치 용량과 줄이는 방법

3.19 계열의 개발 검증 캐시에서 측정한 논리적 파일 크기입니다. 실제 디스크 할당 크기와 다른 게임 버전의 크기는 다를 수 있습니다.

| 항목 | 측정 크기 | 3.20 변경 |
| --- | ---: | --- |
| 재생용 float32 PCM WAV | 1,905,852,133 bytes | 그대로 유지 |
| 추출·정규화 sources | 215,230,264 bytes | 자체 생성분은 설치 성공 후 정리 |
| 변환·추출 도구 | 19,056,073 bytes | 자체 캐시의 성공한 준비 후 정리 |
| 설치 packages 복사본 | 약 87 MB | 설치 성공 후 정리 |
| .NET 런타임 | 일반판과 워커에 포함 | Lite 빌드는 설치된 Desktop Runtime 재사용 |

따라서 재생 데이터를 바꾸지 않고도 자체 신규 설치 기준으로 약 300 MB 이상의 중간 자료·중복 자료를 줄일 수 있습니다. 기존 원본 모드 캐시는 다른 프로그램이 쓸 수 있어 이 정리 대상에 넣지 않습니다.

## Lite 선택

Lite는 관리창과 워커의 런타임을 내장하지 않습니다. .NET 9 Windows Desktop Runtime x64가 이미 있는 PC에서 가장 작은 배포·설치 크기를 얻습니다. 런타임을 새로 설치해야 한다면 그 런타임 공간까지 함께 계산해야 합니다. 일반판의 무설치 편의성과 교환되는 선택입니다.

## 재생 캐시를 더 줄이려면

재생용 WAV를 ZIP에 넣은 채 재생하거나, 설치할 때마다 일부 효과를 빼는 방식은 현재 적용하지 않습니다. 최초 충돌 때의 읽기/해제 지연과 효과 누락을 피하기 위한 선택입니다.

Windows NTFS 파일 압축은 파일 내용을 바꾸지 않고 공간을 줄일 수 있지만, 드라이브 지원 여부와 읽기 성능을 확인해야 합니다. 이 빌드에서는 자동 적용하지 않습니다. 게임 전체나 시스템 폴더를 압축하는 기능도 제공하지 않습니다. [Microsoft compact 문서](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/compact)를 참고하세요.

WinForms는 일반적인 .NET trimming 지원 대상이 아닙니다. 현재 앱은 reflection/JSON도 사용하므로 임의로 `PublishTrimmed=true`를 강제하지 않습니다. [Microsoft trimming 호환성](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities).
