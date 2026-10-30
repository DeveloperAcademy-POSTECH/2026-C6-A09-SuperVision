> 이전 부분 구현의 기록입니다. 새 원본 흐름과 검증 상태는 `Docs/REACHMEASURE-PARITY.md`를 확인하세요.

# 손바닥 입력·세 동작 측정 (자동 왕복·수동 대체) — Unity 실행 안내

## 구현 반영 상태

| 항목 | 코드와 문서 상태 | 완료 판단 |
|---|---|---|
| 1번: 손바닥 점·궤적 확인 | 측정 Scene, 손 선택, 머리 기준, 기록·저장 및 실행 안내 반영 | Editor 검사 통과 / 실제 기기 확인 대기 |
| 2번: HandPoseFollower 손바닥 기준점 | 선택형 PalmMidpoint, 세 점, 추적 누락 무효화 및 설정 안내 반영 | Editor 검사 통과 / 실제 손 추종 확인 대기 |
| 세 동작 수동 측정 | 손 인식·동작별 준비·수동 완료·동작별 기록 구현 | Editor 검사 통과 / 기기 확인 대기 |
| 휴식·추적 품질 | 같은 동작 휴식·재개, 동작별 누락/휴식 구간·시간 기록 | Editor 검사 통과 / 기기 확인 대기 |
| 왕복 자동 완료 | 출발·이동·복귀·머무름의 연속 관측으로 완료, 수동 버튼 유지 | Editor 검사 통과 / 기기 확인 대기 |
| 후속 기능 | 주변 면 검사·범위/후보 계산 미구현 | 후속 작업 |

번호는 이번 두 구현 항목을 구분합니다. “2번 반영”과 별도로 세 동작 수동 플로우를 추가했습니다. 전체 가동범위 계산 완료를 뜻하지 않습니다. 구조는 [아키텍처](ARCHITECTURE.md), 연결은 [브리지 계약](BRIDGE-CONTRACT.md), 검증은 [테스트 가이드](TESTING.md)를 참고하세요.

## 이번에 만든 범위

Unity가 손 관절을 읽고, 손목(Wrist)과 가운데손가락 시작 관절(MiddleProximal)의 중간점을 표시합니다. 시작 시 머리 위치와 수평 정면 방향을 고정하고 실제 유효 관측만 기록합니다. 추적 누락·좌표 갱신 단절·급격한 좌표 점프에서는 선을 끊습니다. 종료 후 JSON을 저장할 수 있습니다.

현재는 입력 검증 기반에 세 동작 안내·수동 완료를 추가했습니다. 실제 주변 면 검사, 가동범위 요약, 후보 생성, 클라이밍 연결은 아직 포함하지 않습니다. 자유 궤적은 전체 가동범위나 충돌 없는 공간의 증거가 아닙니다.

현재 Desktop 저장소의 `feat/#15-unity-reach-measurement` 브랜치에 측정 1단계 코드를 반영했습니다. 검증은 Documents의 별도 복사본에서 수행한 동일 코드 기준입니다. 측정 Scene은 `ReachPalmSource`를 사용합니다. `HandPoseFollower`에도 선택형 Palm Midpoint 모드를 추가했으며, 기존 Scene은 기본 Single Joint 모드를 유지합니다.

## 1. 프로젝트 열기

1. Unity Hub를 엽니다. **Add → Add project from disk**(표현은 Hub 버전에 따라 다름)를 선택합니다.
2. 현재 저장소 루트 `2026-C6-A09-SuperVision` 아래의 **DYNO unity** 폴더를 선택합니다. `Assets`, `Packages`, `ProjectSettings`가 들어 있는 폴더가 Unity 프로젝트입니다. SuperVision 상위 폴더나 Assets만 선택하지 마세요.
3. 현재 `ProjectVersion.txt`의 버전은 **6000.3.27f1**입니다(이전 6000.3.26f1). 이 버전으로 열고 패키지 다운로드·파일 가져오기가 끝날 때까지 기다립니다. 현재 manifest의 visionOS XR 플러그인은 **3.3.1**입니다. 버전 설정 변경은 기능 코드와 구분해서 검토하세요.
4. 아래쪽 Console에 빨간 컴파일 오류가 있으면 Play 전에 오류를 확인합니다. Console은 **Window → General → Console**에서 열 수 있습니다.

