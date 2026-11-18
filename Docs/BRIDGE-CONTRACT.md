# Unity ↔ Swift 브리지 계약

> 범위: 현재 코드에 구현된 함수는 **Current**, 앞으로 사용할 이름은 **Proposed**로 구분합니다. 제안한 API를 현재 호출 가능한 것처럼 사용하지 마세요.

> **레거시 POC 기록:** 아래 `HandPoseFollower`, `SwiftReachCourse`, `NativeGestureBridge`, `RehabBridgeProbe` 및 Fade/Scroll/Sphere 관련 내용은 제거된 POC의 역사적 계약입니다. 현재 구현의 새 연동 기준으로 사용하지 마세요. 현재 측정 경로는 `ReachUnityPlatformBridge` ↔ `ReachMeasurementPlugin.swift`, 현재 코스 경로는 `DevelopmentCourseController`와 Forest additive 씬입니다.

## 1. 책임과 좌표계

- **Unity (`HandPoseFollower`)**: XR Hands 관절에서 손 좌표와 유효성을 수집합니다. 기본은 오른손 `SingleJoint`/`IndexTip`이며, 선택형 `PalmMidpoint`는 Wrist와 MiddleProximal의 중간점을 사용합니다. 두 관절이 모두 유효하고 입력이 신선할 때만 사용하며, Editor에서는 키보드로 가상 손을 움직입니다.
- **Unity (`SwiftReachCourse`)**: 손 `transform.position`, 목표 홀드 `position`, 반경, 체류 시간, 프레임 시간을 전달합니다.
- **Swift (`GestureReachPlugin.swift`)**: `RC_EvaluateReach`에서 거리와 체류 시간을 평가합니다.
- **Unity**: Swift 결과에 따라 홀드 진행 및 시각적 연출 이벤트를 발생시킵니다.
- **SwiftUI**: 저빈도 코스 명령과 결과 Window를 표시합니다.

현재 손/홀드 좌표는 동일한 **Unity 월드 좌표계**, 길이는 **미터**, 시간은 **초**를 사용합니다. Unity의 좌표계를 Swift의 다른 공간 좌표계로 임의 변환해서는 안 됩니다. 별도 측정 Scene의 저장 좌표는 아래 측정 계약을 사용합니다. 클라이밍 판정에 전달하는 world 좌표와 혼동하지 마세요.

## 2. 현재 C ABI (실제 Swift 파일과 호출 코드 기준)

| 함수/심볼 | 호출 방향 | 기능 | 구현 파일 |
|---|---|---|---|
| `RC_Ping() -> Int32` | Unity → Swift | 네이티브 연결 확인, `12345` 반환 | `GestureReachPlugin.swift` |
| `RC_EvaluateReach(...) -> Int32` | Unity → Swift | 거리·유지시간 판정, `elapsed*` 갱신 | `GestureReachPlugin.swift` |
| `RC_OpenRehabSettings()` | Unity → SwiftUI | `rehab-settings` 열기 요청 | `GestureReachPlugin.swift` |
| `RC_ProbeReset()` | Unity → Swift | 세션 시작 시 POC 명령/결과 일부 초기화 | `RehabBridgeProbePlugin.swift` |
| `RC_ProbePopMode() -> Int32` | Unity ← SwiftUI | 다음 코스 요청을 한 번 소비 | `RehabBridgeProbePlugin.swift` |
| `RC_ProbePopDebugHold() -> Int32` | Unity ← SwiftUI | Simulator 수동 홀드 요청 소비 | `RehabBridgeProbePlugin.swift` |
| `RC_ProbeIsSimulator() -> Int32` | Unity → Swift | 시뮬레이터 여부 확인 | `RehabBridgeProbePlugin.swift` |
| `RC_ProbeCompleteWithSource(Int32, Int32)` | Unity → SwiftUI | 완료 개수 + 디버그 여부 결과 발행 | `RehabBridgeProbePlugin.swift` |
| `RC_ProbeComplete(Int32)` | Unity → SwiftUI | 이전 호출부 호환 심볼 | `RehabBridgeProbePlugin.swift` |

C# 호출은 `NativeGestureBridge.cs` / `RehabBridgeProbe.cs`의 `[DllImport("__Internal")]`, Swift 쪽은 `@_cdecl("RC_...")`를 사용합니다. 문자열 이름과 ABI 파라미터 순서가 반드시 일치해야 합니다.

### RC_EvaluateReach — 입력 및 결과

Swift 구현의 입력 순서:

```text
handX, handY, handZ                Float (m)
targetX, targetY, targetZ          Float (m)
reachRadius                        Float (m)
dwellSeconds                       Float (s)
deltaSeconds                       Float (s)
tracked                            Int32 (0 = 유효하지 않음, 1 = 유효)
elapsedPointer                     Float* (누적 체류 시간, 입력/출력)
return                             Int32
```

| 반환값 | `NativeGestureBridge.ReachState` | 의미 |
|---:|---|---|
| -2 | `Error` | `elapsedPointer` 등 인자가 유효하지 않음 |
| -1 | `NotTracked` | 손 추적 불가, 누적 시간 0으로 초기화 |
| 0 | `Outside` | 범위 바깥, 누적 시간 0으로 초기화 |
| 1 | `Holding` | 범위 안이지만 유지 시간 부족 |
| 2 | `Completed` | 반경 내에서 요구 시간 달성 |

현재 Swift는 `deltaSeconds`를 0~0.05초로 제한하고, `reachRadius ≥ 0`, `dwellSeconds ≥ 0.01초`로 계산합니다. `elapsed`는 홀드가 바뀔 때 Unity에서 초기화합니다. 초기 POC의 예시 설정은 `reachRadius=0.14m`, `dwellSeconds=0.4s`지만 **치료 기준으로 검증된 값이 아닙니다**.

### 코스 및 결과 명령

| 모드 | 현재 Scene |
|---:|---|
| 1 | `Level_Fade` |
| 2 | `Level_Scroll` |
| 3 | `Level_Sphere` |

SwiftUI는 `RC.Probe.pendingMode`에 요청을 기록하고 Unity의 `RehabBridgeProbe`가 약 0.1초 간격으로 `RC_ProbePopMode()`를 호출해 소비합니다. `RC_ProbeCompleteWithSource(count, isDebug)`의 두 번째 파라미터가 `1`이면 `source=simulated`, 그 외에는 `real` 문자열을 저장합니다.

## 3. 현재 UserDefaults 키 — 저빈도 명령 및 UI 상태 전용

