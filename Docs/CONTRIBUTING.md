# SuperVision 협업 및 PR 가이드

## 1. 작업영역?

| 작업 | Git 원본 | 담당 영역 |
|---|---|---|
| Unity Scene·홀드·Fade/Scroll 연출 | `UnityProject/Assets/Scenes/`, `UnityProject/Assets/Scripts/` | Unity/레벨 디자인 |
| Unity 손 추적 | `UnityProject/Assets/Scripts/HandPoseFollower.cs` | Unity XR |
| Swift 홀드 거리·체류 판정 | `UnityProject/Assets/Plugins/Native/GestureReachPlugin.swift` | Swift 계산 |
| Unity↔Swift 브리지 | `UnityProject/Assets/Scripts/NativeGestureBridge.cs`, `Assets/Plugins/Native/*.swift` | 공동 계약 |
| SwiftUI 설정·결과 View | `Native/AppUI/**/*.swift` | SwiftUI |
| 새 Swift 계산 파일 | `Native/SwiftCore/**/*.swift` | Swift 계산 |
| Xcode Swift 소스 등록 | `UnityProject/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | 빌드/통합 |
| 문서 | `Docs/` |


## 2. Git에 포함하는 파일과 제외하는 파일

**반드시 포함:** `UnityProject/Assets` 안의 필요한 Scene, Prefab, Materials, Scripts, Plugins, Settings, XR 관련 에셋 및 **해당 `.meta`**, `UnityProject/Packages/manifest.json`, `packages-lock.json`, `UnityProject/ProjectSettings`, `Native/`, `Docs/`, `.github/`.

**일반적으로 제외:** `UnityProject/Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Obj/`, `Build/`, `Builds/`, 자동 생성된 `*.csproj`, `*.sln`, `*.slnx`, `.vscode/`, Finder `.DS_Store`, 생성된 Xcode 출력물, 개인 Signing 자격 증명과 Enterprise 라이선스. 저장소 루트 `.gitignore`에서 실제 출력 폴더를 제외하세요.

`Assets/Samples/XR Hands/...`처럼 현재 Scene에서 참조하는 에셋은 '샘플'이라는 이름만 보고 삭제하면 안 됩니다. 기존 XR Hands 시각화 Prefab 참조를 먼저 확인하세요.

## 3. 권장 협업 순서

1. `develop`의 최신 커밋을 Fetch/Pull하고 팀원이 수정한 파일을 확인합니다.
2. Issue 생성 후 팀 템플릿에 맞춰 `feat/#번호-기능명`, `fix/#번호-수정명`, `chore/#번호-작업명` 등 작업 브랜치를 만듭니다.
3. 각자 Git 관리 **원본 경로만 수정**합니다. Unity가 생성한 Xcode 프로젝트를 원본으로 삼지 않습니다.
4. 변경 파일과 관련 `.meta`를 함께 Stage합니다. `Library`, `Temp`, `UserSettings` 등 캐시는 Stage하지 않습니다.
5. 커밋은 책임별로 나눕니다. 예: `[chore] Unity 설정 정리`, `[feat] Swift 계산 함수 추가`, `[docs] 브리지 계약 수정`.
6. 작업 브랜치를 Push하고 **base=`develop`, compare=작업 브랜치**로 PR을 만듭니다. 아직 검증 중이라면 Draft PR로 작성합니다.
7. PR에는 변경 목적, 수정된 원본 위치, 빌드 환경, 검증한 항목, 미검증 항목·알려진 제한을 적습니다.
8. 리뷰 후 `develop`에 병합합니다.
9. 기존 Xcode 프로젝트는 `archive/legacy-xcode-20261026`로 보존된 상태를 유지합니다.


## 4. PR 체크 기준

- [ ] Unity 프로젝트를 지정 버전으로 열 수 있음
- [ ] `Packages` / `ProjectSettings` / 필요한 `.meta` 포함
- [ ] 기존 Unity ↔ Swift C ABI와 상태 값 변경 여부 설명
- [ ] 새 Swift 파일이 올바른 Xcode 타깃에 등록됨
- [ ] SwiftUI 창 ID 변경 시 Postprocessor 코드와 문서 동시 수정
- [ ] 새 Clone 또는 별도 Build 폴더에서 검증함
- [ ] Simulator와 Device의 검증 범위를 구분함
- [ ] 수동 디버그 결과를 실제 환자 데이터로 설명하지 않음
- [ ] 생성된 Xcode 출력/캐시/개인 서명 자료를 Git에 포함하지 않음

검증하지 못한 항목은 공란으로 두고 PR Notes에 원인을 적습니다.

## 5. 주의할 변경
- **Postprocessor v2**는 `Native/AppUI`와 `Native/SwiftCore`의 `*.swift`를 자동 추가하지만 새 C ABI·WindowGroup을 자동으로 설계하지 않습니다.
- **`NextSceneOnComplete.cs`**는 Scene에 남아 있더라도 POC의 코스 선택 후 `RehabBridgeProbe`에서 비활성화됩니다. 독립 Scene 자동 순환과 SwiftUI 제어를 동시에 사용하지 마세요.
