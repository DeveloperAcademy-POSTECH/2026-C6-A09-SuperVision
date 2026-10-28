# 아키텍처

### 최종 앱 플로우 (부분 구현: 세 동작 자동/수동 기록까지)

```text
준비
→ 손 도달 범위 측정
→ 난이도 선택
→ 클라이밍(Fade + Scroll 섹션 전환)
→ 결과 보고서
```


### 기존 클라이밍 POC

```text
Unity 첫 Scene Level_Fade
  ├─ XR/AR 시스템, 손 추적, 홀드 표시
  └─ SwiftUIWindowProbe: 시작 약 2초 후 설정 Window 열기 요청
                  ↓
SwiftUI 'rehab-settings' (Fade=1 / Scroll=2 / Sphere=3 선택)
                  ↓ UserDefaults: RC.Probe.pendingMode
RehabBridgeProbe.cs (visionOS에서 명령 폴링, Scene 전환)
                  ↓
HandPoseFollower.cs  ─→  SwiftReachCourse.cs
   XRHand 선택 기준점       손/홀드 worldPosition + 판정 파라미터
                               ↓
                       NativeGestureBridge.cs
                               ↓ C ABI
                       GestureReachPlugin.swift
                       RC_EvaluateReach (거리·체류 시간)
                               ↓
                  HoldCompleted → Unity 연출 / 통합 완료
                               ↓
                RehabBridgeProbePlugin.swift
                  RC_ProbeCompleteWithSource
                               ↓ UserDefaults + Notification
SwiftUI 'rehab-results' (실제/모의 결과 구별)
```


### 측정 구현 상태 — 1번과 2번

이 문서의 **1번**은 별도 Scene에서 손바닥 점·궤적을 확인하는 기능, **2번**은 기존 `HandPoseFollower`의 선택형 손바닥 기준점입니다. 현재는 이 기반 위에 세 동작 수동 측정 플로우도 구현했습니다. 연속 왕복 자동 완료와 수동 대체를 구현했고 관찰점 범위 요약을 추가했습니다. 공간 검사·후보 생성은 남아 있습니다.

| 구분 | 구현 상태 | 실기기 검증 |
|---|---|---|
| 1번: 측정 전용 Scene | 손 선택, 세 점 표시, 시작 머리 기준 고정, 누락 구간 분리, 기록·JSON 저장 구현 | Vision Pro 실제 관절·렌더링·공간 안정성 미검증 |
| 2번: 기존 Follower 손바닥 모드 | `SingleJoint`/`PalmMidpoint` 선택, 마커, 무효화 구현 | 실제 손 추종·가림 시 동작 미검증 |
| 세 동작 수동 플로우 | 2초 손 인식, 동작별 3초 준비, 수동 완료, 동작별 기록·종료 구현 | Editor 검사 통과 / 실제 기기 대기 |
| 휴식·품질 | 측정 중 휴식/재개, 동작별 관찰된 누락·휴식 구간/시간 구현 | Editor 검사 통과 / 실제 기기 대기 |
| 왕복 자동 완료 | ReachRoundTripDetector로 연속 관측 판정; 수동 대체 유지 | Editor 검사 통과 / 실제 기기 대기 |
| 관찰 범위 요약 | ReachObservedRange와 Report 스냅샷, 전체/동작별 실제 축 극값, 자료 부족·환경 미실시 명시 | Editor 검사 통과 / 실제 기기 대기 |
| 후속 기능 | 실제 주변 면 검사, 후보 계산·추정 영역·홀드 배치 미구현 | 미검증 |

```text
ReachMeasurement_Preview.unity (기존 클라이밍과 분리)
  ReachPalmSource: Wrist + MiddleProximal, 유효한 관절 좌표 → Unity world
       ↓
  ReachMeasurementPreview ↔ ReachMovementFlow: 손 인식·준비·세 동작·자동/수동 완료
       → 기존 중간점 표시·기록·초기화·누락 선 분리 재사용
       ↔ MeasurementOrigin: 시작 머리 위치와 yaw 고정, 저장 좌표 −Z 앞
       → JSON (모의/실제 구분)
       ↔ ReachMeasurementPlugin.swift ↔ SwiftUI rehab-settings의 측정 버튼
```

기존 Scene의 `HandPoseFollower`는 기본 `SingleJoint`/IndexTip을 유지합니다. Inspector에서 `PalmMidpoint`를 선택하면 두 관절 중간점으로 자신의 위치를 갱신하며, 관절 누락·0.25초 이상 입력 갱신 누락 시 `IsTracked=false`가 됩니다. `SwiftReachCourse`는 이 값을 기존 판정에 전달합니다. 모드 변경은 자동 적용하지 않았습니다.

측정 Scene은 `ReachPalmSource`를 사용하므로 `HandPoseFollower`를 추가할 필요가 없습니다. `RehabBridgeProbe.Boot()`는 측정 컨트롤러를 발견하면 기존 코스 브리지를 만들지 않습니다. 기존 클라이밍 초기화는 측정 UI 활성 플래그를 해제합니다.

