# #47 최초 배치 진단

## #47 수정 및 검증 이력

2026-11-04 #77에서 정지 요구/머리 이동 재시작 조건을 변경했다. [현재 동작](../Docs/FIRST-ENTRY-PLACEMENT.md)과 [최신 검증](COUNTDOWN-LOOK-AROUND.md)을 우선한다. 아래 내용은 #47 당시 기록이다.

초기 배치 결함을 수정했다. 아래 진단 전용/수정 전 재현 기록은 이력이다. [현재 배치 동작](../Docs/FIRST-ENTRY-PLACEMENT.md)을 우선한다.

- Swift 진입은 headValid를 확인하고, Unity는 유효한 pose/부모 공간이 안정된 뒤 코스의 공통 Pose를 확정한다.
- 페이드/카운트다운 중 추적 유실·부모 변경·10cm 넘는 머리 위치 변화는 준비를 정리하고 다시 수행한다.20초 기한과 준비 취소를 처리한다. 거의 수직인 시선에서는 코스를 잘못된 월드0에 생성하지 않고 정면을 기다린다.
- 미니맵은 절벽 완성 후 실제 앞면을 조회하고 코스와 동일한 Pose를 사용한다. 플레이/휴식/재개 중에는 머리를 따라 움직이지 않는다.
- 기존 실패 조건을 수정 후 회귀 검사로 바꿨다. 수정 전 검사 소스는 `.local-work/PlacementCausalityChecks-before-fix.cs`, 기존 결과는 `placement-causality-results.json`에 보존했다.
- 수정 후 `PlacementCausalityChecks.Run` 12조건 exit0, 기존 전체 흐름 검사 exit0. 전체 기록의 미니맵 생성16회 모두 backdropBuilt=true였다. Editor SearchDatabase 예외는 기존과 같이 별도로 남았다.
- 일반 Device export·xros Debug/Release·개발 서명 검증 통과. 수정본은 **DYNO Placement 47 / dev.supervision.placement47 / build20261102.4702**다. 이전 진단 전용47 빌드와 구분한다.
- 수정 앱: `.local-work/placement-fixed-derived/Build/Products/Debug-xros/DYNOPlacement47.app`. 근거: `placement-fixed.log`, `placement-fixed-results.json`, `placement-fixed-full-flow.log`, `placement-fixed-full-trace.jsonl`, `placement-fixed-device-export.log`, `placement-fixed-device-Debug.log`, `placement-fixed-device-Release.log`, `placement-fixed-manifest.json`.
- 실제 기기 설치/착용·Simulator 화면/녹화는 미수행이다. 실기기 증상 해결 완료를 뜻하지 않는다. 현재까지 확인된 소프트웨어 결함과 회귀 조건을 수정했다.


기준 소스: develop `9877e8b`. 사용자 확인: DYNO Summit 36, 일시정지 → 다시하기 후 배치 개선. 실제 착용한 빌드 번호는 미확정. 기존 설치 기록은 20261102.36 이후 같은 bundle에 20261102.42 설치를 보여준다.

## 진단 도구의 목적과 범위

관찰자는 최초 진입과 다시하기의 차이를 기록하며 배치/거리/높이/그립/등반 규칙을 직접 변경하지 않는다. 별도 앱 `DYNO Placement 47` / `dev.supervision.placement47`을 사용한다. 수정 전 진단 빌드는 `20261102.47`, 현재 수정 빌드는 `20261102.4702`다.

`PlacementDiagnosticExport.Run`은 일반 BuildOptions.None에 `DYNO_PLACEMENT_DIAGNOSTICS`만 추가한다. 일반 기기 빌드에는 관찰자와 호출이 포함되지 않는다. Editor는 `DYNO_PLACEMENT_DIAGNOSTICS=1` 환경 변수로 기록을 활성화한다.

## 기록

앱 persistentDataPath의 `PlacementDiagnostics/*.jsonl`에 실행별 UUID 파일을 만든다. 시작/명령/준비/코스 배치 직전·직후/미니맵 배치/상태 전환을 기록한다. 시작과 각 사건 후 20초 동안 최대 10Hz로 관찰하며 한 실행 최대 6000행이다. 사건 즉시, 표본은 최대 1초 간격으로 flush한다. 쓰기 오류 시 기록만 중단한다.

