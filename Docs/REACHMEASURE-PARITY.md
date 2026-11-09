> **이 문서는 2026-10-28 당시의 전체 이식 기록입니다.** 10월 29일 사용자 요청으로 후보 계산·후보 필터링·JSON 내보내기/자동 저장·홀드 프로필 저장을 제거했습니다. [현재 기능과 개발 안내](REACHMEASURE-DEVELOPMENT-GUIDE-KO.md)를 우선하세요. 아래의 '8개 동일·후보/저장 제공·10월 28일 빌드'는 당시 상태입니다.

# ReachMeasure 기능 대응표 — 구현 전 기준, 2026-10-28

작업 대상: `/Users/ds/Desktop/애플_아카데미/Challenge6/SuperVision/2026-C6-A09-SuperVision`

기준: 사용자 지정 Desktop ReachMeasure의 Swift 파일 12개와 작업 폴더 ReachMeasure가 바이트 단위로 동일함을 확인했습니다. 원본은 수정하지 않습니다.

| 기능 | 원본 | 기존 Unity | 이식 계약 |
|---|---|---|---|
| 시작/손 선택/동반자 안내 | ContentView | 간소화 제어창 | 원본 SwiftUI 재사용 |
| 머리 기준 고정/재보정 | ReachSession | 별도 C# | 원본 상태·좌표 규칙 재사용 |
| 최초 손 인식 2초 | ReachSession | 구현 | 원본 gate 재사용 |
| 실제 주변 면 확인 | HandTrackingService/ReachEnvironment | 없음 | Unity ARPlaneManager 입력, 원본 충돌 계산 |
| 동작 설명/그림/3초 준비 | ContentView/MovementSketch | 텍스트, 추적 소실 시 초기화 | 원본 뷰·시간 진행 재사용 |
| 세 동작 자유 속도 측정 | ReachSession | 부분 구현 | 원본 tick 재사용 |
| 왕복 완료/수동 완료 | RoundTripDetector | 별도 구현 | 원본 판정 재사용 |
| 파란 출발점/복귀 영역/손/궤적 | MeasurementSpace | 손·궤적만 | 원본 표시 조건을 Unity 렌더러로 매핑 |
| 추적 누락/휴식/중단 | ReachSession | 별도 구현 | 원본 정책·보고서 재사용 |
| 결과 시각화/영역/상세 기록 | ContentView/ReachRegionView | JSON 위주 | 원본 SwiftUI 재사용 |
| 후보 계산/환경 필터/저장/공간 확인 | ReachGeometry/ReachSession | 없음 | 원본 계산·저장, Unity 공간 표시 |
| JSON/PlacementProfile | schema 16 | schema 5 | 원본 schema 16 유지 |
| 실제 손/머리/권한 | ARKitSession | XR Hands | Unity XR/AR Foundation 공급, 실패·권한 상태 노출 |

## 구조 결정
원본 UI·상태·기하 계산은 앱 타깃의 Native/AppUI/ReachMeasure에 보존합니다. Unity 센서와 공간 표시를 네이티브 메모리 브리지로 연결합니다. 고빈도 좌표를 UserDefaults에 저장하지 않습니다. 독립 ARKitSession은 실행하지 않습니다. 기존 클라이밍 경로와 기존 측정 프리뷰 코드는 보존하고 측정 Scene에서만 새 어댑터가 기존 프리뷰를 비활성화합니다.