### Hub에서 “No projects found / No valid Unity projects”가 나올 때

`Import projects`는 프로젝트 자체가 아니라 프로젝트가 들어 있는 **상위 폴더**를 고르는 기능입니다. 이 경우 `/Users/ds/Desktop/애플_아카데미/Challenge6/SuperVision/2026-C6-A09-SuperVision`을 선택하세요. 그 아래 `DYNO unity`가 검색되어야 합니다.

`Add project from disk`로 단일 프로젝트를 추가하는 경우에는 `DYNO unity` 자체를 선택합니다. 현재 작업 중인 Desktop 저장소를 선택하세요. Documents의 별도 검증용 복사본은 개발 원본이 아닙니다.

폴더 선택 창에서 Command+Shift+G를 누르면 경로를 붙여넣을 수 있습니다.

## 2. 측정 Scene 열기

상단 메뉴에서 **Tools → SuperVision → Measurement → Open Step 1 Preview**를 선택합니다.

- 이미 만들어진 `Assets/Scenes/ReachMeasurement_Preview.unity`를 열거나, 없으면 기존 Level_Fade의 XR 리그를 활용해 만듭니다.
- 기존 Level_Fade는 저장하거나 수정하지 않습니다. 현재 편집 중인 다른 Scene이 있으면 Unity가 먼저 저장 여부를 묻습니다.
- 측정 Scene에는 기존 벽/홀드/LevelManager가 없습니다. XR 리그와 측정 컨트롤러만 사용합니다.
- 기존 Scene 선택 브리지는 측정 Scene에서 실행되지 않게 분기했습니다.
- 메뉴 실행 후 Hierarchy(왼쪽 오브젝트 목록)의 **Reach Measurement Step 1**이 선택됩니다.
- Inspector(오른쪽 속성 창)에서 Source, Origin, Head, Marker Material이 연결되어 있어야 합니다. 메뉴가 자동으로 연결하므로 직접 드래그할 필요가 없습니다.

## 3. Editor에서 세 동작 수동 플로우 확인

Unity 상단의 삼각형 **Play**를 누릅니다. 이 단계의 손은 실제 손이 아니라 키보드로 움직이는 모의 손입니다.

1. Play 전에 `Reach Measurement Step 1`의 **Use Three Movement Flow**가 켜져 있는지 확인합니다. 기존 Scene을 재생성할 필요는 없습니다.
2. Play 후 Inspector의 **Left hand / Right hand**를 선택하고 **Start / freeze head reference**를 누릅니다. Game 탭에서는 Space로 시작할 수도 있습니다.
3. 첫 손 인식 2초, 첫 동작 준비 3초 동안 점은 표시되지만 관찰점은 기록되지 않습니다. T로 입력을 잃으면 인식/준비 카운트다운을 다시 시작합니다.
4. Phase가 **Measuring**이 되면 WASDQE로 움직입니다. 순서는 수평 쓸기 → 정면 호 → 위에서 정면 아래로 내리기입니다. 안내는 기존 ReachMeasure의 제목·문구입니다.
5. 기본 **Automatic Movement Completion**이 켜져 있으면 출발 위치에서 가능한 만큼 움직였다 돌아와 잠깐 머무를 때 자동으로 다음 준비 단계에 넘어갑니다. 어려우면 **이 동작 마치기 / 다음 (N)** 버튼 또는 Game 탭 **N**으로 마칠 수 있습니다. 다음 동작은 다시 준비 3초 후 기록합니다.
6. 측정 도중 T를 눌러도 같은 동작을 유지합니다. 누락된 위치는 기록하지 않고 복구 후 선을 새 구간으로 시작합니다. 누락을 운동 한계나 완료로 판정하지 않습니다.
7. 세 번째 동작을 마치면 **Completed**입니다. Inspector **Save JSON** 또는 Enter로 저장합니다. 0개 점으로 수동 완료한 동작도 완료 사실과 0개라는 기록을 그대로 보존합니다.
8. **Stop** 또는 진행 중 Space는 전체 측정을 **Interrupted**로 종료합니다. 휴식 기능이 아니며, 재시작은 **Clear / recalibrate** 후 가능합니다. 앱이 중단되면 역시 중단 처리합니다.
9. 이전 자유 궤적 확인만 필요하면 Play를 끈 뒤 **Use Three Movement Flow**를 끕니다. 이때는 기존 시작/종료 동작입니다.

