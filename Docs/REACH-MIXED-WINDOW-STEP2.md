# Issue #32 Step 2 — Full Space + Mixed Immersion + SwiftUI Window

작성일: 2026-11-01. 브랜치: `feat/#32-reach-measurement-flow`.

첫 작업은 `53613e7` (`[feat] 도달 가능 범위 측정의 자동 완료 오류 진단 및 수정`)로 커밋했다. Push하지 않았다. 아래 변경은 그 커밋 이후의 **두 번째 작업이며 미커밋**이다.

## 1. 변경 파일와 동작

| 파일 | 수정 |
| --- | --- |
| `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | 측정 전용 export의 `UISceneInitialImmersionStyle`을 `UIImmersionStyleMixed`, `VisionOSImmersionStyle` 기본값을 `.mixed`, `VisionOSUpperLimbVisibility`를 `.visible`로 통일. Unity 설정 선언이 바뀌면 명시적으로 실패. 기존 CompositorSpace/Window 등록/측정 flag binding은 유지 |
| `DYNO unity/Assets/Scenes/ReachMeasurement_Preview.unity` | skybox 해제, 카메라를 RGBA 0의 solid clear로 설정, Global Volume 비활성화. XR/AR rig·tracking camera·pose driver·기준점·measurement source 참조 유지 |
| `DYNO unity/Assets/Editor/ReachMeasurementSetup.cs` | Scene 생성뿐 아니라 기존 측정 Scene을 여는 경우에도 동일한 표시 설정을 적용. 측정 Scene 내 Volume과 카메라 postprocessing 비활성화, skybox/fog 제거. 다른 클라이밍 Scene에는 적용하지 않음 |
| `DYNO unity/Assets/Scripts/ReachMeasurement/ReachUnityPlatformBridge.cs` | 현재 손 점을 초록 계열로 표시. 손과 겹치는 target 점 숨김, 측정 중 궤적/가이드 장식 pool 생성·표시 중단. 파란 출발점과 반투명 복귀 영역 및 실제 손 위치 점 유지. 센서 packet/좌표 변환/공급자 코드는 수정하지 않음 |
| `DYNO unity/Assets/Editor/ReachUnityParityChecks.cs` | 투명 카메라/skybox/후처리·최소 가이드·좌표 보존 검증 추가. 측정 export mixed 설정, 실제 손 표시, Window 재사용, 반복 적용, 클라이밍 full/손 표시 설정 보존 검증 |
| `Tests/check_reach_mixed_export.py` | 실제 생성된 Xcode export의 Window/mixed/손 표시/권한 및 Native 원본 동기화 18개 검증. 경로는 실행 인자와 저장소 위치 사용. 읽기 전용이며 기기 실행 검증을 주장하지 않음 |

이 문서와 `Docs/REACH-MIXED-WINDOW-STEP2-EVIDENCE.json`도 두 번째 변경에 포함한다. 기존 Window 사전 검토 문서 두 개는 보존했으며 이번 작업에서 수정하거나 커밋하지 않았다.

## 2. 왜 필요한가

기존 UI는 이미 SwiftUI Window였다. 그러나 측정 전용 export 후처리가 `.full` 기본값을 만들고, 실제 측정 시작 flag만 `.mixed`를 요청하는 구조였다. Scene에는 skybox와 Global Volume도 남아 있었다. 이번에는 측정 전용 export의 기본 표현부터 mixed로 맞추어 reset/초기화 시에도 불필요한 full 기본값으로 돌아가지 않게 했다.

현재 목적은 Full Space 제거가 아니다. 기존 `CompositorSpace`를 계속 열고, 실제 방을 보여주는 mixed 표현 안에서 최소 가이드만 그린다. 투명 배경은 사용자의 방이 실제 기기에서 반드시 올바르게 합성된다는 증거가 아니며, 기기 검증이 필요하다. [Apple mixed 설명](https://developer.apple.com/documentation/swiftui/immersionstyle/mixed), [Metal mixed의 clear color 설명](https://developer.apple.com/videos/play/wwdc2024/10092/).

## 3. 유지한 구조

```mermaid
flowchart LR
  W[SwiftUI 2D Window / 기존 ReachUnityRootView] --> C[기존 CompositorSpace / Full Space + Mixed]
  C --> U[Unity 소유 XR Loader / ARKit 공급자]
  U --> H[손 관절·머리·주변 면 관측]
  H --> T[기존 packet / HandTrackingService]
  T --> S[기존 ReachSession / 고정 머리 좌표계]
  S --> P[기존 Checkpoint·Final 저장]
  S --> G[최소 월드 표시 / 손·출발점·복귀 영역]