| 키 | 작성/읽기 | 의미 |
|---|---|---|
| `RC.Probe.pendingMode` | SwiftUI → Unity | 선택한 코스 한 번 전달 |
| `RC.Probe.lastMode` | SwiftUI | 이전 선택 기록, 같은 코스 재시작 |
| `RC.Probe.debugHold` | SwiftUI → Unity | 수동 홀드 완료 요청 1회 |
| `RC.Probe.resultCount` | Unity → SwiftUI | 완료 개수 |
| `RC.Probe.resultSource` | Unity → SwiftUI | `real` / `simulated` |
| `RC.Probe.resultSequence` | Unity → SwiftUI | 결과 이벤트 구별용 일련번호 |

결과 발행 시 Native Swift가 UserDefaults 갱신 후 `RC.Probe.completed` Notification을 보냅니다. SwiftUI View는 화면 표시 시점과 알림 수신 시점에 결과를 읽되, `resultSequence`를 통해 중복 수신을 줄입니다.

**중요:** `UserDefaults`는 고빈도 손 좌표 전송 채널이 아닙니다. 손 판정은 기존 C ABI의 직접 호출 경로로 처리합니다. SwiftUI 앱 타깃과 UnityFramework 타깃은 별도 모듈이므로, 서로의 Swift 타입을 자동으로 볼 수 있다고 가정하지 않습니다.

## 4. 시뮬레이터 수동 디버그와 실기기

- Xcode SwiftUI 버튼은 `#if DEBUG && targetEnvironment(simulator)`일 때 나타납니다.
- Unity `RehabBridgeProbe`의 디버그 폴링은 `DEVELOPMENT_BUILD`일 때 컴파일되며, 실제 수신은 `RC_ProbeIsSimulator()==1`일 때로 제한됩니다.
- `RC_ProbePopDebugHold` 역시 Swift 컴파일 시 시뮬레이터에서만 명령을 소비합니다.
- 수동 명령은 `SwiftReachCourse.TryDebugCompleteCurrentHold()`로 이동하며 **Swift `RC_EvaluateReach` 계산을 건너뜁니다**.
- `UsedDebugInput=true`인 세션은 완료 이벤트가 발생해도 `source=simulated`로 기록합니다.
- 실기기에서는 손 추적과 Swift 판정을 별도로 검증해야 합니다. `source=real`만으로 임상적 정확성이 보장되지는 않습니다.

## 5. 새 계산 로직 추가 규칙 (미정)

새 Swift 계산 로직은 `Native/SwiftCore/`에 작성합니다. 자동 통합은 이 폴더의 모든 `*.swift`를 **UnityFramework 타깃**에 포함합니다. Unity에서 호출할 필요가 있으면 기존 네이티브 플러그인 파일에 별도의 얇은 C ABI 래퍼를 두거나, SwiftCore에 고유한 `@_cdecl` 진입점(중복 없는 심볼)을 선언하고 `NativeGestureBridge`에 정확히 대응하는 `DllImport`를 추가합니다.

**아직 계약이 확정되지 않은 제안 이름:** `StartCalibration`, `SubmitHandSample`, `CalibrationResult`, `ChooseDifficulty`, `ExerciseCompleted`. 현재 사용 중인 `RC_...` 심볼을 이 이름으로 무작정 바꾸지 마세요.

새 인터페이스 PR에는 다음을 명시합니다: 입력 좌표계/단위, 프레임 주기, 추적 실패 처리, ABI 타입/소유권, 동시 호출 및 스레드, 오류 코드, 모의 데이터 표기, 동일 입력 단위 테스트.


## 6. 측정 1번·2번의 현재 계약

측정 Scene은 Unity에서 손 좌표·기록·고정 기준을 처리하며 SwiftUI는 버튼과 상태를 표시합니다. 관찰점 범위 요약은 C#에서 계산하며 후보 계산용 Swift API는 연결하지 않았습니다.

### 손과 좌표

- 측정 Scene: `ReachPalmSource`가 선택한 손의 `Wrist`, `MiddleProximal` pose를 읽습니다. 두 관절이 유효하지 않거나 입력 갱신이 0.25초 이상 없으면 측정에 사용하지 않습니다.
- 기존 클라이밍: `HandPoseFollower`의 `PalmMidpoint` 모드는 선택 사항입니다. `SingleJoint` 기본 동작을 보존합니다. 위치는 중간점, 회전은 손목 회전이며 손바닥 방향을 추정한 회전이 아닙니다.
- 관절 pose는 Camera Offset 기준에서 Unity world로 변환합니다. Follower는 Camera Offset 바로 아래라는 기존 계층 전제를 유지합니다.
- 측정 기록은 시작 머리 위치·수평 yaw를 고정한 기준, 단위 m, +X 오른쪽/+Y 위/−Z 앞입니다. Unity 기준 local Z를 뒤집으며 역변환으로 world 위치를 복원합니다.
- 시간은 기록 시작 후 초입니다. 누락 구간 전후는 다른 segment이며, 보간하지 않습니다.
- JSON은 `kind=palm-trajectory-preview`, `schemaVersion=5`이고 기존 ReachMeasure 전체 보고서 schema와 별개입니다. 세 동작 수동 모드의 현재 schema 5는 아래 7~9절 계약을 사용합니다(이전 schema 2의 확장). `simulated`와 저장 폴더로 모의/실제 기록을 구분합니다.

### 추가 C ABI — 모두 Current

구현은 `ReachMeasurementPlugin.swift`, C# 호출은 `ReachMeasurementPreview.cs`입니다. `Int32`는 C# `int`에 대응합니다.

| 심볼 | 입력 → 반환 | 기능 |
|---|---|---|
| `RC_MeasurementSetActive` | `Int32 active` → void | 1이면 측정 UI, 그 외 해제; 대기 명령 삭제 |
| `RC_MeasurementPopCommand` | 없음 → `Int32` | 명령 1회 소비, 유효 명령 없으면 0 |
| `RC_MeasurementPublish` | `Int32 state, count, tracked, simulated` → void | 저빈도 측정 상태 전달 |
| `RC_MeasurementPublishMessage` | `const char* text, Int32 right` → void | UTF-8 문구·선택 손 전달; 문자열은 호출 중 복사하고 포인터를 보관하지 않음 |