| 조작 | 키 / 버튼 |
|---|---|
| 손 좌우 이동 | A / D |
| 손 아래 / 위 이동 | Q / E |
| 손 앞 / 뒤 이동 (Unity 월드 Z 기준) | W / S |
| 손 추적 누락 모의 | T를 누르고 있기 |
| 측정 시작 / 전체 종료 | Space |
| 현재 동작 수동 완료 | N (측정 중·휴식 아님) |
| 잠시 쉬기 / 같은 동작 재개 | P (측정 중) |
| 왼손·오른손 변경 | Tab (기록이 비어 있을 때) |
| 기록 지우기 | Backspace |
| JSON 저장 | Enter (종료 후) |

키보드 조작은 Game 탭에 포커스가 있을 때 사용하세요. Inspector 버튼으로 시작해도 됩니다. 키보드 손의 이동축은 월드 기준이며, 실제 손은 추적 공간에서 월드 공간으로 변환됩니다.

### 눈으로 확인할 내용

- 파란 점: 손목 / 노란 점: 가운데손가락 시작 / 초록 점: 두 점의 중간점.
- 초록 선: 시작 이후 기록된 손바닥 관찰 궤적.
- T를 눌렀다 놓으면 이전 선과 새 선 사이가 끊겨 있어야 합니다. 누락된 공간을 보간하지 않습니다.
- 시작 머리 위치에 X(빨강)·Y(초록)·앞 방향(파랑) 길이 10cm의 기준축을 만듭니다. 원점이 머리 위치여서 Game 시점에서는 축이 잘 안 보일 수 있습니다. Scene 탭에서 확인하세요.
- 기록을 종료하면 손은 움직여도 궤적은 늘어나지 않습니다.
- 손 선택 변경과 재시작은 이전 기록을 지운 뒤 가능합니다. 기존 기록의 손/원점 메타데이터가 바뀌는 것을 막습니다.

## 4. Vision Pro 실행을 위한 추가 세팅

기존 자동 검증 당시에는 Unity에 **MacStandaloneSupport만 설치**되어 있어 visionOS Xcode 내보내기와 실제 손 추적 실행을 확인하지 못했습니다. 이후 모듈 설치 여부는 Unity Hub에서 확인하세요. 이 문서는 실기기 통과를 주장하지 않습니다.

1. Unity Hub에서 해당 Editor 버전의 **Add modules**로 **visionOS Build Support**를 설치해야 합니다. 메뉴에 없으면 지원되는 macOS/Unity 설치 구성인지 확인하세요.
2. Unity **File → Build Profiles**에서 visionOS 프로필을 엽니다.
3. 활성 프로필에 **Override Global Scene List**가 켜져 있습니다. 일반 Scene 목록만 수정하면 적용되지 않을 수 있습니다.
4. 측정 테스트용으로 Scene 목록을 **ReachMeasurement_Preview 하나만** 포함하도록 구성합니다. Fade/Scroll/Sphere 코스를 시작 Scene으로 두지 마세요. 기존 프로필을 보존하려면 복제한 프로필을 사용하세요.
5. 실제 손 검증은 **Device** 대상으로 빌드합니다. visionOS Simulator의 손 입력을 실제 추적 검증으로 취급하지 마세요. 이 구현은 Unity Editor에서만 키보드 모의 손을 제공합니다.
6. Xcode 출력은 별도 새 폴더에 생성합니다. `Native`와 `DYNO unity`가 형제인 현재 구조를 유지해야 기존 후처리가 SwiftUI 파일을 찾습니다.
7. Xcode에서 팀/서명/연결된 Vision Pro를 설정합니다. 손 추적 권한 설명과 권한 허용이 필요합니다. 권한 거부 시 점을 가짜 위치로 대신 표시하지 않습니다.
8. 실행하면 기존 `rehab-settings` 창이 측정용 제어 화면으로 열립니다. 왼손/오른손 선택 → 여기서 측정 시작 → 손 인식·동작 준비 → 연속 왕복 자동 완료 또는 수동 완료(3회) → JSON 저장 순서입니다. 각 동작의 제목·안내·준비 시간과 미구현 항목도 표시합니다. 창은 편한 위치로 옮길 수 있습니다.
9. 버튼은 측정하지 않는 손으로 조작하세요. 기록 중 버튼을 누르러 간 측정 손의 움직임을 자동으로 삭제하는 기능은 없습니다.
10. 저장 기록은 Xcode **Devices and Simulators**에서 앱 컨테이너를 내려받아 확인할 수 있습니다. 실제 경로는 Unity Console/Xcode 로그의 `[ReachMeasurement] Saved:`에 출력됩니다.

