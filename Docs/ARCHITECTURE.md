# 아키텍처

### 계획된 앱 플로우 (미구현)

```text
준비
→ 손 도달 범위 측정
→ 난이도 선택
→ 클라이밍(Fade + Scroll 섹션 전환)
→ 결과 보고서
```


### 현재 구현된 POC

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
   XRHand IndexTip         손/홀드 worldPosition + 판정 파라미터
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


## 2. 현재 소스 경로 (실제 Unity ZIP 기준)

| 담당 | Git에서 수정할 파일 | 책임 |
|---|---|---|
| Unity 손 추적 | `UnityProject/Assets/Scripts/HandPoseFollower.cs` | XR Hands, IndexTip 좌표, IsTracked, Editor 키보드 모의 손 |
| Unity 홀드 진행 | `UnityProject/Assets/Scripts/SwiftReachCourse.cs` | 홀드 위치·반경·유지시간 전달, HoldCompleted 이벤트, 모의 홀드 주입 |
| Unity 3D 연출 | `UnityProject/Assets/Scripts/ClimbingPresentationController.cs` | 현재 FadeSections / DownScroll / RotatingSphere 독립 POC |
| Scene 명령·결과 | `UnityProject/Assets/Scripts/RehabBridgeProbe.cs` | SwiftUI 코스 명령 폴링, Scene 로드, 완료 이벤트 전송 |
| XR 상태 유지 | `UnityProject/Assets/Scripts/PersistentXRRoot.cs` | 첫 Scene의 XR Origin·AR Session 등의 DontDestroyOnLoad |
| Unity ↔ Swift 호출 | `UnityProject/Assets/Scripts/NativeGestureBridge.cs` | `RC_Ping`, `RC_EvaluateReach` C ABI 연결 및 Editor 폴백 |
| Swift 판정 | `UnityProject/Assets/Plugins/Native/GestureReachPlugin.swift` | 핑, 거리·체류 시간 판정, 설정 창 열기 요청 |
| Swift 통합 브리지 | `UnityProject/Assets/Plugins/Native/RehabBridgeProbePlugin.swift` | 코스·디버그 명령 수신, 결과·source/sequence 게시 |
| SwiftUI 화면 | `Native/AppUI/RehabBridgeProbeViews.swift` | 설정/결과 Window (Git 원본, Unity ZIP에는 미포함) |
| 새 Swift 계산 | `Native/SwiftCore/*.swift` | 향후 계산 모듈 추가 위치, v2가 UnityFramework에 자동 등록 |
| Xcode 자동화 | `UnityProject/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | Unity 빌드 후 Swift 파일/WindowGroup 자동 등록 |

## 3. Scene 및 XR 생명주기

| Scene | 상태 | 설명 |
|---|---|---|
| `Level_Fade.unity` | 현재 사용 | FadeSections / 초기 XR 리그 포함 |
| `Level_Scroll.unity` | 현재 사용 | DownScroll 연출 |
| `Level_Sphere.unity` | 현재 사용 | RotatingSphere 연출 |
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