`state`: 0=시작 전, 1=세션 진행 중(인식·준비 포함), 2=종료/중단. 실제 관찰점 기록 여부는 추가 phase=3으로 판단합니다. 자유 궤적 모드의 기존 state 의미는 유지합니다. `tracked`, `simulated`, `right`는 1/0입니다. `right=1`이면 오른손입니다.

| 명령 | 동작 |
|---:|---|
| 1 / 2 | 왼손 / 오른손 선택 |
| 3 / 4 | 기록 시작 / 종료 |
| 5 / 6 | 기록 초기화 / JSON 저장 |
| 7 | 현재 동작 수동 완료 (Measuring에서만 소비 효과 있음) |

Unity가 약 0.1초 간격으로 명령 소비 후 상태를 게시하고, SwiftUI는 약 0.2초마다 상태를 읽습니다. 단일 대기 명령 슬롯이며 큐가 아닙니다. SwiftUI는 명령 대기 중 중복 조작을 막습니다. 세 동작 시작은 머리 기준을 고정한 뒤 손 인식 2초를 진행합니다. 손 선택은 시작 전/초기화 후에만 가능합니다. 저장은 전체 완료·중단 후 가능하며, 관찰점 0개인 동작도 조작 사실대로 보존합니다. 자유 궤적 모드는 유효한 손으로 시작하고 비어 있지 않은 종료 기록을 저장합니다.

### 측정 UserDefaults 키

| 키 | 의미 |
|---|---|
| `RC.Measurement.active` | 측정 UI 활성 여부 |
| `RC.Measurement.command` | 대기 중인 명령 1개 |
| `RC.Measurement.state` | 0/1/2 측정 상태 |
| `RC.Measurement.count` | 관찰점 수 |
| `RC.Measurement.tracked` | 현재 유효 손 입력 여부 |
| `RC.Measurement.simulated` | 모의 입력 여부 |
| `RC.Measurement.message` | 상태·오류 문구 |
| `RC.Measurement.right` | 선택 손 |

손 좌표는 이 키로 보내지 않습니다. SwiftUI와 UnityFramework가 공유하는 동일 프로세스의 기본 UserDefaults를 사용하며, 새 WindowGroup이나 별도 ARKitSession은 추가하지 않았습니다. 코드·Editor 검사 완료와 Vision Pro 실측 검증 완료는 구분합니다.


## 7. 세 동작 수동 플로우 추가 계약 — Current

- 새 심볼 `RC_MeasurementPublishFlow(Int32 phase, Int32 movement, Int32 remaining, const char* title, const char* guidance) -> void`를 추가했습니다. 문자열은 호출 중 UTF-8로 복사하며 포인터를 보관하지 않습니다.
- UserDefaults 키: `RC.Measurement.phase`, `.movement`, `.remaining`, `.title`, `.guidance`. 모두 `RC.Measurement` 접두사이며 상태 게시 시 Unity가 갱신합니다.
- phase: -1=기존 자유 궤적 모드, 0=Ready, 1=Recognizing, 2=Preparing, 3=Measuring, 4=Completed, 5=Interrupted.
- movement: 0=horizontalSweep, 1=frontalArc, 2=sagittalArc. remaining은 인식/준비의 남은 초를 올림한 값입니다.
- 명령 7은 현재 동작을 수동 완료합니다. 마지막이면 Completed, 그 외 다음 동작 Preparing입니다. 준비 중·전체 종료 후의 명령 7은 무시합니다.
- 인식 2초·준비 3초는 유효한 손/머리 입력일 때만 진행하며, 무효 입력에서 다시 시작합니다. 측정 중 누락은 phase/index를 바꾸지 않고 좌표만 제외합니다.
- schema 5 (이전 schema 2/3/4 확장) / kind `reach-three-movement`: 샘플의 movementIndex/movementId와 segment, 동작별 movements 배열(startedAt/endedAt/sampleCount/manuallyCompleted), 전체 completed와 flowState를 저장합니다.
- `completed=true`는 자동 또는 수동으로 세 동작을 마쳤다는 뜻입니다. 전체 공간 도달·정확도·환경 안전이나 모든 동작이 자동 판정으로 끝났다는 뜻은 아닙니다. 연속 왕복 자동 완료는 9절 계약을 사용하며, 공간 검사·홀드 후보 계산·추정 영역·홀드 배치는 미구현입니다.


## 8. 휴식·재개와 품질 계약 — Current

- 명령 **8=PauseMeasurement, 9=ResumeMeasurement**. toggle 명령이 아니므로 같은 명령이 중복되어도 휴식과 재개가 뒤집히지 않습니다. 세 동작 Measuring에서만 유효합니다.
- phase는 계속 3(Measuring)이며 `paused=true`일 때 좌표/품질 관측을 중단합니다. state는 세션 진행 중인 1을 유지합니다. 명령 7(수동 완료)은 휴식 중 무시합니다. 전체 종료는 가능합니다.
- 새 심볼 `RC_MeasurementPublishQuality(Int32 paused, Int32 gaps, Float missingSeconds, Float restSeconds) -> void`. C# int/int/float/float에 대응합니다. 현재 동작의 저빈도 요약만 게시합니다.
- 추가 키: `RC.Measurement.paused`(bool), `.gapCount`(int), `.missingSeconds`(double), `.restSeconds`(double). 원래와 같이 모든 키에 `RC.Measurement` 접두사를 붙입니다.
- 세 동작 보고서는 **schemaVersion=5** (기존 schema 3 품질 기록 확장)입니다. `trackingGaps`는 동작·첫/마지막 무효 관측 시각·지속 시간·원인 목록·닫힌 이유, `userRests`는 동작·조작 시각의 휴식 구간을 저장합니다. movements에 trackingGapCount/missingTrackingSeconds/userRestSeconds를 추가합니다.
- gap은 첫~마지막 무효 앱 관측 범위입니다. 복구/휴식/종료 시각까지 추정 연장하지 않습니다. 1회 무효 관측의 duration=0도 유효한 기록입니다. 인식/준비/사용자 휴식은 제외합니다.
- 원인은 입력으로 확인한 상태만 사용합니다. 합쳐진 bool로는 손/손목/가운데손가락 관절 중 무엇이 실패했는지 알 수 없어 handOrRequiredJointUnavailable로 남깁니다. 모의 입력은 simulatedUnavailable로 표시합니다. 조명/가림/신체 상태 등 물리적 원인은 추정하지 않습니다.
- 자유 궤적 모드는 휴식 UI 대상이 아니며 새 저장분은 schema 5입니다. 기존 전체 측정 보고서와 schema 5의 호환을 가정하지 마세요.


