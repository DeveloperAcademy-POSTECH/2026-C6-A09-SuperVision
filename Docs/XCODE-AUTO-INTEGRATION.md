# visionOS Xcode 자동 통합 — Postprocessor

> 실제 Unity 파일: `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs`.

## 1. 자동화하는 것과 자동화하지 않는 것

| Git 원본 경로 | 처리 | Xcode 타깃 |
|---|---|---|
| `Native/AppUI/**/*.swift` | 빌드 후 전체 검색·복사·등록 | `Unity-VisionOS` |
| `Native/SwiftCore/**/*.swift` | 빌드 후 전체 검색·복사·등록 | `UnityFramework` |
| `DYNO unity/Assets/Plugins/Native/*.swift` | Unity Plugin Importer가 처리 | `UnityFramework` (타깃 확인 필요) |
| `Native/Integration/UnityMetalMainApp_body_snippet.txt` | 참고 문서일 뿐 컴파일하지 않음 | 해당 없음 |

`RehabBridgeProbeViews.swift` 파일은 **필수**입니다. `Native/AppUI`의 다른 Swift 파일은 하위 폴더까지 자동 검색합니다. `Native/SwiftCore`가 아직 비어 있어도 정상입니다.

Postprocessor는 다음 두 WindowGroup을 생성된 `UnityMetalMainApp.swift`에 등록합니다.

```swift
WindowGroup(id: "rehab-settings") {
    RehabSettingsBridgePOCView()
}
.defaultSize(width: 600, height: 360)

WindowGroup(id: "rehab-results") {
    RehabResultsBridgePOCView()
}
.defaultSize(width: 520, height: 300)
```

기존 Unity의 `@main`, `unityVisionOSCompositorSpace`, 생명주기 로직은 **보존**됩니다. 파일 참조 중복을 피하기 위해 기존 참조의 존재 여부도 확인합니다.

#97 이후에는 원래 Unity scene delegate의 초기화를 유지하면서 창/몰입 공간의 활성 상태를 합산한 뒤 Unity 앱 생명주기로 전달합니다. 전체 비활성 통지는 Unity 갱신이 멈추기 전에 네이티브 게임 복구에도 전달합니다. 타이틀/게임 제어 창의 고정 String 값과 `openWindow(id:value:)`를 함께 갱신하므로 변경된 Swift와 후처리를 함께 적용해야 합니다. [시스템 이탈·창 닫기 복구](IMMERSIVE-SESSION-RECOVERY.md)를 참고하세요.

**자동 등록에 포함되지 않는 것:** 새 Swift 함수의 C# 호출 코드, 새로운 WindowGroup ID, 새로운 Swift Package/Asset Catalog/Entitlement/Signing, UI와 UnityFramework 간 모듈 접근 규칙. 필요할 때 별도로 구현해야 합니다.

## 2. 저장소 배치의 전제

```text
repository-root/
├── DYNO unity/
│   ├── Assets/Editor/SuperVisionVisionOSPostprocessor.cs
│   └── Assets/Plugins/Native/
│       ├── GestureReachPlugin.swift
│       ├── RehabBridgeProbePlugin.swift
│       └── ReachMeasurementPlugin.swift
├── Native/
│   ├── AppUI/RehabBridgeProbeViews.swift
│   └── SwiftCore/README.md
└── Docs/
```

**반드시 저장소 루트 안에서 `DYNO unity`와 `Native`가 형제 폴더**여야 합니다. 스크립트가 `Application.dataPath`의 상위 두 디렉터리를 저장소 루트로 가정해 `Native/AppUI`, `Native/SwiftCore`를 찾습니다. `DYNO unity` 폴더만 별도 위치에 복사해 빌드하면 `RehabBridgeProbeViews.swift`를 찾지 못할 수 있습니다.

`Native/SwiftCore/README.md`는 현재 빈 디렉터리를 보존하면서 협업 규칙을 적기 위한 파일이며 Xcode 타깃에 등록되지 않습니다.