## 이 저장소에 적용한 변경
- 원본 SwiftUI 화면과 `ReachSession`, `ReachGeometry` 등 핵심 파일 8개를 그대로 재사용합니다. 시작, 손 선택, 기준 고정, 손 인식, 주변 확인, 동작 안내, 세 동작, 자동/수동 완료, 휴식, 재보정, 결과, 후보 확인·저장을 원본 상태 전환으로 처리합니다.
- `ContentView`는 원본의 `ReachSpace`를 Unity의 `CompositorSpace`로 여는 연결만 변경했습니다. `HandTrackingService`와 `ReachUnityRootView`가 Unity 센서 입력과 원본 공간 표시를 연결합니다.
- 실제 관절은 Unity XR Hands, 머리는 XR 카메라, 주변 면은 AR Foundation을 사용합니다. 좌표의 Z축·회전 행렬을 변환합니다. Unity가 제공하는 원본 ARKit 면 포인터에서 범위의 이동·회전을 읽어 원본의 장애물 검사 좌표를 유지합니다. 별도 ARKit 세션은 만들지 않습니다.
- 사용자 선택에 따라 `skeletonAvailable`을 `null`로 대체하지 않습니다. `ReachVisionOSNativeAccess`를 asmref로 Unity visionOS 어셈블리에 함께 컴파일해 기존 공급자 포인터만 빌립니다. `ReachUnityHandSnapshot.mm`이 같은 공급자의 최신 실제 앵커에서 손 추적, 골격 존재 여부, 손목·가운데손가락 관절의 `isTracked`, 좌표, 앵커 관측 시각을 한 번에 읽습니다. Unity 패키지 원본/PackageCache는 수정하지 않으며 추가 공급자·세션을 생성하지 않습니다.
- visionOS XR Hands의 `TryGetPose`는 가려진 관절의 추정 위치도 유효하게 돌려주므로 기기 측정에는 사용하지 않습니다. 실제 ARKit 유효 관절만 기록하고 미래 시점 예측을 요청하지 않습니다. 0.25초 이상 오래된 원본 관측도 차단합니다. 원본처럼 추적 전 상태가 아직 알려지지 않은 때만 진단값이 `nil`일 수 있습니다.
- 활성 네이티브 공급자의 `stopped` 상태를 읽어 원본의 추적 중단 실패로 전달합니다. 권한 거부, 추적 누락·복귀와 중단은 기기에서 추가 검증해야 합니다. Unity 패키지가 내부에서 소비하는 ARKit 오류 이벤트 전체와 원본의 이벤트별 대응은 아직 기기 로그로 확인하지 못했습니다.
- 원본 프로젝트, 기존 클라이밍 씬·스크립트, 기존 프리뷰는 보존합니다. 기기에서는 측정 씬에만 새 어댑터를 설치합니다. 기존 프리뷰는 Editor의 별도 모의 입력 화면으로 남습니다. Editor 화면 자체가 원본 SwiftUI와 같은 것은 아닙니다.
- 패키지 버전은 이 저장소의 visionOS **3.3.1**, Input System **1.20.1**을 유지합니다. 실제 저장소는 SDK가 Simulator였으므로 `VisionOSSdkVersion` 한 항목만 Device로 변경했습니다. 기존 `visionOS.asset` 클라이밍 프로필과 전역 씬 목록은 유지하고 별도 `ReachMeasure-visionOS.asset` 프로필을 추가했습니다.
- 후처리는 Unity의 기본 후처리(9999) 다음인 11000에서 수행합니다. 새 IL2CPP 브리지가 없는 오래된 내보내기는 거부하고, 원본 SwiftUI·색상 리소스·권한 설명·혼합 공간 설정을 매번 반영합니다.
- 측정 전용 내보내기는 시작 창부터 보여주도록 설정합니다. 클라이밍의 기본 설정과 창 크기는 유지합니다.

## 실행과 내보내기
1. 이 저장소의 `DYNO unity`를 Unity **6000.3.27f1**로 엽니다.
2. Build Profiles에서 **ReachMeasure-visionOS** 프로필을 선택하고 활성화합니다. 이 프로필은 측정 시작 씬과 런타임에 additive로 열리는 `Lv_Forest_ClimbEnvironment`를 함께 포함합니다. Editor 모의 입력은 `Tools > SuperVision > Measurement > Open Step 1 Preview`로 엽니다.
3. visionOS / Device SDK / Metal with Compositor로 **새 폴더**에 Build합니다. 후처리가 시작 창·원본 UI와 혼합 공간을 연결합니다. Xcode 생성 파일을 수동 수정하지 않습니다.
4. Xcode에서 `Unity-VisionOS.xcodeproj`를 열고 Signing Team과 Vision Pro를 선택해 실행합니다. 이미 설치된 같은 Bundle ID 앱과 Team이 다르면 설치 단계에서 충돌하므로 동일한 Team을 사용하거나 별도 Bundle ID를 사용합니다.
5. 시작 → 손 선택 → 안내 → 머리 기준 고정 → 손 인식 → 주변 공간 확인 → 세 동작 → 결과 → 후보 확인·저장을 기기에서 점검합니다.