## 9. 왕복 자동 완료 — Current

새 C ABI·UserDefaults 명령은 없습니다. Unity가 기존 유효 입력/궤적 기록 경로에서 직접 감지하고 기존 PublishFlow/PublishMessage로 단계와 안내를 보냅니다. 명령 7은 계속 수동 완료이며 휴식 중 무효입니다. 자동 모드를 끄면 안내 문구도 수동 모드로 표시합니다.

- schemaVersion=5, kind=reach-three-movement.
- movements.completionReason: automaticRoundTrip / manual / interrupted.
- movements.manuallyCompleted는 manual일 때만 true, automaticallyCompleted는 automaticRoundTrip일 때만 true입니다. interrupted는 둘 다 false입니다.
- 보고서의 automaticCompletionEnabled와 roundTripPolicy는 활성 설정과 원본 수치/강화된 초기화 정책을 기록합니다. 자유 궤적 schema 5는 자동 완료를 사용하지 않습니다.
- 동작 전환 전에 마지막 유효 관측을 이전 동작에 포함합니다. Completed는 마지막 동작 종료 상태이며 센서 정확도·ROM·환경 안전 검증을 의미하지 않습니다.
- 원본과 달리 중단 후 출발점/최대 거리/시작 시각까지 초기화합니다. 새로운 연속 왕복 없이 중단 전 이동과 복구 후 복귀를 합쳐 완료할 수 없습니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.


## 10. 관찰 범위 요약의 C# 입력 계약

`BuildMeasurementData()` → `Report`가 내부 전달과 SaveJson의 단일 출발점입니다. 네이티브 함수/명령 번호/UserDefaults 키는 추가하지 않았습니다. `rangeSummary`는 `ReachObservedRange`의 전체 및 모든 동작 요약이며, `coordinateReference`·`sampleTimeReference`·`palmMethod`·실제 samples/segment·품질 기록을 함께 보존합니다. `environmentCheck.status=notPerformed`, `obstacleClearanceVerified=false`입니다. 자료 부족이면 hasBounds=false/axes=[]입니다. JSON은 schemaVersion=5, inputContractVersion=1이며 이전 JSON importer는 없습니다. 자세한 상태와 해석 제한은 [입력 계약](OBSERVED-REACH-RANGE-KO.md)을 따릅니다.

## 개발용 공통 타이틀

전용 개발 출력의 Info.plist `DevelopmentLauncher=true`일 때만 타이틀과 아래 브리지를 활성화한다.
기존 측정·클라이밍 브리지와 저장 키를 재사용하지 않는다. 측정 결과 전달·개인화 API가 아니다.

| C ABI | 전달 내용 |
|---|---|
| `RC_DevelopmentPopCommand() -> Int32` | 명령 1: 합성 입력으로 시작, 2: 타이틀 복귀/취소, 16: 네이티브 복구 정리(퇴장 연출 없이 즉시 타이틀). 한 번 읽고 소비. |
| `RC_DevelopmentPublish(Int32 phase, Int32 countdown)` | 상태 0: 타이틀, 1: 준비, 2: 카운트다운, 3: 시작, 4: 오류, 5: 디졸브. |

SwiftUI와 Unity의 저빈도 상태는 `DYNO.Development.command/phase/countdown` UserDefaults 키로 전달한다. `updatedAt`은 상태가 실제 갱신된 시각이며 UI는 오래된 상태를 게임 실행 중으로 표시하지 않는다.
환자 데이터·좌표·관절 프레임은 이 경로로 전달하지 않는다. `DevelopmentCourseController`는
합성 결과 형식 검사 후 표현 준비를 요청하고, 준비가 끝난 뒤 카운트다운한다.
시작 전 취소와 중복 시작을 처리하며, 공유 UI에 자동 완료·녹화 전용 입력은 없다.

게임 진입은 기존 공간을 닫고 full 설정으로 다시 연 뒤, 그 이후 수신된 새 immersiveReady 프레임을 기다린다(최대 8초). 게임 장면은 검은 배경에서 약 0.8초 페이드인한 다음 카운트다운한다. 현실 패스스루 자체의 전환은 시스템에 맡긴다. 몰입 공간 종료 시 Unity 진행도 타이틀로 초기화하며, 재진입 명령은 이전 코스를 정리하고 새로 시작한다.

## 개발용 게임 시작 흐름

개발용 출력에서만 타이머(`development-pause`)·메뉴·자막 SwiftUI 창을 등록합니다. 일시정지 버튼은 UserDefaults `DYNO.Development.command`에 정수 4를 남기고 Unity가 소비합니다. 계속하기는 3, 타이틀은 2입니다. 창의 유지/닫기 및 결과 전환은 아래 #22 계약을 따릅니다. 이 경로로 손 좌표를 전달하지 않으며 일반 팀 빌드에 개발용 창을 등록하지 않습니다.

## 개발용 수직 등반 연결 (#23)

전용 DevelopmentLauncher에서만 `RC_DevelopmentGripMode() -> Int32`를 추가합니다. 앱의 개발용 선택값 `DYNO.Development.gripMode`(0 터치 자동 잡기, 1 주먹 잡기)를 코스 시작 때 읽습니다. PR #24 연결 후 phase는 아래 #22 계약을 따릅니다. 완등은 7=종료 표시 → 8=결과로 전달하며 기존 #23의 7=완료 전용 상태는 사용하지 않습니다.

개발용 새 코스에서는 `SwiftReachCourse`/`RC_EvaluateReach` 대신 별도 `IClimbGripProvider`와 `VerticalClimbMotor`를 사용합니다. 기존 팀 장면의 판정은 변경하지 않습니다. 이 문서 앞부분의 기존 코스 설명은 이 새 개발 경로에 적용하지 않습니다.

실시간 게임 입력은 기존 Unity XR Hands subsystem을 읽습니다. 게임 시작 시 기존 `ReachUnityTransport.configure`로 추적을 활성화하고 타이틀 명령 2에서 비활성화합니다. 새 ARKit 세션은 생성하지 않습니다. 손목 이동과 중지 접점은 XR tracking space → Unity world → 고정 game frame으로 변환하며 미터·원본 표본 시간을 사용합니다. 증폭은 적용하지 않습니다. 벽·홀드만 상승량 반대 방향으로 이동합니다.