기기에서 점이 안 보이면 창의 손 인식 상태와 Xcode 로그를 먼저 보세요. XR 손 공급자, 손 추적 권한, 선택한 손, 손목·관절 가림을 확인해야 합니다. XR 설정을 이 기능이 자동으로 고쳐주지는 않습니다.

## 좌표·기록 계약

- Unity XR 관절 pose → Camera Offset TransformPoint → Unity world.
- 시작 시 머리 위치 + yaw(수평 정면)만 고정합니다. 머리의 pitch/roll을 측정축에 넣지 않습니다.
- 고정 기준은 카메라의 자식이 아닙니다. Scene 내 별도 루트입니다. 스케일은 1이어야 합니다.
- 저장 position은 고정 시작 머리 기준, 미터, +X 오른쪽, +Y 위, **−Z 앞**입니다.
- Unity 로컬의 Z를 뒤집어 ReachMeasure의 기존 계산 규칙에 맞춥니다. 이미 Unity가 변환한 월드 좌표에 ARKit 변환을 추가로 하지 않습니다.
- 각 점에는 세션 시작 후 시간과 segment 번호가 있습니다. segment가 다른 점끼리 궤적을 연결하지 마세요.
- Editor 기록: `DemoTrajectories`, 기기 기록: `PalmTrajectories` 아래에 저장합니다. `simulated` 필드도 구분됩니다.
- 세 동작 모드는 `schemaVersion=5`, `kind=reach-three-movement`입니다. 점마다 `movementIndex`(0~2), `movementId`, 시간, segment를 기록합니다. 동작별 시작/종료 시간·관찰점 수·자동/수동 완료 원인과 전체 Completed/Interrupted, trackingGaps/userRests 및 동작별 누락·휴식 요약을 저장합니다. 이전 schema 2에는 휴식·품질 구간이 없고 schema 3에는 자동 완료 원인이 없습니다. 자유 궤적 모드도 새 저장분부터 schema 5이며, 두 kind 모두 기존 ReachMeasure 전체 보고서 schema 16과 별개입니다.
- 최대 초당 약 30점, 18,000점에서 기록을 종료해 메모리를 제한합니다. 정지한 손도 관찰점으로 기록합니다.
- 좌석/자세를 바꿨거나 XR 원점이 재설정되면 지우고 다시 기준을 잡으세요. 기기의 재로컬라이제이션/드리프트를 자동 보정하지 않습니다.

## 한계와 다음 단계

- Unity에서 두 관절 중간점을 구하는 것은 구현 가능합니다. Swift/ARKit와 Unity 공급자의 관절 의미·갱신 주기·가림 시 동작이 완전히 같다고 단정할 수 없어 실기기 비교가 필요합니다.
- TryGetPose는 공급자가 제공한 pose의 유효성을 뜻합니다. 실제 위치 오차가 없거나 보상 움직임이 없음을 증명하지 않습니다.
- 추적 손실 시 점과 기록을 멈추며, 복구 시 새 선으로 시작합니다. 0.25초 이상 갱신 단절과 0.15초 이내 8cm 초과 점프를 제외하는 값은 기존 프로토타입을 참고한 개발값입니다.
- 실제 공간의 장애물/팔꿈치/몸통 간섭은 검사하지 않습니다. 공간을 정리하고 편한 범위에서 입력을 확인하세요.
- 기기 UI는 기존 SwiftUI 창을 재사용합니다. 손 좌표·기록·기준점·명령 처리는 Unity에 있고 Swift는 버튼 명령과 저빈도 상태만 전달합니다. 좌표를 UserDefaults로 전송하지 않습니다.
- SwiftUI UI 문법 검사와 Unity Editor 검증은 visionOS 빌드·기기 렌더링·권한·실제 손 추적 검증을 대신하지 않습니다.