- UTC, Unity 단조 시각, 프레임, 방문 번호, 입력 명령, 단계, 진단 소스 식별자, 플랫폼, 모의 입력 여부.
- Head 장치 유효성, isTracked/pose/trackingState 조회 성공 여부와 값. 조회 불가와 추적 false를 구분한다.
- 카메라의 월드/로컬 pose, 부모 pose, XR Origin pose·현재 원점 모드·CameraYOffset.
- 고정 코스, 이동 scenery, 배경, 미니맵의 pose와 객체 ID·부모 ID.
- 절벽 완성 여부·FrontDepth, 홀드 정렬 완료, 등반 높이/진행률, 머리의 코스 상대 위치, 첫 홀드의 머리 상대 위치.

기록 자체의 조회/파일 쓰기는 실행 시간을 조금 늘릴 수 있다. 진단 앱에서 증상이 재현되지 않는 것만으로 해결됐다고 판단하지 않는다. 기록 시각은 관찰자의 조회 시각이며 센서 자체의 표본 생성 시각이 아니다. 물리적인 머리 움직임과 추적 좌표 보정을 숫자 변화만으로 단정하지 않는다. raw XR pose와 카메라 Transform도 서로 다른 업데이트 시점일 수 있다. 앱 내부 로컬 파일만 생성하며 외부로 전송하지 않는다.

## 실제 착용 재현 절차 — 미수행

1. 편안하게 앉아 정면을 보고 앱을 새로 실행한다. 바로 게임에 진입해 이상한 배치가 나타나는지 확인한다.
2. 자세를 가능한 한 유지하고 5초 뒤 일시정지 → 다시하기. 배치가 개선됐는지 기록한다. 같은 순서로 한 번 더 반복한다.
3. 타이틀로 돌아가 공간에 다시 진입한다. 앱 재실행과 같은 공간의 다시하기를 구분한다.
4. 별도 실행에서 준비 중 아래보기/옆보기 후 정면 복귀를 비교한다. 증상이 나타난 회차와 대략 시각을 남긴다.
5. 처음에는 등반하지 않아 실제 당김으로 인한 scenery 이동을 배치 변화와 구분한다. 이후 정상 등반은 별도로 확인한다.

연결 후 `devicectl device info files`로 appDataContainer의 실제 폴더를 확인하고 `device copy from`으로 JSONL을 가져온다. Unity의 기기 persistentDataPath는 설치 후 확인하며 경로를 추정해서 수집 성공으로 기록하지 않는다. `python3 Tools/analyze_placement_diagnostics.py <trace.jsonl>`은 관찰값을 요약한다.

## 판별 기준

- 배치 당시 추적이 무효/미제공이고 뒤에 pose가 바뀌면 초기 pose 가설의 근거가 된다. 실제 머리 움직임/부모 변경 여부와 함께 비교한다.
- 카메라 로컬 pose가 유지되는데 부모/XR Origin이 바뀌면 원점/offset 변경을 조사한다.
- 동일 방문의 코스와 미니맵 배치 시 head pose가 다르면 별도 표본 차이를 정량화한다.
- 원점과 코스가 그대로인데 첫 시작부터 모형이 불편한 위치라면 고정 배치 수치/가림 문제를 별도로 평가한다.
- 원인 확정은 실기기 증상 재현과 기록 일치, 해당 원인만 수정한 재시험까지 구분한다.

## 수정 전 2026-11-02 자동 검사

기존 `DevelopmentCourseChecks.Run`에 진단 관찰자를 켜고 실행해 exit 0. 정상 등반/초크/장갑/휴식/재개/다시하기/타이틀 정리 검사를 통과했다. JSONL 657행·코스 배치 16회를 확인했다. 모든 기록된 코스 배치 시 head와 course의 위치가 일치했고, 같은 코스 객체는 이후 고정됐다.

모든 미니맵 배치 사건에서 backdropBuilt=false, FrontDepth=0을 읽었다. 완성된 코스의 이후 FrontDepth는 2.097574m였고 미니맵은 재배치되지 않았다. 이는 Editor에서 초기화 순서 결함을 재현한 결과다. 첫 시작·다시하기 모두에 적용되므로 사용자의 최초 진입 한정 증상 원인으로 확정하지 않는다.

Unity SearchDatabase의 기존 인덱싱 예외가 있었으나 제품 검사는 exit 0이었다. 이 검사는 실제 머리 추적이나 실화면 검증이 아니다. Simulator 실행·촬영은 수행하지 않았다. 실기기 연결은 사용할 수 없었다.

일반 Device SDK export와 Xcode xros Debug/Release 빌드 모두 exit 0으로 통과했다. 기록 코드/사건 호출이 생성된 IL2CPP에 포함됨을 확인했다. 별도 진단 앱의 개발 서명과 codesign --verify --deep --strict를 통과했다. 설치·실기기 실행은 미수행이다.