측정의 workspace 파일을 개인화에 사용하지 않으며 현재 합성 데이터는 시작 형식 확인용입니다. 구체 설정과 교체 경계는 [개발용 등반 연결](EXPERIMENTAL-CLIMB-KO.md)을 참고합니다.

## 11. #22 개발 진입점 게임 UI

#25 환경 표시 추가: SwiftUI가 `DYNO.Development.cliffOpacity`(0–1, 기본 0)를 저장하고 Unity의 `RC_DevelopmentCliffOpacity() -> Float`가 읽는다. 메뉴에서 바꾸면 정지 중에도 약 0.25초로 보간하며 같은 코스의 일시정지/재개에서는 유지한다. #113부터 새 게임/재시작 명령1·6·9·10을 소비할 때0으로 초기화해 항상 투명하게 시작하며, 저장값이 없을 때도0을 반환한다. 0은 면 숨김+얇은 윤곽선, 0.5는 반투명+윤곽선, 1은 전체 면이다. 홀드 입력·판정·시간 상태를 변경하지 않는다. 상세: [절벽 설정](PROCEDURAL-CLIFF-KO.md).

`DevelopmentLauncher=true`인 출력만 사용한다. 기존 명령 1=시작, 2=타이틀, 3=재개, 4=휴식과 Phase 0–6은 보존한다. 추가 명령 5=그만하기, 6=같은 합성 코스 재시작(휴식/결과에서만), 7=모의 완등, 8=모의 시간 종료다. UI의 모의 버튼은 개발 진입점 Simulator에서만 표시한다. 실제 홀드 판정/측정 데이터 경로는 변경하지 않는다.

추가 Phase 7=종료 표시(1.2초), 8=결과, 9=시작 표시(0.6초). Unity가 플레이 중에만 180초를 감소시키며 휴식/준비 시간은 제외한다. 종료 이유 1=그만하기, 2=시간 종료, 3=완등. 같은 프레임의 완등/0초는 완등 우선이며 종료 후 중복 요청은 무시한다.

| C ABI | 타입/단위 | 설명 |
|---|---|---|
| `RC_DevelopmentPublishSession` | Float remaining(초), Int32 reason/completed/total/simulated | Unity의 읽기 전용 UI 스냅샷. 기존 phase/countdown 게시와 함께 사용 |
| `RC_DevelopmentVolume` | Int32 channel → Float 0…1 | 0=배경음, 1=효과음. UserDefaults의 musicVolume/effectsVolume 설정을 읽음 |

UserDefaults 접두사는 `DYNO.Development.`. 추가 키는 `remaining`, `reason`, `completed`, `total`, `simulatedEnd`, `musicVolume`, `effectsVolume`이다. 손 좌표는 이 경로로 보내지 않는다. 새 상태는 기존 명령을 소비한 뒤 등반 모터 처리 뒤 Unity LateUpdate에서 게시한다. `development-pause`는 폭188의 타이머·일시정지 버튼 창이다. `development-game-menu`는 520×600 고정 크기의 중앙 휴식/결과 창으로 패널 바로 아래 손잡이를 표시한다. `development-cue`는 손잡이 없는 시작/종료 자막이며 입력을 받지 않는다. 세 창은 개발 Export가 등록한다. 자막 창을 먼저 연결한 뒤 타이머·일시정지 버튼 패널은 기존 자막 오른쪽 기준을 유지하되, 배치 계산에만428×240pt 여유를 요청해 이전188×240pt보다 조금 더 오른쪽에 놓는다. 실제 패널 폭188·contentSize와 시스템 이동 손잡이 정렬은 유지한다. 자막 참조가 없으면 시스템 기본 배치를 사용한다. 버튼을 눌러 여는 일시정지 메뉴 창은 기존 시스템 기본 배치를 유지한다. 정확한 물리적 간격과 최종 위치는 OS/사용자 이동에 따른다. 게임 방문 동안 창 세션을 유지한다(재시작의 Preparing/Dissolving 포함). 메뉴는 디졸브로 숨기고 입력과 시스템 손잡이를 비활성화하며 타이틀/오류에서만 전체 창을 닫는다. `menuPresent`는 숨김 여부가 아닌 메뉴 창의 실제 생명주기 표기이며 사용자가 메뉴를 닫으면 타이머 버튼으로 다시 열 수 있다. 창이 사라지는 이벤트만으로 자동 재개하지 않는다.

결과는 실제 제공되는 시간/홀드 수만 표시하며 항상 합성 측정 코스임을 표기한다. 모의 종료는 별도 표기한다. 재시작은 측정 원본을 수정하지 않고 동일 합성 입력에서 임시 코스를 재구성한다. 장기 진행 저장은 추가하지 않았다. 배경음은 Controller의 선택형 AudioClip 연결 지점만 제공하며 기본 Export에는 음원이 없다. 효과음은 기존 코스 하위 AudioSource의 volume을 조절한다.

### #23 등반 어댑터와 #22 UI 연결

32개 시드 코스의 `VerticalClimbMotor.Completed`를 종료 이유 3으로 연결합니다. 시간 종료·그만하기·사용자 일시정지는 같은 코스의 이동과 잡기를 멈춥니다. 추적 유실은 자동 휴식 조건이 아니며 유효하지 않은 손 입력만 상승 계산에서 제외합니다. 재시작은 같은 시드를 사용하되 코어·높이·사용 홀드·타이머·모의 입력 상태를 새로 만듭니다. 손 교대는 강제하지 않습니다.

기존 ABI의 `completed` 필드는 이 코스에서 실제 상승에 기여한 고유 홀드 수(`UsedHoldCount`)입니다. UI는 ‘당긴 홀드’로 표시하며, 머무르기 판정 완료 수나 모든 홀드 사용 의무를 뜻하지 않습니다. 모의 손 입력이 한 번이라도 사용됐으면 종료 방식과 관계없이 `simulatedEnd`로 표시합니다.

결과의 타이틀 버튼은 아래 UUID 정리 응답 계약을 사용합니다. #23은 `HoldCourse` 대신 `ClimbRun`이 붙은 content GameObject의 실제 파괴를 기다립니다. 개발 타이틀에서 측정/게임 공간을 바꾸기 전 사용하는 기존 `prepareDevelopmentReturnToTitle`은 명령 2와 phase 0의 1초 대기 경로로 남아 있으며 결과 버튼에서는 호출하지 않습니다. 케빈의 측정 원본과 헨젤의 홀드 구현은 변경하지 않습니다.


### 결과 → 타이틀 정리 확인