## 주요 파일

- `Assets/Scripts/ReachMeasurement/ReachPalmSource.cs`: 손 관절 입력, 유효성, Editor 모의 입력.
- `Assets/Scripts/ReachMeasurement/ReachRoundTripDetector.cs`: 기존 Swift 왕복 휴리스틱 이식, 중단 후 전체 감지 상태 초기화.
- `Assets/Scripts/ReachMeasurement/ReachMovementFlow.cs`: 세 동작 정의·인식/준비/측정/종료 상태.
- `Assets/Scripts/ReachMeasurement/MeasurementOrigin.cs`: 고정 기준과 좌표 왕복 변환.
- `Assets/Scripts/ReachMeasurement/ReachMeasurementPreview.cs`: 표시, 분리된 궤적, 기록·저장.
- `Assets/Editor/ReachMeasurementSetup.cs`: Scene 자동 구성, Inspector 조작, 좌표 검사.
- `Assets/Editor/ReachMeasurementVerification.cs`: Play 모드 상태/누락 검증.
- `Assets/Plugins/Native/ReachMeasurementPlugin.swift`: Unity와 SwiftUI 제어 연결.
- `Native/AppUI/RehabBridgeProbeViews.swift`: 기존 코스 화면과 측정 제어 화면 분기.

Unity XR Hands 공식 문서: https://docs.unity3d.com/Packages/com.unity.xr.hands@1.7/manual/hand-data/xr-hand-data-model.html

검증 범위와 알려진 Editor 인덱싱 오류: [검증 기록](../Tests/STEP1-VERIFICATION.md).


## 기존 HandPoseFollower에서 손바닥 모드 사용하기

측정 전용 Scene은 이미 ReachPalmSource로 세 점을 표시하므로 아래 설정을 추가할 필요가 없습니다. 기존 클라이밍 손 오브젝트에도 같은 기준점을 쓰고 싶을 때 적용하세요.

1. Play를 끈 상태에서 Level_Fade를 엽니다.
2. Hierarchy에서 `HandTrarget_Right`(기존 오브젝트 이름)를 선택합니다. 찾기 어려우면 HandPoseFollower 컴포넌트가 붙은 손 오브젝트를 선택하세요.
3. Inspector의 Hand Pose Follower에서 **Tracking Point → Palm Midpoint**를 선택합니다. 기본값 **Single Joint**는 기존 검지 끝 추적입니다. Palm 모드에서는 Joint Id 설정을 사용하지 않습니다.
4. **Use Right Hand**를 켜면 오른손, 끄면 왼손입니다. 실행 중 코드에서는 `SelectHand(bool)`로 바꿀 수 있고, 바꾼 직후 이전 손 좌표는 무효 처리됩니다.
5. **Show Palm Markers**를 켜고, **Palm Marker Material**에 Project 창의 `MeasurementPreviewUnlit` 재질을 연결하세요. 기기 빌드에서 셰이더가 포함되도록 재질을 명시적으로 연결하는 것을 권장합니다.
6. Editor에서 Play하면 WASDQE 가상 손, T키 누락 모의를 사용할 수 있습니다. 파랑=손목, 노랑=가운데손가락 시작 관절, 초록=중간점입니다. 가상 관절 간격은 예시이며 실제 관절 추적 검증이 아닙니다.
7. 실기기에서는 두 관절의 유효한 좌표가 모두 있어야 `IsTracked=true`입니다. 갱신이 0.25초 이상 없거나 손/관절이 누락되면 점이 숨겨지고 `IsTracked=false`가 됩니다. 기존 SwiftReachCourse는 이 값을 통해 무효 입력을 판정에서 제외합니다.

Follower는 Palm 모드에서 자신의 위치를 실제 중간점으로 이동합니다. 회전은 손목 회전이며 손바닥 방향을 새로 추정한 값이 아닙니다. 기존처럼 Camera Offset 바로 아래에 있는 손 오브젝트를 전제로 합니다. 마커는 손 오브젝트의 작은 스케일을 상속하지 않도록 별도로 생성·정리합니다.

