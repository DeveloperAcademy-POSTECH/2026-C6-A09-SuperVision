# ReachMeasure 개발·실행 안내 — 현재 범위, 2026-10-29

작업 원본: `/Users/ds/Desktop/애플_아카데미/Challenge6/SuperVision/2026-C6-A09-SuperVision`.

## 그동안 무엇을 고쳤나

| 단계 | 수정한 내용 | 결과 |
|---|---|---|
| 빌드·설치 문제 해결 | macOS 읽기 권한, Xcode 빌드 환경, 설치된 앱과 Signing Team 불일치 확인 | 앱 기능 추가와 별개인 빌드·설치 문제를 다뤘음 |
| 초기 Unity 부분 구현 | C# 손 중간점·머리 기준 고정, 손 인식/준비 단계, 세 동작, 왕복 자동/수동 완료, 휴식·추적 누락, 관찰 범위 요약 | 간소화된 제어창과 Unity 모의 입력으로 측정 일부를 구현했음. 원본 SwiftUI 전체 흐름은 없었음 |
| 10월 28일 원본 흐름 연결 | 원본 SwiftUI·측정 상태·계산 코드를 재사용하고 Unity 손/머리/공간 입력과 렌더링을 연결 | 원본 화면과 측정 흐름을 기기용으로 연결. 골격·관절 실제 상태를 네이티브에서 읽고 측정 전용 프로필·내보내기 후처리를 추가 |
| 10월 29일 범위 축소 | 사용자 요청으로 후보 계산·후보 필터·후보 미리보기·JSON 내보내기/자동 저장·홀드 프로필 저장을 실제 코드와 화면에서 제거 | 현재는 측정부터 앱 내 결과 확인까지만 제공 |

10월 28일에는 원본 전체 유지 요청을 기준으로 원본에 있던 후보·저장 기능도 함께 연결했습니다. 현재 범위는 10월 29일 요청을 우선합니다. 원본 ReachMeasure 프로젝트와 기존 클라이밍 기능은 수정하지 않습니다.

## 현재 남긴 기능과 삭제한 기능

남긴 흐름: 시작 → 손 선택 → 머리 기준 고정 → 손 인식 → 주변 공간 확인 → 동작 안내 → 세 동작 측정 → 결과 확인.
왕복 자동/수동 완료, 휴식·재개, 추적 누락/복귀, 재보정, 도달 범위·궤적·추적 상태 상세 결과를 유지합니다.

삭제: 홀드 후보 계산, 주변 물체에 따른 후보 선별, 후보 표시·공간 미리보기, 사용자용 JSON 내보내기, 종료 시 자동 JSON 파일 저장, 홀드 후보 프로필 저장. 후보 전용 자료형과 계산 함수도 제거했습니다. 기존 Editor 모의 측정에서도 JSON 저장 버튼·Enter 단축키·파일 쓰기 메서드를 제거했습니다.

**결과는 현재 실행 중인 앱 메모리에만 있습니다. 앱을 종료하면 다시 열어볼 수 있는 저장 기능은 없습니다.** 기존에 저장된 사용자 파일을 지우는 동작은 추가하지 않았습니다.

측정 전 주변 공간 확인과 측정 중 겹침 안내는 유지합니다. 이는 삭제한 '홀드 후보 필터링'과 별개의 측정 단계입니다. Unity–Swift 사이의 내부 JSON 메시지 전달은 플랫폼 연결을 위해 유지하며 사용자용 파일 내보내기가 아닙니다.

## Unity와 Xcode의 관계

`소스 수정 → Unity에서 visionOS Build(내보내기) → 생성된 Xcode 프로젝트 열기 → Xcode Build/Run → Vision Pro 확인`

Unity의 Build는 Xcode 프로젝트와 앱 빌드에 필요한 자료를 생성하는 단계입니다. Xcode의 Build는 그것을 Apple 앱으로 컴파일하는 단계이며, Run은 서명한 앱을 기기에 설치하고 실행합니다.

