# 첫 점프·디오라마 진입 안내 검증

2026-11-12, `origin/develop` 88c0883 기준, `fix/#174-tutorial-entry-guidance`.

## 변경

- 첫 점프 긴 홀드를 양손으로 잡으면 `게이지가 가득 차면 아래로 당겨 점프!`를 바로 연다. 이전 안내의 최소 읽기/0.85초 퇴장을 기다리지 않으며 기존 0.14초 열기만 사용한다.
- 디오라마 등장 완료 후 터치하지 않고 5초가 지나면 `디오라마를 터치하세요`가 0.6초 동안 나타난다. 프레임이 느려져도 대기는 실제 경과 시간을 사용한다.
- 전체 표면색 맥동을 외곽선 맥동으로 교체했다. 손 근접이나 스핀이 없는 상태가 1초 유지되면 시작한다. 상호작용이 다시 시작되면 주기는 멈추고 현재 빛이 부드럽게 감소한다. 터치 후 비행 중에도 감소를 이어간다.
- 1.5초 맥동 주기, 0.18초 SmoothDamp, 도움말 지연/표시 속도는 착용 후 조정할 초기 값이다. 1초 무상호작용 조건은 사용자 확정 요구다.

## 확인한 결과

Unity 6000.3.27f1 / macOS Metal / 격리 체크아웃에서 검사했다.

| 검사 | 결과 |
|---|---|
| `DioramaEntryPresentationSetup.Bake` | 통과. FBX 69개 서브메시를 단일 메시로 병합, 10,029 정점. 런타임 외곽선은 해당 메시를 공유하는 두 레이어다. |
| `DioramaEntryChecks.Run` | exit 0, `DIORAMA_ENTRY_ALL_PASS` 확인. |
| 새 안내 조건 | 한 손으로는 점프 안내가 열리지 않고, 양손 접촉 후 완충 전에 이전 안내를 대체하는 것을 확인했다. |
| 무상호작용·스핀·중단 | 최초 1초 무표시, 스핀 중 주기 중지, 상호작용 종료 후 1초 대기, 현재 밝기에서 소등, 터치 후 비행 중 소등을 검사했다. 경과 시간 0도 맥동 상태를 손상시키지 않는다. |
| 디오라마 도움말 | 5초 이전 숨김, 점진적 표시, 완전히 표시된 후 터치 시 숨김을 확인했다. |
| 기존 진입 | 준비 8초 지연, 오래된/미추적 손 거부, 근접 회전, 좌우 터치, 두 리치 모드, 취소·시스템 이탈 정리, 단일 맵·정확한 바위 인계·카메라 고정·첫 홀드 전 타이머 보존 및 기존 연출 끄기 경로 통과. |
| 기기용 Unity 내보내기 | `TitleEntryBuildVerification.Run`, VisionOS Device SDK, 일반 non-Development export exit 0. IL2CPP 변환 및 반복 후처리 검사 통과, `TITLE_ENTRY_ORDINARY_EXPORT_PASSED` 확인. |
| 기기용 Xcode Release | xros 27.0 SDK / generic visionOS / unsigned Release 빌드 exit 0, `BUILD SUCCEEDED` 및 XROS 앱 패키지 확인. 실착용 테스트는 Debug 기준이다. |
| 에셋 무결성 | 새 에셋별 `.meta`와 GUID 유일성, 기존 jump 텍스처 GUID 보존, `git diff --check` 통과. |

Unity 시작 때 기존 `UnityEditor.Search.SearchDatabase` 인덱싱 예외가 기록됐다. 게임 검사 실패나 새 코드/셰이더 컴파일 오류로 집계하지 않았으며 두 검사 프로세스의 최종 exit 0을 별도로 확인했다. 기기 내보내기가 정리한 Editor XR simulation preload 설정은 원래 값으로 복원하고 제품 변경에서 제외했다.

## 재현 및 시각 자료

```sh
DYNO_INTRO_CAPTURE=<absolute-output-directory> <Unity> -batchmode \
  -projectPath '<repository>/DYNO unity' \
  -executeMethod DioramaEntryChecks.Run -logFile <absolute-log>

DYNO_TITLE_EXPORT=<new-absolute-export-directory> DYNO_TITLE_SDK=device \
  <Unity> -batchmode -buildTarget VisionOS -projectPath '<repository>/DYNO unity' \
  -executeMethod TitleEntryBuildVerification.Run -logFile <absolute-log>
```

결과는 실행자가 지정한 로컬 출력 폴더에 보존하며 빌드 산출물·기기 로그·개인 서명 자료는 Git에 포함하지 않는다.
최종 `verified-checks.log`, `device-export.log`, `verified-frames/` 및 `diorama-entry-preview.mp4`를 보존했다. 영상은 실제 Unity Editor Metal 렌더 이미지 300장의 타임스탬프로 구성한 18.2초 미리보기다. 무상호작용 → 맥동 → 근접 스핀/소등 → 재맥동/도움말 → 터치/이동을 담았고 전체 디코딩을 통과했다. 주요 단계 이미지와 두 문구 텍스처를 직접 확인했다.

이 절은 Editor 합성 손 입력과 Unity Device export 검증이다. 후속 Xcode 빌드와 설치는 아래 기록을 따른다. 후속 실기기 착용 피드백은 아래 기록을 따른다. GPU 계측 및 환자 검증은 수행하지 않았다.

## 기기 설치 후속 — 2026-11-12

이번 변경의 기기용 내보내기를 Xcode `DYNO Development` scheme / Debug / xros로 빌드했다. `BUILD SUCCEEDED`, 개발 서명 및 `codesign --verify --deep --strict`를 확인했다.

1세대 Vision Pro의 기존 **DYNO Develop**(`dev.supervision.m2compat.develop`, DEV 아이콘)을 **1.0 (20261112.1)**로 업데이트했다. 설치 CLI의 outcome=success와 기기 앱 목록의 bundleVersion=20261112.1을 각각 확인했다. 직전 버전은20261111.1이었다. `build-result.json`, `install-result.json`, `device-before.json`, `device-after.json`, `xcode-build.log`, `install.log`는 위 로컬 결과 폴더에 보존했다.

설치 후 실기기 착용 테스트에서 이번 안내·맥동 변경이 정상 동작한다는 피드백을 확인했다. 별도의 GPU 성능 계측 결과는 아니다.