기존 Scene/Prefab의 모드를 자동으로 바꾸지 않았습니다. 따라서 모드 선택을 Scene에 저장하면 그 설정은 별도 Scene 변경으로 Git에 나타납니다. 실제 손으로 따라가는지와 가림 시 누락 여부는 Vision Pro에서 확인해야 합니다.


## 이번 수동 플로우에서 아직 하지 않는 것

주변 공간 검사·홀드 후보 계산·추정 영역·홀드 배치를 화면에 미구현으로 표시합니다. 자동 왕복은 아래 연속 관측 조건으로만 동작합니다. 공간 확인을 자동 통과시키는 단계는 없습니다. 사용자가 주변을 정리하고 편한 범위에서 확인합니다. 기록 중 버튼 조작은 반대 손으로 하며, 측정 손의 버튼 접근 궤적을 자동으로 제거하지 않습니다. 그림/아바타 안내는 이번 범위에 없습니다. 측정 중 휴식·재개는 아래 절차를 사용합니다.


## 측정 중 휴식·재개와 추적 품질

1. 기존 Scene과 **Use Three Movement Flow**를 그대로 사용합니다. 추가 오브젝트나 Inspector 참조 연결은 없습니다.
2. Phase가 Measuring일 때 Inspector **잠시 쉬기 (P)** 또는 Game 탭 **P**로 쉽니다. 기기 SwiftUI에도 **잠시 쉬기** 버튼이 있습니다.
3. 휴식 중에는 좌표 기록과 누락 구간 관찰을 모두 중단합니다. 같은 동작/머리 기준을 유지하고, 수동 완료 버튼을 막습니다. 손 위치 표시 자체는 유효 입력이 있을 때 계속 볼 수 있습니다.
4. **같은 동작 재개 (P)**로 이어갑니다. 준비 단계로 돌아가지 않고 같은 동작에서 실제 유효 좌표부터 새 선으로 기록합니다. 손이 아직 없으면 재개 이후부터 누락으로 기록합니다.
5. Inspector/기기 창에서 현재 동작의 **관찰된 누락 횟수·누락 시간·사용자 휴식 시간**을 봅니다. 누락 시간은 정확한 센서 손실 시간의 추정치가 아닙니다.
6. 전체 종료는 휴식과 다릅니다. 휴식 중 전체 종료/앱 중단도 Interrupted로 끝내고 열린 휴식 구간을 닫습니다. 초기화는 좌표와 품질·휴식 기록을 함께 비웁니다.

### JSON schema 5 (기존 품질·완료 원인 기록 유지)

- `trackingGaps`: movementIndex/movementId, startTime/endTime/duration, reasons, closedBy. 측정 중 무효/제외 관측에서만 만듭니다.
- `userRests`: 동작, 휴식 시작·종료·지속 시간, 종료 원인. 사용자 조작으로 정한 구간이며 센서 누락과 별개입니다.
- `movements`: trackingGapCount, missingTrackingSeconds, userRestSeconds와 completionReason/manual·automatic 구분을 기록합니다.
- 시간은 세션 시작 후 초입니다. 누락 구간은 **첫 무효 관측~마지막 무효 관측**만 포함하며 복구/휴식/종료 시각으로 끝을 늘리지 않습니다. 1회 무효 관측은 횟수 1·시간 0일 수 있습니다. 휴식은 버튼 조작 시각 사이의 시간입니다.
- 인식/준비/휴식은 추적 누락에 포함하지 않습니다. positionJump 같은 제외도 품질 구간으로 기록하므로 모두 물리적 센서 손실이라고 해석하면 안 됩니다.

### 구분할 수 있는 원인과 한계

기록 원인에는 providerUnavailable, staleObservation, headUnavailable, invalidCoordinates, positionJump, observationDiscontinuity, trackingSpaceUnavailable, handOrRequiredJointUnavailable, unknownUnavailable가 있습니다. Editor 입력 누락은 simulatedUnavailable입니다.