## 3. Unity에서 Xcode 새 프로젝트 만들기

1. Unity Hub로 **저장소 안의 `DYNO unity`**를 엽니다 (Unity `6000.3.27f1`).
2. `File > Build Profiles > visionOS`에서 대상 SDK(Simulator/Device)를 확인합니다.
3. `ReachMeasure-visionOS` profile의 Scene List에 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`가 모두 포함되어 있는지 확인합니다. 후자는 게임 시작 시 additive로 로드됩니다.
4. `Build`를 눌러 `.xcodeproj`가 들어갈 **새 출력 폴더**를 선택합니다. 생성된 Xcode 프로젝트는 Git에서 제외합니다.
5. Unity Console에서 다음 형식의 로그를 확인합니다.

```text
[SuperVisionPostprocess] OK: AppUI=1, SwiftCore=0,
newReferences=1; WindowGroups are present; output=...
```

위 숫자는 예시입니다. 팀원이 Swift 파일을 추가하면 변경됩니다. **OK는 소스 등록과 WindowGroup 삽입 단계의 성공을 뜻하며 Xcode 컴파일 성공까지 보장하지 않습니다.**

6. Xcode를 열어 `TARGETS > Unity-VisionOS > Build Phases > Compile Sources`에 AppUI Swift 파일이, `TARGETS > UnityFramework > Build Phases > Compile Sources`에 SwiftCore/플러그인이 각각 들어 있는지 확인합니다.
7. Xcode에서 Build (`⌘B`) 및 Run (`⌘R`)한 뒤 측정 제어 창과 선택한 Scene 구성을 검증합니다.

## 4. Swift 파일 변경 후 기존 Export에 다시 적용

Unity 메뉴 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...`를 선택하고 **`.xcodeproj`가 있는 상위 폴더**를 지정합니다.

- `Native/AppUI`, `Native/SwiftCore`의 **기존 Swift 내용은 다시 복사**됩니다.
- 새 Swift 파일은 현재 생성 프로젝트의 대상 타깃에 등록됩니다.
- 코드 변경만 했다면 Unity 전체 콘텐츠 빌드를 반복하지 않아도 됩니다. 이후 Xcode에서 다시 컴파일합니다.
- **Swift 파일을 삭제·이름 변경한 경우** 기존 Export의 과거 참조를 제거하지 않으므로 **새 폴더로 전체 Unity Build** 하는 편이 안전합니다.
- 생성된 Xcode 복사본에서만 변경한 코드는 Git 원본에 남지 않습니다. `Native/` 원본을 수정해야 합니다.
- 같은 이름의 Swift 파일을 다른 경로에 중복 등록하면 스크립트가 예외를 낼 수 있으므로 새 Export에서 확인하세요.

## 5.  작업 규칙

| 원하는 작업 | 원본에서 수정할 위치 | 추가 작업 |
|---|---|---|
| 기존 설정/결과 Window 수정 | `Native/AppUI/RehabBridgeProbeViews.swift` | Build 또는 수동 Apply 후 Xcode 빌드 |
| 새 SwiftUI View 추가 | `Native/AppUI/` 아래 `*.swift` | 기존 View에서 새 View 연결 (새 WindowGroup이면 Postprocessor 수정) |
| 기존 거리·체류 판정 수정 | `DYNO unity/Assets/Plugins/Native/GestureReachPlugin.swift` | Unity 새 Build 및 Swift 브리지 테스트 |
| Swift 계산 파일 추가 | `Native/SwiftCore/` 아래 `*.swift` | Unity 호출 시 `@_cdecl` + C# `DllImport` 계약 추가 |
| 네이티브 브리지 함수 추가 | `DYNO unity/Assets/Plugins/Native/` | 고유 심볼명, Unity Plugin Inspector 플랫폼, UnityFramework Compile Sources 확인 |
| App Window ID 추가 | `SuperVisionVisionOSPostprocessor.cs` | WindowGroup 삽입 코드 명시적 수정 |