결과 창은 `DevelopmentTitleReturn`에서 `DYNO.Development.titleReturnRequest`에 새 UUID 문자열 하나를 게시한다. `RC_DevelopmentPopCommand()`는 새 UUID를 한 번만 소비·보관하고 명령 2를 반환한다. 새 UUID 요청과 기존 명령 2 모두 UnityFramework의 `ReachUnityTransport.configure(right: true, running: false)`를 호출한 뒤 Unity에 명령 2를 전달한다. 결과 경로는 기존 AppUI helper의 phase 대기를 재사용하지 않지만 같은 transport 중지 처리를 보존한다. Unity `RequestReturnToTitle`은 준비 작업·코스·음악·표현을 정리하고, 지연된 `Destroy` 대상의 제거를 확인한 후속 Update에서 **`RC_DevelopmentAcknowledgeTitleReturn(void) → void`**를 호출한다. 플러그인은 소비했던 UUID를 `DYNO.Development.titleReturnAcknowledged`에 게시한다. 현재 요청 키를 다시 읽어 응답 ID로 사용하지 않는다. 정리 응답이 대기 중이면 다음 명령을 소비하지 않는다.

앱은 요청 UUID와 응답 UUID가 일치할 때만 세 게임 창을 닫고 몰입 공간을 종료한 뒤 타이틀을 연다. 저장된 phase=0이나 이전 요청의 응답은 완료 근거가 아니다. 요청 중 결과 버튼의 중복 입력을 막으며, 5초 동안 응답이 없으면 공간·결과 창을 유지하고 안내와 타이틀 재시도를 제공한다. 재시도는 새 UUID를 사용하므로 이전 요청의 늦은 응답으로 닫히지 않는다. 소비된 정리 요청 이후 phase=0의 창 닫기는 앱이 소유하며, 다음 게임이 시작되면 기존 Unity 창 정책으로 돌아간다.

새 AppUI 파일은 앱 타깃, `Native/SwiftCore/DevelopmentTitleMailbox.swift`는 UnityFramework 타깃에 기존 자동 등록기로 포함된다. 새 C ABI와 C# 변경이 있으므로 기존 Export의 UI 파일만 복사하지 말고 Unity 새 Export와 Debug/Release 빌드로 확인한다. 이 계약은 결과 창 복귀 경로의 변경이며 측정 화면의 공간 전환 계약은 변경하지 않는다.

## 개발용 산 미니맵 (#29)

산/경로 도형과 인정된 등반 진행은 Unity 내부에서 직접 표시합니다. 창 안 모형에서 공간형 모형으로 전환하며 미니맵 전용 `RC_MinimapGeometry` / `RC_MinimapProgress`와 Swift 저장/표시 코드를 제거했습니다. 기존 측정·홀드·일시정지 통신은 변경하지 않습니다. [미니맵 구조](MOUNTAIN-MINIMAP-KO.md)를 참고하세요.


### 실기기 평면 snapshot 수명 (#42)

`RC_ReachCopyPlaneExtent(void *provider, uint64_t idLow, uint64_t idHigh, float *matrix16, float *width, float *depth) → int`는 Unity가 소유한 실행 중인 plane provider에서 ARC가 유지하는 anchor collection을 복사하고 Unity TrackableId와 같은 UUID의 평면을 찾습니다. `plane.nativePtr`는 콜백 밖에서 재사용하지 않습니다. 별도 ARKit 세션이나 업데이트 핸들러를 만들지 않습니다.

반환 1이면 matrix16은 **ARKit originFromAnchor × anchorFromExtent**의 column-major 4×4 행렬이며 폭/깊이는 미터입니다. C#은 tracking space를 적용하고 기존 handedness 변환/JSON 계약을 유지합니다. 반환 0(중단 provider, 없는 ID, 유효하지 않은 크기/행렬, 미지원 OS)이면 해당 평면은 제외하며 임의 평면으로 대체하지 않습니다. 이전 `RC_ReachPlaneExtent`와 입력/행렬 의미가 달라 호출부와 네이티브 파일을 함께 새로 빌드해야 합니다.

타이틀·카운트다운·타이머·게임 메뉴의 첫 창은 프로세스당 한 번 `DevelopmentLaunchRecovery`를 실행합니다. 이전 실행의 게임 상태/명령/복귀 요청만 지우고, 복원된 게임 창에서는 타이틀을 열어 복구합니다. 현재 프로세스에서 새 게임 창이 열릴 때는 다시 초기화하지 않습니다. 설정과 저장된 측정 결과는 보존합니다.

## 12. 가동범위 경계 기반 증폭 (#44) — Current

구현: `Native/SwiftCore/ReachAmplification/` (UnityFramework). 상세: [REACH-AMPLIFICATION-KO.md](REACH-AMPLIFICATION-KO.md).
C# 호출부: `DYNO unity/Assets/Scripts/ReachAmplification/ReachAmplificationLink.cs` (환측 장갑 표시 + 증폭된 접촉점으로 잡기, 손목·상승량은 실제 손). `RC_ReachAmpLoadWorkspaceJSON`, `RC_ReachAmpEndReach`, `RC_ReachAmpBoundaryRayDistance`는 아직 호출하지 않아요.

| 함수/심볼 | 호출 방향 | 기능 |
|---|---|---|
| `RC_ReachAmpLoadLatest(int hand) -> int` | Unity → Swift | 저장된 최신 완료 측정의 `boundaryModel` 설치 (−1 환측, 0 왼쪽, 1 오른쪽) |
| `RC_ReachAmpModelHand() -> int` | Unity → Swift | 설치된 경계의 팔 (0 왼쪽, 1 오른쪽, −1 없음) |
| `RC_ReachAmpLoadWorkspaceJSON(const char*, int hand) -> int` | Unity → Swift | `workspace.json` 텍스트에서 설치 (개발 fixture) |
| `RC_ReachAmpConfigure(float, float, float, float)` | Unity → Swift | maxGain, onsetFraction, marginBase, marginExtra |
| `RC_ReachAmpSetHolds(const float*, const float*, int) -> int` | Unity → Swift | 홀드 중심 xyz×n, 반경 n (뻗는 중엔 무시) |
| `RC_ReachAmpUpdate(float, float, float, double, int, float*) -> int` | Unity → Swift | 매 프레임 환측 손바닥 → 오프셋 xyz(가상 − 필터 거친 손바닥, 측정 좌표 벡터) + G. 추적 안 되면 오프셋 0 |
| `RC_ReachAmpSetHolding(int)` | Unity → Swift | 1 잡음(오프셋 고정), 0 놓음(서서히 복귀) |
| `RC_ReachAmpEndReach()` / `RC_ReachAmpReset()` | Unity → Swift | 잡지 않고 뻗기 종료 / 오프셋 즉시 제거 |
| `RC_ReachAmpBoundaryRayDistance(...) -> int` | Unity → Swift | 홀드 배치·디버그용 경계 거리 |
| `RC_ReachAmpShowsDebug() -> int` | Unity → Swift | 1: Xcode Debug 설정 빌드(화면 디버그 표시: 장갑 위 문구·흰 점·HOLD TEST·홀드 위 문구), 0: Release 설정(표시 안 함). 증폭과는 무관 |