## 검증 기록 (2026-10-28)
- 지정 저장소의 원본 핵심 파일 8개 동일성: 통과.
- 원본 상태 전환·휴식·추적 회복·공간 조건 검사: 통과.
- 기하·추적 신선도·후보·저장 관련 1,489개 검사: 통과.
- 지정 저장소 임시 복제에서 Unity Editor 컴파일·모의 입력: 통과. 별도 측정 프로필 로드/단일 씬, 기존 프리뷰 격리, 좌표·회전 변환, 네이티브 골격/관절/관측 시각 매핑, 패킷, 복귀 반경, 추적 누락 시 표시 숨김을 확인했습니다.
- Editor Quick Search에서 `ArgumentOutOfRangeException`이 함께 기록됩니다. 모의 입력 검사는 통과했으나 이 별도 Editor 오류는 해결하지 않았습니다.
- 메모리 어댑터의 관절·머리 유효성, 권한 거부, 오래된 입력 차단, 면 ID, 제어·표시 패킷: 통과.
- visionOS SwiftUI 타입 검사·네이티브 손/면 어댑터 컴파일 검사: 통과.
- Unity 6000.3.27f1 / visionOS XR 3.3.1 / **Device SDK** 최종 내보내기: 통과. 원본 UI 12개 Swift 파일, 색상, 권한 설명, 혼합 공간, 네이티브 손·면 플러그인을 포함하며 내보낸 Swift가 저장소 최신 소스와 바이트 단위로 일치합니다.
- 최종 Xcode **Release / xros / generic visionOS / CODE_SIGNING_ALLOWED=NO** 컴파일·링크: **BUILD SUCCEEDED**. 서명·설치·실행 검증은 포함하지 않습니다.
- **Vision Pro 실제 설치·추적·권한 거부/허용·혼합 공간 렌더링·실제 왕복·저장 후 재확인: 미검증.** 빌드 성공만으로 이식 완료라 판단하지 않습니다.

검사 재실행: `python3 Tests/check_reach_parity.py`. 원본 위치가 바뀌면 `REACHMEASURE_ORIGINAL`에 원본 Swift 폴더를 지정합니다. Unity 모의 검사는 임시 복제에서 `-executeMethod ReachUnityParityChecks.VerifyBatch`로 실행합니다. `ExportParityBatch`는 명시적으로 단일 측정 씬을 사용하므로 기존 씬 설정 보존을 위해 임시 복제에서만 실행합니다.

네이티브 접근 코드는 Unity Assembly Definition Reference(`ReachVisionOSAccess.asmref`)로 visionOS 3.3.1의 내부 공급자 등록 구조에 맞춥니다. 패키지 업데이트 시 이 접근 경로를 재검증해야 합니다.

## 결과 파일과 남은 검증
최종 기기용 Xcode 프로젝트: `Builds/ReachMeasure-Device-20261028/Unity-VisionOS.xcodeproj`.
원본 저장소 기준 커밋은 `7709bbe`이며 작업 시작 시 수정 파일은 없었습니다. 기존 패키지 manifest/lock, 클라이밍 프로필, 측정 씬 파일은 원본과 동일함을 확인했습니다.

기기에서는 시작 화면, 양손 선택, 고정 기준, 가림/재인식, 권한 거부·허용, 주변 면 위치, 세 동작 왕복·수동 완료·휴식·재보정, 결과/후보 공간 표시·JSON·프로필 저장을 확인해야 합니다. 공급자 오류별 중단 대응과 앱 창/몰입 공간 닫기·재진입도 포함합니다. 이 항목들은 실제 기기에서 확인하기 전까지 미검증입니다.

검증 로그: `Builds/ReachMeasure-Device-20261028/Verification/`.
시스템이 몰입 공간을 닫아 Unity 프레임이 멈추는 경우도 UIKit의 실제 공간 연결 상태로 감지하도록 연결했습니다. 프레임 지연만으로 공간이 닫혔다고 판단하지 않습니다. 실제 기기에서 공간 닫기/재진입 검증은 남아 있습니다.