| 바꾸려는 내용 | 수정할 원본 |
|---|---|
| Unity 씬, 공간 표시, C# 연결 | `DYNO unity/Assets` |
| 화면·단계·측정 규칙·결과 화면 | `Native/AppUI/ReachMeasure`의 Swift 파일 |
| 네이티브 손·면 입력 및 메모리 연결 | `DYNO unity/Assets/Plugins` |
| 내보낼 때 필요한 설정·Swift 파일 등록 | `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` |
| 기기 선택·서명·컴파일·실행 로그 확인 | 내보낸 Xcode 프로젝트 |

코드 파일을 직접 편집해도 Unity가 Assets 아래 코드를 가져와 컴파일합니다. Unity UI의 필드에 코드를 붙여넣는 방식이 아닙니다.

**내보낸 Xcode 폴더의 코드만 수정하면 다음 Unity 내보내기에서 그 수정이 사라질 수 있습니다.** Swift 변경도 위 원본 경로에 반영하고 Unity에서 다시 내보내는 흐름으로 개발하세요. C#·씬 변경은 Xcode의 Run만 눌러서는 반영되지 않습니다. 이 구조에서는 Unity 재생 버튼만으로 기기의 SwiftUI 전체 화면을 볼 수 없으며, Editor 재생은 기존 모의 입력 검사입니다.

## 실행 순서

1. 이 저장소의 `DYNO unity`를 Unity 6000.3.27f1로 엽니다.
2. Build Profiles에서 `ReachMeasure-visionOS`를 활성화합니다. 기존 `visionOS` 프로필은 클라이밍용입니다.
3. 측정 프로필의 씬은 `Scenes/ReachMeasurement_Preview` 하나, 플랫폼은 visionOS / Device SDK / Metal with Compositor인지 확인합니다.
4. 새 폴더에 Build합니다. 후처리가 원본 SwiftUI·리소스·권한·공간 설정을 자동으로 포함합니다.
5. 새 폴더의 `Unity-VisionOS.xcodeproj`를 열어 Unity-VisionOS 스킴, Vision Pro, Signing Team을 선택하고 Run합니다.
6. 수정할 때마다 원본 경로를 고치고 위 과정을 반복합니다. Xcode로 보는 디바이스 로그를 바탕으로 원본을 수정하세요.

이미 내보낸 최신 프로젝트는 `Builds/ReachMeasure-MeasurementOnly-20261029/Unity-VisionOS.xcodeproj`입니다. 이 파일을 생성한 뒤 소스를 바꿨다면 다시 내보내야 합니다. 10월 28일의 `ReachMeasure-Device-20261028`은 당시 기능을 포함한 이전 결과물이므로 이번 기능 삭제가 자동으로 반영되지 않습니다.

기기에 같은 Bundle ID의 앱이 다른 Team으로 설치되어 있으면 업데이트 설치가 거부됩니다. 동일한 Team을 사용하거나 별도 Bundle ID를 사용하세요.

## 검증

- 삭제 후 측정 단계·휴식·복귀·주변 공간 조건 검사: 통과.
- 삭제한 기능의 검사를 제외한 측정 기하·신선도·결과 검사 1,474개: 통과.
- 네이티브 입력 어댑터 검사 및 visionOS SwiftUI 타입 검사: 통과.
- Unity 기존 모의 측정 및 네이티브 연결 모의 검사: 통과.
- 새 Device SDK 내보내기: 통과. 생성된 Swift가 저장소 원본과 일치하고, 후보/내보내기/저장 함수와 Editor JSON 파일 저장 코드가 생성된 앱에서 제외된 것을 확인했습니다.
- 새 프로젝트의 Xcode Release / xros / 서명 없는 컴파일·링크: **BUILD SUCCEEDED**. 서명·설치·실행 검증은 포함하지 않습니다.
- 실제 Vision Pro 권한·추적·렌더링·전체 사용자 흐름: 미검증.

Editor Quick Search의 별도 ArgumentOutOfRangeException은 여전히 로그에 있으며 측정 모의 검사는 통과했습니다. 원본과 동일한 핵심 파일은 이번 범위 축소로 8개에서 5개가 되었습니다. 측정 세션·결과·기하 코드는 요청한 기능 삭제를 위해 의도적으로 달라졌습니다.

이번 검증 로그는 `Builds/ReachMeasure-MeasurementOnly-20261029/Verification`에 있습니다.