실행·선택 기준: [측정 안내](MEASUREMENT-STEP1-KO.md), 연결 계약: [브리지 계약](BRIDGE-CONTRACT.md).

## 2. 현재 소스 경로

| 담당 | Git에서 수정할 파일 | 책임 |
|---|---|---|
| Unity 손 추적 | `DYNO unity/Assets/Scripts/HandPoseFollower.cs` | XR Hands, 기본 IndexTip / 선택형 PalmMidpoint, IsTracked, Editor 모의 손 |
| Unity 홀드 진행 | `DYNO unity/Assets/Scripts/SwiftReachCourse.cs` | 홀드 위치·반경·유지시간 전달, HoldCompleted 이벤트, 모의 홀드 주입 |
| Unity 3D 연출 | `DYNO unity/Assets/Scripts/ClimbingPresentationController.cs` | 현재 FadeSections / DownScroll / RotatingSphere 독립 POC |
| Scene 명령·결과 | `DYNO unity/Assets/Scripts/RehabBridgeProbe.cs` | SwiftUI 코스 명령 폴링, Scene 로드, 완료 이벤트 전송 |
| XR 상태 유지 | `DYNO unity/Assets/Scripts/PersistentXRRoot.cs` | 첫 Scene의 XR Origin·AR Session 등의 DontDestroyOnLoad |
| Unity ↔ Swift 호출 | `DYNO unity/Assets/Scripts/NativeGestureBridge.cs` | `RC_Ping`, `RC_EvaluateReach` C ABI 연결 및 Editor 폴백 |
| Swift 판정 | `DYNO unity/Assets/Plugins/Native/GestureReachPlugin.swift` | 핑, 거리·체류 시간 판정, 설정 창 열기 요청 |
| Swift 통합 브리지 | `DYNO unity/Assets/Plugins/Native/RehabBridgeProbePlugin.swift` | 코스·디버그 명령 수신, 결과·source/sequence 게시 |
| SwiftUI 화면 | `Native/AppUI/RehabBridgeProbeViews.swift` | 설정/결과 Window (Git 원본, Unity ZIP에는 미포함) |
| 새 Swift 계산 | `Native/SwiftCore/*.swift` | 향후 계산 모듈 추가 위치, v2가 UnityFramework에 자동 등록 |
| Xcode 자동화 | `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | Unity 빌드 후 Swift 파일/WindowGroup 자동 등록 |

측정 관련 추가 소스:

| 파일 | 책임 |
|---|---|
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachPalmSource.cs` | 손/두 관절의 유효성·갱신 확인, Editor 모의 입력 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachTrackingQuality.cs` | 관찰된 무효 구간·사용자 휴식의 별도 기록과 동작별 요약 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachRoundTripDetector.cs` | Swift 원본의 왕복 휴리스틱 이식과 전체 연속성 초기화 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachMovementFlow.cs` | 세 동작 정의와 단계 전환; 센서·렌더링·저장과 분리 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/MeasurementOrigin.cs` | 시작 머리 기준 고정과 좌표 변환 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachMeasurementPreview.cs` | 세 점·궤적 표시, 기록·JSON 저장 |
| `DYNO unity/Assets/Plugins/Native/ReachMeasurementPlugin.swift` | 측정 버튼 명령·상태 브리지 |
| `DYNO unity/Assets/Editor/ReachMeasurementSetup.cs` | 측정 Scene 구성·열기·Inspector 제어 |
| `DYNO unity/Assets/Editor/ReachMeasurementVerification.cs` | 측정·Follower Play 모드 검사 |

## 3. Scene 및 XR 생명주기

| Scene | 상태 | 설명 |
|---|---|---|
| `Level_Fade.unity` | 현재 사용 | FadeSections / 초기 XR 리그 포함 |
| `Level_Scroll.unity` | 현재 사용 | DownScroll 연출 |
| `Level_Sphere.unity` | 현재 사용 | RotatingSphere 연출 |
| `ReachMeasurement_Preview.unity` | 측정 입력 확인용 | 별도 XR 리그, 홀드 코스 없음; 측정 테스트 프로필의 유일한 Scene으로 지정 |
| `SampleScene.unity` | 에셋 보존 | 현재 visionOS Build Profile의 시작 Scene은 아님 |

- `Assets/Settings/Build Profiles/visionOS.asset`는 **Override Global Scene List**가 켜져 있으며 **Fade → Scroll → Sphere**를 포함합니다.
- 원본 ZIP의 `ProjectSettings/EditorBuildSettings.asset` 일반 Scene List에는 `SampleScene`만 등록되어 있습니다. **활성 Build Profile을 확인하지 않으면 다른 Scene을 내보낼 수 있습니다.**
- 첫 `Level_Fade`의 XR 구성은 `PersistentXRRoot`가 유지합니다. 다음 Scene이 별도 활성 XR 리그를 생성하면 중복 위험이 있습니다.
- `RehabBridgeProbe`는 선택된 Scene에서 `NextSceneOnComplete`를 비활성화하여 이전 자동 Scene 순환과 충돌하지 않게 합니다.
- 현재 구현은 **Scroll/Sphere에서 Fade로 되돌아오는 선택을 거부**합니다. 독립 `AppBootstrap`은 아직 구현되지 않았습니다.

## 4. SwiftUI ↔ Unity 타깃 경계

```text
Xcode Unity-VisionOS 앱 타깃
  - UnityMetalMainApp.swift  (Unity 생성, 후처리로 WindowGroup 추가)
  - Native/AppUI/**/*.swift (후처리 자동 복사·등록)

