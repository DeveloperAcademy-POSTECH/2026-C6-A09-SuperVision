# ReachMeasure — Window 구조 검토·실제 UI 미리보기·자동 완료 재현

대상: `feat/#32-reach-measurement-flow`, 현재 HEAD `6bfcd28`(#30 정책 포함). **이번 분석용 QA 추가로 production Native/Unity 코드는 변경하지 않았다.** Commit/Push하지 않았다.

핵심 결과:

- 안내·결과는 이미 SwiftUI Window다. **2D Window UI와 원시 손 추적의 실행 공간은 별개**다. 현재 API를 그대로 쓰면서 Shared Space의 Window만 남기는 전환은 불가능하다. Window UI + 투명한 mixed Full Space 유지 방향은 검토 가능하다.
- production `ContentView`와 측정/저장 소스를 실제 visionOS Simulator QA 앱으로 컴파일해 **약 95.80초 실제 렌더링 영상**을 녹화했다. **합성 손/머리 입력이며 Unity 플레이어 실행 영상은 아니다.** 별도 UI 모형/애니메이션을 앱 영상으로 대체하지 않았다.
- 정상 모의 왕복으로 양팔 6동작 **전부 automaticRoundTrip**, 완료 요청/쓰기 6회, 최종 Workspace build 1회, 최종 saved를 확인했다.
- 기존 내장 demo의 **출발점 오프셋 버그(FAIL)**와 주변 면 관측/체류/누락/시간 간격에 따른 자동 판정 중단을 재현했다. **실제 환자 사용 중 원인은 아직 NOT TESTED**이며 모의 입력 재현과 동일하다고 단정하지 않는다.

## 1. 현재 실제 측정 UI 흐름

`Native/AppUI/ReachMeasure/ContentView.swift`:

1. welcome의 시작하기 → setup의 **환측** 선택(먼저 측정할 손 선택과 다름).
2. 계속 → `start(demo:false)` → `measurement.begin`(새 session/attempt) → `setMeasuring(true)` → 기존 Unity 공간을 재사용하거나 `openSpace(id:"CompositorSpace")`.
3. positioning에서 머리 기준 고정(실제 사용자는 '여기서 시작'). 이 기준은 양팔 동안 고정한다.
4. checking 손 확인 → spaceChecking 주변 면 확인 → calibrating 동작 영상/출발점 선택 → movementPreview 약 3초 준비 → measuring.
5. 왼팔 horizontalSweep → frontalArc → sagittalArc, 이어서 오른팔 동일 순서. 각 왕복 자동 완료 또는 기존 수동 완료.
6. 1~5번째 checkpoint, 6번째 final Workspace 계산/저장 → results의 양팔 선택/3D 결과 확인. 공간 종료 때 오른팔을 새로 시작하지 않는 #30 정책 유지.
7. 재실행한 미완료 기록은 조회 전용. 새 측정과 과거 raw/frame을 합치지 않는다.

현재 실측 UI에는 명시적 출발점 준비 버튼이 있고, measuring에도 정적 `MovementSketch`가 있다. 이 작업에서 흐름/그림/준비 방식은 바꾸지 않았다. QA autoplay는 원래 demo의 자동 기준/준비 동작을 사용하므로 실제 사용자의 버튼 제스처를 검증한 영상이 아니다.

### 생성·종료·소유 관계

| 위치 | 현재 책임 / 의존성 |
| --- | --- |
| Unity visionOS 생성 `UnityMetalMainApp` / `UnityCompositorSpace` | Unity 앱 entry/`CompositorSpace`/CompositorLayer/XR session. export 산출물이며 유지할 수정의 원본은 postprocessor |
| `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | Native Swift 동기화, rehab-settings WindowGroup → ReachUnityRootView, Compositor mixed/full binding, 권한 설명 문자열 |
| `ReachMeasurementImmersion.setMeasuring` | `RC.Measurement.mixedSpace` AppStorage 요청. 측정 중 passthrough mixed를 요청하며 앱 전체가 영구적으로 Window-only가 되는 것은 아님 |
| `ReachUnityRootView` / private `ReachUnityCoordinator.activate` | 일반 SwiftUI 창의 onAppear에서 singleton lifecycle 시작. 창 이동/닫기와 runner 소유권 분리. spaceIsOpen일 때만 센서 runner 실행 |
| lifecycle의 scene/immersiveReady 검사 | 공간 종료 감지 → `session.spaceClosed`; completed/failed → runner cancel/await → completeArmOrSession → 최종/중단 flush 후 공간 dismiss |
| `ReachUnityPlatformBridge` | Unity XR loader/hand subsystem, native provider handles, head Camera/XRNode.Head, ARPlaneManager, 약 30Hz 센서 packet/Unity 3D markers |
| `ReachVisionOSNativeAccess` / `ReachUnityHandSnapshot.mm` | **Unity 소유** native hand provider를 빌려 C ARKit anchor/관절/원본 timestamp 읽기. 별도 ARKitSession 생성 안 함 |
| Swift `HandTrackingService` | packet의 freshness/provider/골격/손목/너클/head/권한/면을 해석; 두 관절 중점이 손바닥 proxy |

## 2. Window 기반 전환의 기술적 가능성과 제약

확인 기준: 현재 프로젝트 Unity 6000.3 계열, XR Hands 1.7.3, visionOS package 3.3.1, 설치 SDK/Simulator visionOS 26.5. 아래는 실제 기기 검증이 아니라 코드와 공식 API 조건 검토다.

- **가능:** WindowGroup에 안내·상태·결과를 두고, 실제 손 움직임은 raw joint/head/plane 데이터로 측정한다. 현재도 UI의 대부분은 Window다. 월드 공/가이드 표시를 최소화할지, 화면상 피드백으로 바꿀지는 UI 설계 범위다.
- **제약:** Apple은 원시 ARKit 손/공간 데이터를 Full Space에서 제공한다. Shared Space의 일반 Window에서 쓰는 시스템 pinch/drag 입력은 연속 손목·너클 관절 좌표를 대체하지 못한다. 권한 설명/허용만 추가해 이 제한을 풀 수 없다. [Apple: ARKit 데이터 접근](https://developer.apple.com/documentation/visionos/setting-up-access-to-arkit-data), [Apple WWDC: 공간별 입력](https://developer.apple.com/videos/play/wwdc2024/10094/).
- **용어 구분:** Full Space(앱의 전용 실행 공간)와 immersionStyle.full(주변을 가리는 표현)은 다르다. Full Space에서도 `.mixed`로 주변을 볼 수 있고 Window UI를 함께 쓸 수 있다. 따라서 '물리 공간을 보며 2D 창으로 안내'라는 UX가 곧 'ImmersiveSpace API 제거'를 뜻하지 않는다. [Apple HIG](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences).
- 머리 pose는 현재 Unity XRNode.Head/Camera에서 얻는다. Shared Space의 일반 앱은 원시 머리 방향/손 추적 접근에도 제한이 있어 현재 head-frozen 측정 의미를 그대로 재현한다고 가정할 수 없다. [Apple Vision Pro 개인정보 설명](https://www.apple.com/privacy/docs/Apple_Vision_Pro_Privacy_Overview.pdf).

### 단순 UI 변경과 아키텍처 변경 구분

| 범위 | 가능한 변경 / 필요한 검토 |
| --- | --- |
| UI | 이미 있는 ContentView의 안내/상태/결과 배치, Window 크기/정보량, 정적 그림/영상/출발점 안내 개선 |
| 추적/수명 | session.spaceIsOpen gate, Unity XR session과 공급자 소유권, App background/scene 종료, 창 닫아도 추적할 조건, 정상 stop/save 순서 |
| 월드 렌더링 | start/palm/return-region/trail을 Unity가 그리는 구조. Window만 보이게 할 때 어떤 표시를 계속 월드에 둘지 결정 필요 |
| 권한/데이터 | NSHandsTrackingUsageDescription/NSWorldSensingUsageDescription + 실제 공급자 허가/실행 상태. 상태 true와 실제 유효 sourceTime/관절/면은 별도 확인 |
| 좌표 | 손/머리 변환·고정 기준 유지. Scene을 바꾸면서 기존 raw 의미나 #30의 새 세션 분리 정책을 바꾸면 안 됨 |

권장 검토 방향: **Window UI + 최소 mixed Full Space**에서 현재 추적을 유지하는 요구를 먼저 확정한다. Shared Space-only가 필수라면 현재 API/측정 정의를 유지한 단순 화면 변경으로는 해결되지 않는다. 이번에는 어느 쪽 전환도 구현하지 않았고 Immersive Space를 제거하지 않았다.

## 3. Vision Pro 없이 실행 가능한 미리보기 방법

### A. 기존 Unity Editor Preview — 실행 확인, Native UI와 다름

`Tools > SuperVision > Measurement > Open Step 1 Preview` → Play.

- `ReachPalmSource`: Editor에서 WASD/QE로 모의 손 이동, T로 누락, Space 기록, N 수동 완료, Tab 손 전환, Backspace 초기화.
- C# `ReachMovementFlow`/`ReachRoundTripDetector`/LineRenderer/OnGUI 기반 Preview다. SwiftUI 화면·Swift bilateral coordinator를 실행하는 방식이 아니다.
- Preview report schema5와 실제 Native raw schema1/report16/Workspace 출력은 다르다. Editor 모의 hand 기능을 제품 전체 여섯 동작·저장 검증으로 간주하지 않는다.
- 격리된 Unity 프로젝트의 `ReachMeasurementVerification.VerifyPlayBatch` 실행: 손 입력/정지·누락/궤적 단절/이상치/수동·자동 왕복/관측 범위 검사가 VERIFIED, 프로세스 exit 0. 단, Unity QuickSearch startup의 `ArgumentOutOfRangeException`과 licensing token 경고가 별도로 있었다. 측정 assertion 스택의 오류는 아니며, Editor 전체 환경이 무경고라는 뜻은 아니다.

### B. visionOS Simulator 실제 SwiftUI QA 앱 — 이번에 구성·녹화

`Tests/ReachFlowPreview`의 build/run/check 도구와 README를 추가했다. 이 Mac에 설치된 visionOS 26.5 Simulator에서 실행했다.

- 원본 ContentView/RegionView/영상·색 에셋과 실제 Session/Coordinator/Store/Builder를 컴파일한다.
- **테스트 전용** PreviewApp/합성 손·머리·관절·면, fake Unity transport, 투명한 RealityKit mixed QA 공간을 사용한다. Unity compositor/3D marker/실제 ARKit provider는 포함하지 않는다.
- 임시 컴파일 사본에서만 UnityFramework import 제거, tick 접근/clock setter, opt-in autoplay를 연결한다. production 파일은 수정하지 않는다. 자동 완료 기준은 그대로다.
- 저장은 별도 bundle `com.supervision.ReachFlowPreviewQA`의 `Documents/SyntheticPreviewRecords`. 실제 앱의 ReachMeasurements 폴더나 과거 환자 기록과 섞지 않는다. JSON isSynthetic/report.isDemo=true, 화면 상단 QA 배너와 원본 시뮬레이션 라벨이 유지된다.
- welcome→환측 선택 화면→머리 기준→손/주변 확인→왼팔3→오른팔3→3D 결과가 실제 SwiftUI 상태 전환으로 표시된다. 여섯 동작 완료를 수동 호출하거나 렌더링용 별도 UI 모형으로 대체하지 않았다.
- 체크아웃 변경에 대비해 `--ref <commit>`로 소스를 읽기만 해 고정할 수 있다. 현재 #32에는 #30 커밋이 통합되어 기본 작업 트리 실행도 통과했다. 녹화에 사용한 16개 Swift source SHA는 통합된 현재 파일과 일치한다.

실행 예시는 `Tests/ReachFlowPreview/README.md`. Simulator의 자체 조작 제스처를 실제 관절 센서 공급자로 가정하지 않고 명시적인 합성 입력을 사용한다. 설치된 runtime에서 UI/흐름의 실행 가능성을 확인했을 뿐, Simulator ARKit 데이터가 실제 기기와 같다는 검증은 아니다.

## 4. 실제 앱 화면 녹화 결과

**PASS — 실제 Simulator QA 앱 렌더링 녹화. Unity export/헤드셋 실측 영상은 아님.**

- 원본: `/private/tmp/ReachFlowRecording/reach-flow-simulator.mp4`, 3840×2160, 95.8017초. `simctl io recordVideo`로 캡처했다.
- 보기용 동일 내용 1080p:
  `/Users/ds/Documents/ChatGPT/C6(클라이밍)/ReachFlowPreview-2026-11-01/reach-flow-simulator-1080p.mp4`
- 같은 폴더: welcome/selection/reference/left-measuring/right-measuring/result.png, preview-trace.json, preview-result.json, source-manifest.json, video-metadata.json.
- 실제 원본 영상에서 프레임을 추출해 화면을 확인했다. 1080p 버전은 AVFoundation 리사이즈/재인코딩이며 합성 프레임을 새로 만든 것이 아니다. 방 배경은 Simulator 환경이다.
- 완료 증거: automaticReasons 6개 전부 automaticRoundTrip, leftRoutes=3/rightRoutes=3, requests=6/writes=6, workspaceBuilds=1, saved=true, simulated=true, unityPlayer=false.

QA의 머리/손 선택·준비 일부는 스크립트와 원본 demo 자동 gate로 진행한다. 실제 사용자의 시선/핀치/버튼 조작의 접근성·권한·기기 UX, 그리고 원본 Unity 씬의 공·궤적 렌더링은 이 영상에서 검증하지 않았다.

## 5. 자동 완료 테스트 결과와 실패 원인

### 기존 조건(변경 없음)

- 실제 입력 tick 약 33ms; raw는 측정 중 유효/제외 프레임 기록. **Detector 호출은 record의 0.09초 샘플 gate 뒤**이므로 raw 30Hz가 곧 detector 30Hz라는 의미는 아니다(규칙적 33ms tick이면 약 10Hz).
- 준비에서 고정한 blue start를 prime. detector에 첫 실제 관측이 들어간 때부터 최소 3초.
- 최근 3개 거리 중 최소값으로 peak를 지지. returnRadius=clamp(peak×0.2, 5cm, 8cm), peak≥radius+2cm이어야 excursion.
- 실제 복귀 이동 누적 ≥min(2.5cm, peak×0.3) 및 현재 거리<peak×0.7이 있어야 returnObserved.
- 최근 3개가 모두 출발 영역 안이고 0.6초 체류 + 최소 3초가 충족돼야 완료.
- 누락/휴식/무효 좌표/관측 간격>0.4초는 연속성/return/dwell을 끊는다. `guideObstructed`도 record에서 invalidateContinuity 후 즉시 false.
- 자동 완료 마지막 raw tick이 저장된 뒤 completeMovement→콜백→checkpoint/final. 수동 완료 fallback도 그대로.

### 실행 결과

`check_automatic_completion.py`: **33개 검증 PASS, assertion FAIL 0**. 여기서 알려진 고장 재현의 PASS는 '그 고장이 재현됨'이라는 뜻이다. 제품 내장 demo가 고쳐졌다는 뜻이 아니다.

| 입력/확인 | 결과 | 의미 |
| --- | --- | --- |
| 양팔 6개 정상 왕복 | PASS | 전부 automaticRoundTrip, checkpoint/final와 다음 route/팔까지 전환 |
| 20초 정지 / 2.5cm 흔들림 | PASS | excursion 없으면 완료 안 됨 |
| 최소 3초 전후 | PASS | 3초 전 안 됨, 이후 이미 성립한 복귀/체류 조건으로 완료 |
| 연속 유효 왕복이지만 짧은 체류 | PASS | 좌표 점프 없이도 영역 내 0.6초가 안 되면 완료 안 됨 |
| 손 누락/휴식 후 시작점에 재등장·정지 | PASS | 정지만으로 오완료 안 됨; 새 유효 왕복 후 완료 |
| 머리 pose 누락 / 급격한 좌표 이동 | PASS | 제외/연속성 단절, 오완료 방지 |
| 0.5초 간격 관측 | PASS(차단 재현) | 0.4초 시간 gate로 왕복 지지 관측이 연결되지 않음 |
| 주변 면이 사라진 뒤 정상 손 왕복 | PASS(차단 재현) | guideObstructed=true, raw excluded, detector reset 반복 |
| 면 관측 복구 + 새로운 정상 왕복 | PASS | 이후 자동 완료 가능 |
| 기존 run demo 수식 3개 route | **제품 demo FAIL 재현** | 끝점이 blue start에서 수평/정면 0.4m, 시상 0.45m 떨어짐 |

### 원인 구분 / 수정 제안(미적용)

1. **모의 입력 버그 — 확정:** `ReachSession.run`의 기존 demo는 `initialHandWorld + scaled(roundTripPoint(t))`를 쓴다. illustration의 시작/끝 벡터 자체가 0이 아니므로 fixed movementStart와 일치하지 않는다. 실제 환자 입력은 이 demo 분기를 거치지 않아 이 사실만으로 실측 원인이라 단정할 수 없다. QA-only 입력은 `(roundTripPoint(t)-roundTripPoint(0))`를 movementStart에 더해 올바르게 왕복시켰다. production demo 수정은 다음 구현 단계다.
2. **환경 gate — 확정 차단 경로, 환자 원인 여부 NOT TESTED:** plane 미관측/근접 충돌은 손이 정상이어도 자동 판정을 reset한다. 코드의 'advisory' 주석/화면 경고와 실제 완료 차단의 의미를 정책적으로 확인할 필요가 있다. 경고만 유지할지 차단할지 임의 변경하지 않았다.
3. **추적/타이밍 — 재현 가능, 실기기 NOT TESTED:** 원본 sourceAge/수신 age/머리 유효성/관절 flags가 없거나 오래되면 누락으로 처리된다. UI가 버벅이거나 poll이 0.4초 이상 벌어지면 detector 연결이 깨진다. 이번 테스트는 실제 기기가 그런 상태라는 증거가 아니다.
4. **운동 크기/체류/재진입 — 현재 기준의 정상 거부:** 충분히 이탈하지 않음, blue 영역 밖 복귀, 체류 부족, 누락 후 바로 시작점으로 나타남은 자동 완료 대상이 아니다. 불편하다는 이유로 숫자를 낮추지 않았다.
5. **UI/저장 연결 — 합성 경로 PASS:** 6개 자동 reason/저장/최종 결과 표시를 확인했으므로 이 입력에서는 route callback/저장/UI 전환이 끊기지 않는다. 실제 Unity/OS lifecycle의 종료 경합과 marker가 손과 맞는지는 NOT TESTED다.

실기기 원인 확정에 필요한 로그: phase/route, sourceTime·age/관절·head flags, environmentHasObservation/guideObstructed, blue-start와 palm 거리, peak/radius/excursion/return/dwell, 실제 detector 호출 간격, 완료 reason/저장 request. 현재 모든 내부 값이 로그로 출력되는 것은 아니다. 다음 단계에서 DEBUG 관측 도구를 추가하고 재현해야 하며 이번에 기기 로그를 확보했다고 주장하지 않는다.

## 6. 다음 구현 단계 및 수정이 필요한 파일

| 우선 | 다음 작업 | 파일 / 조건 |
| --- | --- | --- |
| 1 | 실제 사용의 자동 완료 실패를 위 지표로 재현 | `ReachSession`/`RoundTripDetector`의 DEBUG 진단, `HandTrackingService`, C# bridge의 실제 source·plane 상태. 판정 숫자 변경 없이 관측 |
| 2 | 내장 demo 입력의 기준점 offset 수정 및 재검증 | `ReachSession.run`의 demo 분기만. 이번 QA의 정상 입력을 회귀 예제로 재사용 |
| 3 | 환경 경고가 자동 완료도 차단해야 하는지 합의 | `ReachSession.tick/record`, `ContentView`의 경고 표현, `ReachEnvironment`. 현 기준을 몰래 완화하지 않음 |
| 4 | Window UX의 정확한 공간 요구 확정 | `ContentView`, `ReachUnityRootView`, `ReachMeasurementImmersion`, postprocessor, Unity bridge. Window+mixed Full Space인지 Shared Space-only인지 구분 |
| 5 | 생명주기/3D 표시/트래킹 owner 최소 분리 설계 | Unity Compositor/AR provider 소유권을 중복 생성하지 않도록. #30의 닫힌 공간 중단·저장/새 세션 정책 유지 |
| 6 | 실제 기기 검증 | 정상/정지/체류/누락/휴식/plane 누락/경계 저장/권한/Window 이동/space 종료, 실제 좌표·렌더링. 전부 NOT TESTED |

이번 변경 파일은 `Tests/ReachFlowPreview/*`, 본 문서 및 작은 evidence JSON뿐이다. 현재 #32에 #30 내용이 포함된 것을 확인했으며 Native/Unity 코드가 녹화 기준과 동일함을 해시로 검증했다. 녹화/스크린샷/빌드 산출물은 Git에 넣지 않고 별도 출력 폴더에 보관한다.
