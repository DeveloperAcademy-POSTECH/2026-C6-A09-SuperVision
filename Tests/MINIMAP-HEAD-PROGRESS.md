# 미니맵 머리 방향 표시 검증 (#91)

## 실행 방법

Unity 6000.3.27f1에서 아래 Editor 진입점을 실행한다. 출력 폴더는 호출 환경에서 지정한다.

```sh
DYNO_MINIMAP_SCREENSHOTS=/tmp/dyno-minimap-checks Unity \
  -batchmode -burst-disable-compilation -buildTarget VisionOS \
  -projectPath "DYNO unity" -executeMethod MinimapHeadRenderChecks.Run \
  -logFile /tmp/dyno-minimap-checks.log
```

`MinimapSurfaceBake.Bake()`가 바위 표면 경로 메시·진행 샘플을 갱신한다. 원본 FBX·크기/회전·경로를 바꾼 경우 이 결과도 함께 커밋한다. 생성 메시를 의도치 않게 바꾸지 않았는지 diff를 확인한다.

## 검사 항목

- 바위 표면 513점, 실제 렌더 삼각형의 경로 연결 1,025위치, 표면에서 과도하게 뜨는 면 검사.
- 화살표 정점·면 내부 및 진행 중간 위치의 바위 간격, 정면 기울기30도 상한, 원본 경로 방향과 시작/정상/중복/퇴화 처리.
- 초기 캡처 머리 위치를 향한 생성, 초기 회전 드리프트 없음, 회전/이동한 배치 좌표.
- 크기0.105(기준0.175의0.6배), 초기Y=-0.25m, 우측X=0.29m, 기존 깊이 산출+0.10m.
- 수평 빌보드50%, 머리 체류/이탈 유예/재진입/디졸브/추적 소실/뒤쪽 거절/판정 여유.
- 실제 `MountainMapSceneView`에 합성 머리 포즈를 넣은 0/25/50/75/100% × 좌/정면/우 15개 렌더와 이탈·비활성화 초기화.

성공 표식: `SURFACE_CLEARANCE_PASSED`, `DIORAMA_CHECKS_PASSED`, `HEAD_FOCUS_CHECKS_PASSED`, `MINIMAP_PLACEMENT_CHECKS_PASSED`, `HEAD_RENDER_CHECKS_PASSED`.

## 확인한 범위

2026-11-05 최종 배치 소스에서 위 검사가 통과했다. Unity 새 Device 출력과 Xcode xros Debug/Release·EXP 개발 서명 검사가 통과했고, `DYNO Head 91` / build `20261105.9105` 설치된 버전을 확인했다. 사용자는 실제 기기에서 결과에 만족하고 PR 발행을 요청했다.

Editor 렌더는 합성 포즈이며 실기기 눈 추적 검사가 아니다. 이번 구현은 XR 머리 방향을 사용한다. 최종 기능의 Simulator 시각 검증/성공 영상은 없으며 실제 착용·양안·장시간 편안함을 에이전트가 직접 검증한 것으로 보지 않는다. `figure.climbing`과 디자이너의 특수 글리프 동일성은 미확정이다.

## develop 통합

PR 준비 과정에서 develop `e3a6abb`를 병합하고 사용하지 않는 네이티브 실험 화면·폰트 번들 복사를 정리했다. 통합본의 표면/화살표/머리 상태/배치 및15개 Editor 렌더 검사가 exit0으로 통과했다. 새 Unity Device export·반복 후처리 검사와 Xcode xros Debug/Release 빌드도 모두 통과했다. 추가된 환경/Terrain 셰이더의 첫 컴파일로 내보내기에 시간이 소요됐으며 오류 없이 완료했다. 생성된9106 EXP 앱은 서명 검사까지 수행했고 실기기에 추가 설치하지 않았다. 기존9105 설치/사용자 체감 확인과 통합 후 자동·빌드 확인을 구분한다.