## 6. 실패 시 확인

| 증상 | 진단 |
|---|---|
| `Required SwiftUI entry file not found` | `Native/AppUI/RehabBridgeProbeViews.swift`와 저장소 구조 확인 |
| `.xcodeproj`를 찾지 못함 | 선택한 폴더가 `.xcodeproj`의 직상위 폴더인지 확인 |
| `UnityMetalMainApp.swift`를 찾지 못함 | Unity/visionOS XR 패키지 버전 또는 생성 구조 변경 여부 |
| `unityVisionOSCompositorSpace` 매칭 실패 | 자동 변환 로직의 기존 앵커 변경 가능성; 수동 리뷰 없이 `@main` 교체 금지 |
| SwiftUI View `not in scope` | 앱 타깃 Build Phases에 AppUI 소스가 포함됐는지 |
| `RC_*` undefined / linker 오류 | Swift 플러그인 경로·Plugin Inspector·UnityFramework 타깃 |
| AppUI/SwiftCore 중복 Swift 선언 | 두 디렉터리/플러그인에 동일 타입·C 심볼이 중복 정의됐는지 |
| 신규 Swift 파일이 없음 | v1이 아닌 v2 Postprocessor인지, Unity 새 Build/수동 Apply를 했는지 |



## 7. 측정 1번·2번 빌드 반영