**#197 개발 타이틀 증폭 끄기:** `RC_ReachAmpDevelopmentDisabled() -> Int32`는 `DYNO_DEVELOPMENT_LAUNCHER` 조건에서만 `DYNO.Development.disableAmplification`(bool, 기본false)을 읽어1/0을 반환한다. Release에서는 저장값과 무관하게0이다. `ReachAmplificationLink.Initialize`에서 한 코스의 선택을 고정하고, 끈 상태에서는 양손 표시/접촉 오프셋을0으로 유지하며 증폭 문구·실제 손바닥 점을 생성하지 않는다. 개인화 일시정지 설정이 이를 다시 켜지 못한다. 재시작은 새 link에서 같은 저장값을 읽고, 타이틀에서 다시 켜면 다음 게임부터 기존 증폭을 허용한다. 새 좌표 전달 채널이나 고빈도 UserDefaults 읽기는 추가하지 않는다. Editor 검증은 `DYNO_DISABLE_AMPLIFICATION=1`을 대응 입력으로 사용하며 네이티브 호출·실손 검증과 구분한다.

- 좌표: 측정 좌표계 (미터, 원점 = 측정 시작 머리, +x 오른쪽, +y 위, −z 앞). C#이 게임 시작 머리 기준으로 변환해요.
- 스레드: 내부 `NSLock`. 고빈도 손 좌표는 이 C ABI로만 전달하고 UserDefaults는 쓰지 않아요.
- 데이터: `workspace.json`의 `arms[].boundaryModel` (선택 필드). 이 필드가 없는 이전 파일은 그대로 읽혀요.

## #18 개인화 실험 (별도 Export 플래그)

`PersonalizedCourseExperiment=true`일 때만 개인화 생성 코스·증폭 비교 UI를 사용한다. 단위 m, 기존 측정 -Z 앞/게임 +Z 앞 변환을 유지한다. 유효한 시작 head/yaw를 한 번 캡처해 저장 측정 기준을 다시 맞추며, 과거 AR world나 몸통 자세의 자동 등록 검증을 뜻하지 않는다.

| C ABI | 계약 |
|---|---|
| `RC_PersonalizedReadWorkspace(uint8_t* buffer, int32 capacity) -> int32` | 최신 비합성 current revision JSON을 한 번 복사. UTF-8 바이트 수 반환, 실패/용량 부족 0. capacity에는 종료 NUL 포함. caller 소유 버퍼를 보관하지 않는다. 완료·양손·영역 검사는 Unity reader/planner가 수행한다. |
| `RC_PersonalizedSetting(int32 setting) -> float` | 0 실험 flag, 1 증폭 요청 on/off, 2 고정 눈 아래0.4m(옛 chestDrop 무시), 3 실험 앱의 명시적 더미 선택, 4 과거 길이 슬롯(항상1, 현재 Unity는 사용하지 않음), 5 더미0넓음/1좁음/2비대칭/3자료부족, 6 과거 seed 슬롯(항상0, 예약). Unity에서 새 게임마다 긴 코스와 랜덤 seed를 캡처한다. 일반 앱의 더미 선택은0. |
| `RC_PersonalizedInstallAmplification(const char* json) -> int32` | 코스가 선택한 동일 JSON의 환측 모델만 설치. 모델 frameID가 envelope frame.id와 다르면 기존 모델을 제거하고0. 성공1. 기존 amplifier lock을 사용한다. |
| `RC_PersonalizedStatus(const char* text)` | UTF-8 안내를 복사해 `DYNO.Personalized.status`에 게시. 값이 바뀔 때만 호출. |

phase10은 과거 기준선 준비의 예약 번호다. command9/10은 #104의 왼손/오른손 실측 게임 시작이며, command11은 #100의 동일 코스 재개 준비로 사용한다(아래 계약). 수동 높이 준비 없이 시작 좌표/방향 준비는 유지한다. `DYNO.Personalized.amplification`, `.syntheticExample`, `.fixture`는 저빈도 설정이며 손 좌표를 전달하지 않는다. `.chestDrop`, `.difficulty`, `.seed`는 과거 저장값으로 더 이상 읽지 않는다. 짧은 코스·마커·고정 seed는 Unity의 `GeneratedCourseDevelopment` 코드 설정으로만 제어한다. 증폭 사용 여부는 모델 가용성과 분리한다. 플레이 중 설정 변경은 적용하지 않고 일시정지 중 또는 재개 직전에 적용하며 기존 그립/증폭 이력을 정리한다.

### 생성 코스 증폭 경로 검사

`RC_PersonalizedValidateGenerated(const char* workspace, const char* request, int32 enabled, float* correction) -> int32`는 live amplifier와 분리된 production 계산 재생이다. request는 frameID와 steps(hold/body/hand/target/pull/targets)를 갖고 좌표는 동일 measurement frame의 m다. caller 소유 float[5] 출력은 `[hold, absoluteMotorCap, maximumGain, amplifiedStepCount, completedStepCount]`. 반환1=지원됨, 2=고정 당김 cap 교정 후 같은 좌표의 경로를 재계산, 0=자료/좌표/지원 경로 실패다. 포인터를 보관하지 않는다. OFF/ON 및 기본/대안 경로 모두 검사하고 실패를 더미·영역 확장으로 대체하지 않는다. 손바닥 기반 경계와 손가락 접점의 근사·표본 해상도 한계는 [통합 문서](GENERATED-COURSE-INTEGRATION.md)를 따른다.

## 메뉴 손 표시 (#96)

