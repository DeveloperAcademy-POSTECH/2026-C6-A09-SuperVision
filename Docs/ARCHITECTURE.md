# 아키텍처

### 최종 앱 플로우 (부분 구현: 세 동작 자동/수동 기록까지)

```text
준비
→ 손 도달 범위 측정
→ 난이도 선택
→ 클라이밍(Fade + Scroll 섹션 전환)
→ 결과 보고서
```


### 현재 Unity 런타임

```text
ReachMeasurement_Preview
  └─ ReachPalmSource / ReachMeasurementPreview
       ↔ ReachMovementFlow / MeasurementOrigin
       ↔ ReachUnityPlatformBridge ↔ ReachMeasurementPlugin.swift

DevelopmentCourseController
  └─ ExperimentalClimbRun / Hold_Base
       └─ Lv_Forest_ClimbEnvironment (additive)
```

측정 플로우는 손 선택·기준 고정·세 동작 기록·자동/수동 완료와 관찰 범위 요약을 제공합니다. 클라이밍 코스는 런타임에 생성되고 Forest 환경 씬을 additive로 불러옵니다. 삭제된 Fade/Scroll/Sphere POC와 그 전용 스크립트는 현재 런타임 경로에 포함되지 않습니다.

게임의 시스템 이탈·창 닫기 복구는 SwiftUI 앱 수명의 `DevelopmentSessionRecovery`가 담당합니다. 같은 프로세스의 진행 코스는 정지해 보관하고 명시적 이어하기에서 새 몰입 공간·추적·동일 코스/세대의 준비 및 재개 응답을 확인합니다. 보관 불가/타이틀 선택 시에는 기존 명령2/지연 파괴 ACK로 이전 코스를 정리합니다. [복구 정책과 공유 키](IMMERSIVE-SESSION-RECOVERY.md).

| 구분 | 구현 상태 | 실기기 검증 |
|---|---|---|
| 1번: 측정 전용 Scene | 손 선택, 세 점 표시, 시작 머리 기준 고정, 누락 구간 분리, 기록·JSON 저장 구현 | Vision Pro 실제 관절·렌더링·공간 안정성 미검증 |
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

실행·선택 기준: [측정 안내](MEASUREMENT-STEP1-KO.md), 연결 계약: [브리지 계약](BRIDGE-CONTRACT.md).

## 2. 현재 소스 경로

| 담당 | Git에서 수정할 파일 | 책임 |
|---|---|---|
| Unity 측정 입력 | `DYNO unity/Assets/Scripts/ReachMeasurement/` | 손 입력, 기록, 측정 상태와 공간 표시 |
| Unity 클라이밍 | `DYNO unity/Assets/Scripts/CourseStart/`, `ExperimentalClimb/`, `Holds/` | 런타임 코스, 홀드, Forest 환경 로드 |
| Unity ↔ Swift 측정 | `ReachUnityPlatformBridge.cs`, `ReachMeasurementPlugin.swift` | 센서·렌더링·측정 제어 계약 |
| SwiftUI 화면 | `Native/AppUI/ReachMeasure/` | 측정 제어 및 결과 화면 |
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
| `DYNO unity/Assets/Editor/ReachMeasurementVerification.cs` | 측정 Play 모드 검사 |

## 3. Scene 및 XR 생명주기

| Scene | 상태 | 설명 |
|---|---|---|
| `ReachMeasurement_Preview.unity` | 현재 사용 | 측정 입력·기록을 위한 XR 씬 |
| `Lv_Forest_ClimbEnvironment.unity` | 현재 사용 | 런타임 코스와 additive로 로드되는 편집 가능 Forest 환경 |

- `ProjectSettings/EditorBuildSettings.asset`에는 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`가 등록됩니다.
- `ReachMeasure-visionOS` Build Profile은 측정 씬과 Forest 씬을 함께 포함합니다. Forest 씬은 `ForestEnvironmentSceneSetup.MainAndForestScenes` 계약에 따라 additive로 로드됩니다.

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