Xcode UnityFramework 타깃
  - Unity 네이티브 플러그인: Assets/Plugins/Native/**/*.swift (Unity Plugin Importer)
  - Native/SwiftCore/**/*.swift (후처리 자동 복사·등록)
```

두 타깃은 별도 Swift 모듈입니다. `SwiftCore`의 타입이 앱 타깃에서 자동으로 바로 보이는 것은 아닙니다. UI로 결과를 전달할 때 기존 POC의 UserDefaults·알림 방식 또는 팀이 명시적으로 합의한 브리지를 사용해야 합니다.
`Native/Integration/UnityMetalMainApp_body_snippet.txt`는 참고용입니다.


### 세 동작 수동 플로우의 경계

`Ready → Recognizing(연속 유효 입력 2초) → Preparing(동작마다 3초) → Measuring → 연속 왕복 자동 완료 또는 수동 완료`를 세 번 수행하고 `Completed`로 끝납니다. 인식·준비의 무효 입력은 카운트다운을 초기화하지만, 측정 중 누락은 동작을 바꾸지 않습니다. 준비 상태에서는 관찰점을 저장하지 않습니다. 시작 머리 기준은 세 동작 전체에서 고정됩니다.

순서는 ReachMeasure의 `horizontalSweep → frontalArc → sagittalArc`이며 제목·동작/준비 안내를 동일하게 사용합니다. 환경 검사는 통과한 것으로 처리하지 않고 미구현 안내를 표시합니다. 전체 종료·앱 중단은 `Interrupted`이며 자동 완료로 바꾸지 않습니다. 수동 완료는 재도달 능력·ROM 검증이 아닙니다.

기존 `ReachMeasurement_Preview` Scene에서 `Use Three Movement Flow`가 켜진 상태로 실행합니다. 끄면 이전 자유 궤적 확인 모드를 유지합니다. 기존 클라이밍 Scene과 Follower 모드는 변경하지 않았습니다.


### 휴식과 품질 기록

Measuring phase를 유지한 채 `IsPaused`를 켜고 기록을 중단합니다. 재개 시 같은 동작/원점을 유지하고 선을 분리합니다. 휴식 중에는 수동 완료·누락 기록이 중단됩니다. `ReachTrackingQuality`는 렌더링/센서와 분리하여 누락 구간과 사용자 휴식 구간을 관리하며, 기존 recorder에서 호출합니다. callback이 없는 갱신 단절도 Update의 무효 입력 관찰로 기록합니다.

인식·준비는 품질 관측 대상이 아닙니다. 누락 구간의 끝은 마지막 무효 관측이며 복구 시각으로 연장하지 않습니다. 샘플·구간·요약은 schema 5 JSON (기존 schema 3 품질 포함)에 저장합니다. 기존 손 이벤트의 합쳐진 실패 상태에서는 개별 관절 실패 원인을 추정하지 않습니다. 앱 중단은 휴식으로 취급하지 않고 전체 Interrupted 종료입니다.


### 자동/수동의 공통 종료 경로

유효한 궤적 관측을 기록한 뒤 최소 0.09초 간격으로 `ReachRoundTripDetector.Observe`를 호출합니다. 참이면 `FinishMovement(automaticRoundTrip)`를 호출하고 수동 버튼은 같은 경로의 manual 원인을 사용합니다. 마지막 관측을 기존 동작으로 저장·요약한 후 다음 Preparing 또는 최종 Completed로 전환합니다. 휴식 중에는 감지와 완료를 모두 막습니다.

BreakSegment는 감지기의 출발점·최대 거리·복귀·머무름·시작 시각도 초기화합니다. 좌표 점프 분기에도 같은 감지 초기화를 적용합니다. 머리 원점·과거 기록은 유지하며 새 연속 왕복이 필요합니다. 원본 Swift와의 강화된 연속성 차이와 수치 조건은 [실행 안내](MEASUREMENT-STEP1-KO.md)에 있습니다. 환경/후보 계산은 없으며, 관찰점의 축별 범위 요약은 별도 C# 스냅샷으로 제공합니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.