```

- Unity XR loader, AR session/hand provider/plane manager 소유권과 실행 주기를 그대로 사용한다. 별도 ARKitSession이나 경쟁하는 ImmersiveSpace를 만들지 않는다.
- 손 좌표·head pose·native skeleton flag/source age·정규화/반사 좌표 변환·Window/space lifecycle 연결은 그대로다.
- 표시만 줄이기 위해 Bridge 컴포넌트나 XR rig를 끄지 않는다. World display packet의 기존 필드도 유지하므로 Swift/Unity JSON 인터페이스 변경이 없다.
- SwiftUI 안내/진행/휴식/수동 완료/저장 오류/결과 뷰를 변경하지 않았다. 측정 Window를 Shared Space-only 추적으로 바꾸지 않았다.
- 카메라/Volume 설정은 측정 Scene에만, mixed/손 표시 기본값은 **측정 전용 Scene 하나를 export하는 조건**에만 적용한다. 클라이밍 전용 export에는 기존 설정이 유지됨을 fixture에서 확인했다.
- 동일 앱에 클라이밍과 측정 Scene을 함께 넣는 다른 profile은 기존 동적 측정 flag를 사용한다. 이번 ‘측정 전용 기본 mixed’ 변경을 모든 profile에 확장한 것은 아니다.

## 4. 검증 결과

| 검사 | 결과 | 의미/한계 |
| --- | --- | --- |
| 첫 커밋 전 자동 완료 회귀 | PASS 58/58 | 지정 메시지 커밋 생성 전 재실행 |
| 첫 커밋 전 #30 저장 회귀 | PASS 10개 시나리오 그룹 | 저장 오류/재시도/순서/legacy 호환 |
| 두 번째 작업 후 자동 완료 회귀 | PASS 58/58 | 양팔 순서/6개 automaticRoundTrip, 중간 계산 없음, 최종 계산 1회 |
| 두 번째 작업 후 #30 저장 회귀 | PASS 10개 시나리오 그룹 | 기존 raw/Checkpoint/Final/오류 보존 |
| Unity 6000.3.27f1 Editor C# 컴파일·Play 검사 | PASS exit 0 | 최소 표시/반경, 표시 손실, legacy 격리, native flag/좌표/source age 합성 입력, tracking transform 보존 |
| 후처리 fixture | PASS exit 0 | mixed 초기값/손 visible, 기존 Window, 중복 등록 방지, stale export 거부, 클라이밍 설정 보존 |
| 새 Unity visionOS Device export | PASS exit 0 | 새 C# 렌더 코드를 IL2CPP로 변환한 새 export 생성. 과거 GameAssembly에 Swift만 덧씌운 검증이 아님 |
| 생성 Xcode export 검사 | PASS 18/18 | 실제 Info.plist·설정·Compositor·Window·Native 동기화 |
| Xcode Release/xros unsigned build | PASS / BUILD SUCCEEDED | 서명/기기 설치·실행은 별도 |
| Vision Pro 실제 방/손/권한/정확도 | NOT TESTED | 아래 수동 확인 필요 |

검증은 실제 저장소의 Assets/Packages/ProjectSettings/Native를 **격리된 `/private/tmp/C6-RequestedRepo-Verification` 사본에 동기화**하여 수행했다. Unity가 Scene을 다시 직렬화하며 `markerMaterial` 필드 순서만 바뀐 차이는 의미가 동일하며 원본에 불필요한 재직렬화를 반영하지 않았다. 실제 개발 체크아웃의 Library/프로젝트 설정/기존 Builds 폴더를 덮어쓰지 않았다.

경고: Unity 시작 시 기존 QuickSearch `SearchDatabase`의 `ArgumentOutOfRangeException`이 발생했으나 C# 검사/새 export는 exit 0으로 완료됐다. 기기 추적 오류로 해석하지 않는다. Xcode에는 UnityFramework umbrella header, Unity의 Selector/Void 문법, AppIntents 메타데이터 생략, GameAssembly 스크립트 출력 미지정 경고가 남았다. 빌드는 성공했으며 세부 사항은 실행 로그에 기록한다.

## 5. 첫 커밋에 대한 영향

`53613e7` 이후 `Native/AppUI` 전체, 특히 `ReachSession.swift`, `ReachGeometry.swift`, `ReachMeasurementCoordinator.swift`, `ReachWorkspaceStore.swift`, `HandTrackingService.swift`, `ReachUnityRootView.swift`, `ContentView.swift`는 변경하지 않았다. Unity Reader/DTO도 변경하지 않았다.

따라서 다음 규칙은 그대로다.

- 왼팔→오른팔, 각 수평/정면 호/시상 동작.
- 기존 준비 버튼, 출발점 고정, 왕복 이탈·복귀·체류/최소 시간 조건.
- 약 30Hz 추적/raw 기록, 비측정 이벤트, 동작 완료 Checkpoint, 여섯 동작 후 Workspace 계산/Final.
- 새 측정의 새 session/attempt/frame 및 과거 기록 조회 분리, 저장 실패 데이터 유지/재시도.
- 첫 작업의 데모 출발점 보정과 환경 차단 tick 연속성 처리.

표시를 줄여도 기존 환경 미관측 자동 판정 차단은 유지된다. 이번 작업이 실제 환자의 추적 누락이나 자동 완료 실패 원인까지 해결했다고 주장하지 않는다.

## 6. 재내보내기 및 검증 실행

표준 측정 profile 또는 `ReachMeasurement_Preview`만 활성화한 상태에서 Unity Build를 수행하면 Scene·C#·후처리 설정이 다시 적용된다. **이번 변경에는 C# bridge 수정이 있으므로 기존 Xcode에 Swift 동기화만 수행해서는 새 렌더링이 반영되지 않는다. Unity 재빌드/export가 필요하다.** 생성된 Xcode만 수작업으로 고치는 방식으로 구현하지 않았다.

저장소 루트에서:

```sh
python3 Tests/check_reach_mixed_export.py --export <새-Xcode-export-경로>
python3 Tests/ReachFlowPreview/check_automatic_completion.py --output <비어있는-새-검증-폴더>
python3 Tests/check_reach_data_flow.py
```

Unity batch 검증은 격리 프로젝트에 `-batchmode -nographics -buildTarget VisionOS -executeMethod ReachUnityParityChecks.VerifyBatch`를 사용했다. 새 export는 `C6_PARITY_EXPORT=<새-출력-경로>`와 `ReachUnityParityChecks.ExportParityBatch`를 사용한다. 기존 디렉터리를 재사용하지 않는다.

Xcode 빌드 예:

```sh
xcodebuild -project <export>/Unity-VisionOS.xcodeproj -scheme Unity-VisionOS \
  -configuration Release -sdk xros -destination 'generic/platform=visionOS' \
  -derivedDataPath <별도-DerivedData> CODE_SIGNING_ALLOWED=NO build
