# SwiftCore — UnityFramework에서 실행할 Swift 계산 코드

이 폴더와 하위 폴더에 추가하는 `*.swift` 소스는 Unity visionOS **Build** 후
`SuperVisionVisionOSPostprocessor.cs`가 생성 Xcode 프로젝트의 **UnityFramework** 타깃에 자동 등록합니다.

- 가동범위 계산, 도달 판정, 데이터 정리 등 순수 Swift 계산 코드 위치로 사용합니다.
- `ReachAmplification/`: 측정한 방향별 가동범위 경계 모델과 논문 식 기반 손 증폭(#44). 측정 앱도 `import UnityFramework`로 경계 모델 타입을 사용합니다. [설명](../../Docs/REACH-AMPLIFICATION-KO.md)
- 기존 `GestureReachPlugin.swift`, `RehabBridgeProbePlugin.swift`는 **DYNO/Assets/Plugins/Native/**에 그대로 유지하고 Unity가 자동 포함하게 합니다.
- Unity C#에서 새로운 Swift 함수를 호출하려면 `@_cdecl("함수이름")` 등의 네이티브 함수 선언과 C#의 `DllImport` 선언을 *추가로* 연결해야 합니다.
- **앱 SwiftUI 타깃**에서 이 폴더의 타입을 곧바로 참조할 수 있는 것은 아닙니다. 타깃 간 데이터 전달 계약이 필요합니다.
- `*.swift` 이외의 리소스·이미지·Swift Package 의존성은 자동 연결되지 않습니다.
- Xcode의 **Build만 실행**할 때는 이 폴더의 최신 내용이 복사되지 않습니다. Unity Build를 새로 하거나 Unity 메뉴에서 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...`를 실행하세요.