현재 입력 이벤트는 손·두 필수 관절의 실패를 합친 bool입니다. 따라서 `handOrRequiredJointUnavailable`를 손목 실패 또는 가운데손가락 실패로 쪼개지 않습니다. 조명·가림·환자 동작 때문이라고도 추정하지 않습니다. 관측 주기 사이의 정확한 센서 손실 시각·누락된 공간 위치는 알 수 없습니다. 이 한계는 JSON의 trackingQualityPolicy에도 저장합니다.

새 네이티브 명령·상태 함수가 추가되었으므로 기기에서는 Unity에서 **새 Xcode 출력으로 Build** 후 실행해야 합니다. SwiftUI만 수동 Apply하는 것으로 대체하지 마세요. Vision Pro의 실제 손·UI·권한·렌더링 검증은 아직 대기입니다.


## 왕복 자동 완료 사용법과 원본 비교

- Play 전에 **Use Three Movement Flow**, **Automatic Movement Completion**을 켭니다. 기본 Scene에는 둘 다 켜져 있습니다. 실행 중 Inspector의 직렬화 설정은 잠겨 있으며 조작 버튼으로 진행합니다.
- 실제 측정이 시작되면 손을 잠깐 두고 동작 출발 위치를 정한 뒤, 가능한 만큼 움직였다 출발 위치로 돌아와 잠깐 머무릅니다. 안내/상태 문구로 진행을 확인하세요. 자동 완료가 어려우면 N/수동 버튼을 사용합니다. 자동 모드를 꺼도 기존 수동 플로우는 유지됩니다.
- 새 3D 목표 홀드나 출발점 영역 시각화는 추가하지 않았습니다. 동작 출발점은 감지 내부의 손 위치이며 고정한 시작 머리 원점과 별개입니다.

| 조건 | 원본 ReachMeasure와 같은 동작 |
|---|---|
| 관측 간격 | 감지 입력은 최소 0.09초 간격; 원본 record wrapper와 동일. 궤적 저장은 기존 최대 약 30Hz 유지 |
| 출발점 | 첫 3개 위치가 평균에서 2.5cm 이내면 평균, 아니면 첫 위치 |
| 도달 거리 | 연속 3개 거리의 최솟값으로 지지된 최대 거리 사용 |
| 복귀 반경 | 최대 거리의 20%, 최소 5cm·최대 8cm |
| 출발 확인 | 지지된 최대 거리가 복귀 반경+2cm 이상 |
| 복귀 확인 | 안쪽 이동 누적이 min(2.5cm, 최대 거리의 30%) 이상이고 현재 거리가 최대 거리의 70% 미만 |
| 머무름/최소 시간 | 최근 3개가 복귀 반경 안이고 0.6초 이상 머무름, 연속 관측 시작 후 최소 3초 |

위 값은 기존 프로토타입의 상호작용 기준이며 개인별 가동범위나 임상 완료 기준이 아닙니다. 정지·준비·휴식·누락 시간만으로 완료하지 않습니다.

**의도적으로 강화한 차이:** 원본 invalidateContinuity는 출발점·최대 거리·시작 시각을 남기고 복귀 이동/최근 거리/머무름만 지웁니다. Unity는 휴식/재개·추적 누락·머리 좌표 누락·좌표 점프·갱신 단절에서 **왕복 감지 상태 전체**를 지웁니다. 재인식 후 첫 관측들로 새 동작 출발점을 정하고 새 연속 왕복을 요구합니다. 기존 궤적·동작 인덱스·고정 머리 원점·품질 기록은 지우지 않습니다. 감지기 자체도 비단조 시간과 0.4초 초과 관측 간격에서 전체 초기화합니다. 기존 recorder의 0.25초 단절/8cm 점프 제외가 먼저 적용됩니다.

환경 장애물 검사는 아직 없으므로 원본의 guideObstructed 조건을 환경 검사가 된 것처럼 사용하지 않습니다.

JSON schema 5는 `completionReason`을 automaticRoundTrip/manual/interrupted로 구분하고, `automaticallyCompleted`/`manuallyCompleted`를 함께 저장합니다. 전체 `completed`는 세 동작 종료 상태일 뿐입니다. 마지막 자동 완료를 일으킨 관측점도 원래 동작에 저장한 뒤 전환합니다. 보고서에 automaticCompletionEnabled와 roundTripPolicy를 남깁니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.