```

이번 검증 export: `/private/tmp/Reach32-Mixed-Export`. 이는 임시 테스트 산출물이며 커밋 대상이 아니다. 실제 설치는 Xcode에서 올바른 Team/Bundle ID를 선택하고 Vision Pro에 서명해 실행해야 한다.

## 7. Vision Pro 수동 확인 — 모두 NOT TESTED

| 목적 | 절차/예상 결과 | 실패 시 기록 |
| --- | --- | --- |
| 시작/재진입 | 새 export 설치, Window에서 측정 시작/종료/다시 시작. 방이 보이고 기존 2D Window가 유지돼야 함 | 시각적 full 전환/검은 배경/Window 유실, immersion/scene lifecycle 로그 |
| 실제 손과 최소 가이드 | 손을 움직여 실제 손과 현재 손 점·파란 출발점·반투명 복귀 영역 확인 | 가림/불투명 영역/가이드 위치·크기 불일치, 기기 캡처 |
| 실제 공급자 | 권한 허용/거부/재허용, wrist/knuckle/head와 source age 확인 | provider 대기/관절 손실/환경 관측 부족, `[ReachAuto]` 로그 |
| 좌표/완료 | 왼팔 3개 후 같은 머리 기준으로 오른팔 3개 왕복 | 드리프트/축 반전/복귀 판정 실패, frameID와 완료 이유 |
| 공간 종료·휴식 | 휴식/손실/공간 종료, 특히 왼팔 마지막 동작 직후 종료 | 닫힌 공간의 오른팔 시작/미저장 유실, raw/state/current |
| 결과/저장 | 최종 결과 Window와 저장 성공/실패 재시도 확인 | Final 누락·중간본 오인·오류 은폐, 해당 attempt 파일 |

Editor/fixture/export/컴파일 통과를 실제 ARKit 공급자 실행이나 passthrough 품질 검증 완료로 간주하지 않는다. 실제 Vision Pro 테스트는 이번에 수행하지 않았다.

## 8. 제안 커밋 메시지

```text
[feat] Mixed 공간과 Window 기반 측정 환경 정리
```

두 번째 작업은 구현·검증까지만 수행했다. Commit·Push·Merge하지 않았으며 사용자 검토를 기다린다.

[검증 로그와 결과 폴더](</Users/ds/Documents/ChatGPT/C6(클라이밍)/Reach32-Mixed-Step2-2026-11-01>) · [새 Xcode 프로젝트](/private/tmp/Reach32-Mixed-Export/Unity-VisionOS.xcodeproj).