- 측정 UI는 기존 `rehab-settings` WindowGroup 내부에서 `RC.Measurement.active`에 따라 분기합니다. 새 WindowGroup을 등록하지 않았습니다.
- `ReachMeasurementPlugin.swift`는 `DYNO unity/Assets/Plugins/Native/`에 있으므로 Unity 네이티브 플러그인 경로로 UnityFramework에 포함되어야 합니다. `Native/SwiftCore`로 복사하지 마세요.
- **새 네이티브 플러그인/C# 코드/Scene/재질 추가는 Unity 새 Build로 반영**합니다. 수동 Apply는 `Native/AppUI`와 `Native/SwiftCore`를 갱신하는 기능이므로 이 플러그인까지 자동 갱신한다고 가정하면 안 됩니다.
- 기기 테스트에서 앱 타깃의 `RehabBridgeProbeViews.swift`, Framework 타깃의 `ReachMeasurementPlugin.swift`와 `RC_Measurement*` 심볼을 확인합니다.
- 측정부터 게임 시작까지 검증하는 export는 `ReachMeasure-visionOS` profile을 사용합니다. 이 profile은 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`를 함께 포함합니다.
- 전체 절차와 실제 기기 미검증 범위는 [측정 실행 안내](MEASUREMENT-STEP1-KO.md), [테스트 가이드](TESTING.md)를 참고합니다.


## 8. 세 동작 수동 플로우 업데이트

`ReachMeasurementPlugin.swift`에 `RC_MeasurementPublishFlow` 심볼, `ReachMeasurementPreview.cs`에 해당 DllImport와 명령 7을 추가했습니다. SwiftUI는 기존 창 안에서 phase·동작 제목·준비 시간과 수동 완료 버튼을 표시합니다. 새 WindowGroup은 없습니다.

네이티브 플러그인과 C#이 함께 바뀌었으므로 **Unity에서 새 Xcode 출력을 빌드**하세요. AppUI만 수동 Apply하면 심볼/단계 계약이 맞지 않습니다. 기존 측정 Scene을 그대로 사용하며 `Use Three Movement Flow`가 켜져 있어야 합니다. 기존 클라이밍 Build Profile·패키지·Editor 버전은 이번 작업에서 변경하지 않았습니다.


## 9. 휴식·품질 UI 업데이트

명령 8/9와 `RC_MeasurementPublishQuality`를 네이티브 플러그인/C#에 함께 추가했습니다. 기존 SwiftUI 창에 휴식·재개, 현재 동작의 관찰된 누락/휴식 요약을 표시합니다. 새 WindowGroup·Scene·Inspector 연결은 없습니다. 심볼이 추가되어 **Unity 새 Build로 Xcode 출력을 생성**해야 하며 AppUI 수동 Apply만으로 대체하지 않습니다. 패키지·Editor 버전 변경은 이번 범위가 아닙니다.


## 10. 왕복 자동 완료 반영

새 네이티브 심볼/WindowGroup은 없습니다. 새 C# 감지기와 기존 recorder/UI 안내 변경을 반영하려면 Unity에서 새 출력으로 Build하세요. 기존 측정 Scene의 Automatic Movement Completion이 켜져 있어야 합니다. 끄면 수동 경로를 사용할 수 있습니다. 기존 기기용 명령 7/8/9와 상태 함수는 유지합니다. 이 변경에서 패키지/Editor/클라이밍 Scene은 수정하지 않습니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.

## #38 일반 측정 프로필의 타이틀 시작

`ReachMeasurement_Preview`만 활성화한 visionOS 프로필은 일반/Development Build 모두 타이틀로 시작한다. 타이틀에서 기존 측정 UI로 진입하거나, 합성 데이터 안내가 있는 임시 게임을 선택한다. 기존 3개 POC 장면 프로필은 유지한다.

- `TitleSceneBuildProcessor`: 빌드 중인 측정 장면 사본에 게임 컨트롤러·홀드·글로브·절벽 참조 추가. 원본 장면 파일은 변경하지 않는다.
- 공통 후처리: `rehab-settings` → `RehabSettingsBridgePOCView`, `DevelopmentLauncher=true` 및 `development-cue`/`development-pause`/`development-game-menu` 등록. 기존 키 이름은 호환성을 위해 유지한다.
- 게임/글로브/미니맵 코드는 `UNITY_VISIONOS`에서도 컴파일하여 Development Build 해제 시 누락되지 않는다.
- 기존 Unity 출력에 게임 컨트롤러가 없다면 Swift 재적용은 명시적으로 거부한다. **Unity에서 새 폴더로 Build한 뒤 Xcode를 빌드**해야 한다.
- `TitleEntryBuildVerification.Run`은 일반 빌드와 두 번 재적용 후 동일한 시작 화면/창 선언을 검사한다. 새 C ABI나 창 ID는 추가하지 않았다.

## #50 full에서 현실 손 숨김

타이틀/측정 프로필의 같은 CompositorSpace에서 측정 중 mixed는 기존 `VisionOSUpperLimbVisibility`를 사용하고, 그 외 full은 `.hidden`을 요청한다. 전역 VisionOS 설정·장갑 좌표·손 추적은 변경하지 않는다. 기존 Fade/Scroll/Sphere 프로필도 원래 표시 설정을 유지한다.

기존 mixed/full 후처리가 적용된 출력에도 새 정책을 추가하며 반복 적용해도 결과가 같아야 한다. Unity의 상지 표시 선언이 달라지면 출력 적용을 실패시켜 재검토한다. `ImmersiveHandsVerification.Run`은 새/기존 출력의 동일 정책, 반복 적용, 기존 프로필 보존 및 실제 출력 재적용을 검사한다(`DYNO_HANDS_EXPORT`에 검증용 출력 사본 지정).

현재 게임 컨트롤러가 포함된 같은 소스 버전의 출력은 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...` 후 Xcode에서 다시 빌드할 수 있다. 기존에 설치된 앱은 소스 변경만으로 갱신되지 않는다. 실제 양안 손 숨김·mixed 왕복·추적 유지 여부는 Vision Pro에서 확인한다.

## 빌드 구성별 아이콘 (#171)

Debug는 DEV, Experiment는 EXP, Release 계열은 제공된 3D DYNO 로고를 사용합니다. 새 export/기존 Apply 모두 적용되며 공용 DYNO Development / DYNO Experiment scheme도 생성됩니다. [팀원 빌드 절차와 원본](BUILD-ICONS.md)을 참고하세요.