기존 `DYNO.Development.phase`의 6(Paused), 8(Results)을 같은 기준으로 사용한다. Unity는 해당 상태에서 게임 장갑 표시만 억제하고 추적/매핑 및 씬 샘플 손 숨김을 유지한다. 앱 CompositorSpace는 측정 중에는 기존 상지 표시 설정을 사용하고, 게임 메뉴에서는 `.visible`, 그 외 게임 상태에서는 기존 `.hidden`을 요청한다. 새 C ABI나 별도 메뉴 생명주기 플래그는 추가하지 않는다. 창 인스턴스의 존재/비존재와 메뉴 상태를 혼동하지 않는다.

재개 시 현재 유효한 pose가 있는 손만 장갑을 표시한다. 휴식 중 움직임의 등반 반영을 막는 기존 Suspend/재획득 계약은 유지한다. `upperLimbVisibility`는 시스템 표시 선호 요청이며 실제 반영 시점·양안 합성은 실기기로 확인한다.

## 첫 코스 배치의 머리 pose 준비 (#47 후속)

센서 패킷의 `headValid`와 수신 시각은 기존 계약을 유지한다. Swift 타이틀의 coarse 준비 확인 뒤 Unity가 별도로 현재 방문/원점의 새 HMD 위치·회전과 Camera Transform의 일치를 확인해 코스 공통 Pose를 확정한다. 새 C ABI·UserDefaults 고빈도 좌표 채널은 추가하지 않는다. 측정 저장 좌표계·증폭 계산은 변경하지 않는다.

Scene의 Head pose는 XRHMD 한 출처를 사용한다. 제공되지 않는 trackingState 바인딩의 기본0을 유효한 추적 실패 보고와 혼동하지 않는다. 패키지 TrackedPoseDriver의 무바인딩 경로를 사용하고, 배치 허용은 HMD isTracked·신선한 양쪽 pose·원점 준비·실제 Camera 일치를 모두 요구한다. 정상 둘러보기는 재배치하지 않는다. [상세](FIRST-ENTRY-PLACEMENT.md).

### 게임 내부 실측 palm 입력

`ClimbHandFrame.measurementPalm/measurementPalmKnown`은 C# 내부 입력이며 C ABI layout이 아니다. 같은 XR Dynamic 표본의 Wrist–MiddleProximal 중점을 기존 origin 변환 후 고정 game frame(+Z 앞)으로 전달한다. 실제 wrist/증폭 finger contact와 구분한다. 개인화 일반 구간은 unknown/outside palm으로 새 잡기를 인정하지 않으며, held 상태의 실제 palm 지원 끝점으로 상승을 제한한다. 모의 검사는 palm을 명시적으로 제공하며 누락을 다른 손/가상 접점으로 자동 채우지 않는다. 정상은 기존 별도 계약을 유지한다.


## 시스템 이탈 후 동일 코스 재개 (#100)

| C ABI / 명령 | 계약 |
|---|---|
| `RC_DevelopmentInterruptionGeneration() -> Int32` | 네이티브 보관 상태 동안 현재 시도 세대(1 이상), 그 외0. |
| `RC_DevelopmentPublishRetention(Int32 session, Int32 generation, Int32 ready, Int32 suspended)` | Unity가 같은 코스/시도의 준비와 실제 재개를 게시. Bool은0/1. session은 ClimbRun instance ID이며 음수도 유효하고0은 보관 불가. |
| command11 | 보관 코스의 추적/원점 준비만 요청. 시간·게임을 재개하지 않음. |
| command3 | 준비 증거가 같은 카메라/원점/방문과 최신 추적에서 유효할 때만 보관 게임 재개. 일반 일시정지의 기존 재개도 유지. |

`DYNO.Development.retainedSession`은 위 네 필드의 JSON Data를 하나의 키로 원자적으로 게시한다. 이전 코스/세대의 ready를 새 시도의 응답으로 사용하지 않는다. `systemSuspended`와 `interruptionGeneration`은 네이티브 소유이며, 재개 후 Unity의 동일 코스/세대 `suspended=false` 응답을 확인할 때까지 유지한다. 보관 중 Unity의 일반 창 열기/닫기 부작용은 중지한다. `remaining/completed`는 계속 읽기 전용이다.

진행 상태는 Unity 메모리에 있으며 UserDefaults를 디스크 저장 복원으로 취급하지 않는다. 프로세스 첫 창에서 보관 스냅샷·세대·보관 플래그를 초기화한다. 준비/카운트다운 중 이탈, 명시적 타이틀 선택은 기존 UUID cleanup 계약을 사용한다. 상세: [복구 정책](IMMERSIVE-SESSION-RECOVERY.md).

### #216 바위 무늬 배율
튜토리얼/등장 바위는 Unity에서 `_RockUVTiling=4`로 고정합니다. 일반 부유석은 원래 `_TextureTiling=1`을 유지합니다. 일시정지 비교 메뉴와 네이티브 배율 브리지는 제거했으며 과거 `DYNO.Development.rockTiling` 저장값은 읽지 않습니다.

### #265 게임 단독 플레이 이동 기록

- `RC_DevelopmentPublishMovementHand(Int32 hand)`: Unity → Swift 추가 함수. 0은 왼손, 1은 오른손이며 `DYNO.Development.movementHand`로 게시합니다. 잘못된 값은 해당 키를 제거합니다. 기존 세션 게시 ABI는 유지합니다.
- Unity는 선택 측정 손, 부유섬 `ReachPlan.Hand`, 기존 코스의 지정 손 순으로 기록할 손을 결정합니다. 지정 손이 없는 레거시 직접 실행은 오른손을 사용합니다. 이 값은 기록 전용이며 게임 입력·증폭·점수에는 영향을 주지 않습니다.
- 사전 측정 없는 실행도 Playing(3)에서 지정 손의 실제 센서 좌표를 최대 10Hz로 기록하고 Results(8)에서 점군을 게시합니다. 좌표계는 첫 유효 게임 관측의 수평 머리 좌표계로 고정합니다.
- 측정 연결 기록은 기존 schema 1, 게임 단독 기록은 schema 2와 빈 측정 식별자를 사용합니다. 게임 단독 결과에 내장 프로필의 측정 점을 섞지 않습니다. 현재 결과창용 메모리 기록이며 별도 파일 저장은 추가하지 않습니다.
- 결과창 점군은 기존 Canvas 평면 투영 대신 RealityKit의 실제 3D 메시로 표시합니다. 같은 XYZ 비율과 관측점만 사용하고, 초기 측정은 보라색 빈 마름모, 게임 기록은 파란 구체로 구분합니다. 기존 창·회전 조작·기록 ABI는 유지합니다.
