# 일반 빌드 타이틀 진입 검증 (#38)

## 재현과 변경

기존 일반 visionOS 측정 프로필 후처리는 `rehab-settings`를 `ReachUnityRootView()`로 바꿨다. 타이틀·게임 장면 구성·게임 창 등록은 `DevelopmentLauncherExport`에서만 추가했고, 관련 C#도 Development Build에 의존했다.

일반 측정 프로필도 기존 타이틀과 동일한 게임 구성을 포함하도록 공통화했다. 원본 측정 장면과 측정 알고리즘은 변경하지 않는다. 기존 Fade/Scroll/Sphere POC 프로필은 대상이 아니다. 바로 게임은 합성 측정 예제 기반 임시 코스로, 안내를 유지한다.

## 재실행

Unity 6000.3.27f1 / macOS에서 `DYNO_TITLE_EXPORT`를 존재하지 않는 출력 경로로 지정하고 다음 배치 메서드를 실행한다.

```text
-batchmode -nographics -buildTarget VisionOS -executeMethod TitleEntryBuildVerification.Run
```

- `BuildOptions.None`으로 원본 측정 장면을 새로 빌드한다.
- 빌드 사본에 필요한 구성/참조가 추가되고 C++ 출력에 게임 컨트롤러가 포함되는지 검사한다.
- 같은 장면에 구성 함수를 두 번 적용해 컨트롤러 중복 생성을 검사한다.
- 후처리를 두 번 재적용해 타이틀 유지 및 창 선언의 누락/중복을 검사한다.
- `DYNO_TITLE_SDK=device`는 기기 SDK 출력을 선택한다. 기본값은 Simulator다.
- 기존 `python3 Tests/check_launcher_cleanup.py`로 개발 내보내기의 실패/복원 경로 8개를 검사한다.

## 이번 검증 상태

- 일반(non-Development) Unity Simulator 출력 및 반복 적용 검사 통과.
- 개발 내보내기 임시 폴더 소유/실패/설정 복원 회귀 8개 통과.
- Xcode 27 / visionOS 27 Simulator Debug·Release 전체 빌드 모두 통과.
- 일반 Debug 앱 설치·실행 후 DYNO 타이틀을 직접 확인. 첫 화면 8초 영상 전체 디코딩 통과.
- Simulator 포인터 클릭이 버튼에 전달되지 않아 측정 왕복·게임 진입의 수동 확인은 미완료. 화면 확인을 전체 조작 검증으로 확대하지 않는다.
- 확인 후 본인 앱·Simulator를 종료했고 다른 검증 기기는 유지했다.
- 실제 Vision Pro 설치·손 추적·시선/핀치 조작은 미검증.

예전 Xcode 출력에 Swift만 덮어써서는 게임 구성을 추가할 수 없다. Unity에서 새로 내보낸 출력으로 설치해야 한다.