로컬 근거: `.local-work/diagnostic-play.log`, `editor-placement-trace.jsonl`, `editor-placement-summary.json`, `diagnostic-device-export.log`, `diagnostic-device-Debug.log`, `diagnostic-device-Release.log`, `diagnostic-manifest.json`. 설치 대기 앱은 `.local-work/diagnostic-derived/Build/Products/Debug-xros/DYNOPlacement47.app`이다.


## 후속: 코드 분석과 조건별 재현 — 2026-11-02

수정 전 `PlacementCausalityChecks.Run`에서 실제 `DevelopmentCourseController.HandleCommand(1/4/6)`·Prepare·미니맵 코드를 실행하고, 머리 Transform 또는 그 부모 위치만 통제했다. Unity Editor batch 검사 7개 전부 통과, exit 0. 실제 visionOS Simulator/실화면 검사가 아니며 녹화하지 않았다. 기존 SearchDatabase 인덱싱 예외는 별도로 남았다.

| 통제 조건 | 첫 배치 이후 관찰 | 일시정지→다시하기 |
|---|---|---|
| 처음부터 좌표 고정 | 머리/코스 영점 오차0 | 오차0 유지 |
| 배치 후 머리 좌표 Y −0.6m | 코스 영점보다 머리가0.6m 낮음, 미니맵 바닥이 머리보다5cm 위 | 오차0, 미니맵 바닥 머리 아래55cm 복구 |
| 배치 후 머리 좌표 Y +0.6m | 코스 영점보다 머리가0.6m 높음 | 오차0 복구 |
| 배치 후 머리 좌표 Z +0.3m | 기존 코스에30cm 더 가까워짐 | 영점 오차0 복구 |
| 배치 후 카메라 부모 Y −0.6m | 머리 로컬 좌표가 그대로여도 위의 아래쪽 오차 재현 | 오차0 복구 |
| 시작 시 아래보기60도, 정면 복귀 | 코스 영점 오류 없음 | 오차0 유지 |
| 시작 시 아래보기87도, 정면 복귀 | 코스 위치 설정 전체가 생략되어 월드0에 남음. 미니맵은 머리 기준 배치 | 오차0 복구 |

모든 경우 실제 등반 진행은0이었다. 따라서 좌표 기준 오류만으로 시작 높이/벽 거리 체감이 바뀌고 다시하기로 복구되는 경로를 입증했다. 0.6m/0.3m/87도는 결함을 구분하기 위한 주입값이며 사용자 기기에서 측정한 값이 아니다. 실제 기기에서 좌표가 늦게 바뀌었는지, 변경의 출처가 pose·부모 offset·실제 머리 이동 중 무엇인지는 아직 미확정이다.

### 원인 경로를 뒷받침하는 수정 전 소스 (9877e8b)

- `Native/AppUI/DevelopmentTitleView.swift:101`: 새 sensor packet과 immersiveReady만 검사. headValid는 진입 조건에 없다.
- `PlaceholderCourseView.cs:74`: 수평 정면 벡터의 제곱 길이>.01일 때만 위치/회전을 함께 적용한다. 대략84.26도보다 수직에 가까우면 위치 설정도 건너뛴다. 일반적인60도 아래보기는 이 분기를 타지 않았다.
- `MountainMapSceneView.cs:20`: 수평 벡터를 먼저 normalize하고 별도 기준으로 방향을 정하므로 코스와 유효 방향 판정도 다르다.
- 설치된 `com.unity.inputsystem`의 `TrackedPoseDriver.cs:579`: 추적 상태가 유효한 항목만 Transform에 적용. Transform 존재만으로 최신 추적 pose라는 뜻은 아니다.
- 설치된 `com.unity.xr.core-utils`의 `XROrigin.cs:223,363`: Floor 모드는 Camera Offset Y를0으로, Device/Unbounded는 설정값으로 바꾼다. trackingOriginUpdated에서도 갱신한다. 이 이벤트가 실제 게임 시작 뒤 발생했는지는 기록이 필요하다.

이 수정 전 Editor 검사는 Swift 몰입 공간 진입과 실제 XR provider를 실행하지 않는다. 네이티브 진입 조건은 소스 분석으로, 배치/다시하기의 좌표 반응은 실행 검사로 확인했다. 당시 진단 앱의 제품 런타임 소스와 서명된 기기 빌드는 유지하고 Editor 전용 재현 검사를 추가했다. 현재 런타임 수정·빌드 상태는 문서 상단을 따른다.

근거: `.local-work/placement-causality.log`, `.local-work/placement-causality-results.json`.
