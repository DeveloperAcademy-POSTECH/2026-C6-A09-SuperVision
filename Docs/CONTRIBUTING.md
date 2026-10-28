# SuperVision 협업 및 PR 가이드

## 1. 작업영역?

| 작업 | Git 원본 | 담당 영역 |
|---|---|---|
| Unity Scene·홀드·Fade/Scroll 연출 | `DYNO unity/Assets/Scenes/`, `DYNO unity/Assets/Scripts/` | Unity/레벨 디자인 |
| Unity 측정 입력·기록 | `DYNO unity/Assets/Scripts/ReachMeasurement/` | Unity 측정 |
| 측정 제어 브리지 | `DYNO unity/Assets/Plugins/Native/ReachMeasurementPlugin.swift`, `Native/AppUI/RehabBridgeProbeViews.swift` | Unity/SwiftUI |
| 측정 테스트·설정 | `DYNO unity/Assets/Editor/ReachMeasurement*.cs` | Editor 도구·검증 |
| Unity 손 추적 | `DYNO unity/Assets/Scripts/HandPoseFollower.cs` | Unity XR |
| Swift 홀드 거리·체류 판정 | `DYNO unity/Assets/Plugins/Native/GestureReachPlugin.swift` | Swift 계산 |
| Unity↔Swift 브리지 | `DYNO unity/Assets/Scripts/NativeGestureBridge.cs`, `Assets/Plugins/Native/*.swift` | 공동 계약 |
| SwiftUI 설정·결과 View | `Native/AppUI/**/*.swift` | SwiftUI |
| 새 Swift 계산 파일 | `Native/SwiftCore/**/*.swift` | Swift 계산 |
| Xcode Swift 소스 등록 | `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs` | 빌드/통합 |
| 문서 | `Docs/` |


## 2. Git에 포함하는 파일과 제외하는 파일

**반드시 포함:** `DYNO unity/Assets` 안의 필요한 Scene, Prefab, Materials, Scripts, Plugins, Settings, XR 관련 에셋 및 **해당 `.meta`**, `DYNO unity/Packages/manifest.json`, `packages-lock.json`, `DYNO unity/ProjectSettings`, `Native/`, `Docs/`, `.github/`.

**일반적으로 제외:** `DYNO unity/Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Obj/`, `Build/`, `Builds/`, 자동 생성된 `*.csproj`, `*.sln`, `*.slnx`, `.vscode/`, Finder `.DS_Store`, 생성된 Xcode 출력물, 개인 Signing 자격 증명과 Enterprise 라이선스. 저장소 루트 `.gitignore`에서 실제 출력 폴더를 제외하세요.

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


## 6. 측정 1번·2번 변경 시

- 현재 개발 원본은 사용 중인 Desktop 저장소입니다. Documents의 검증용 복사본이나 Unity 생성 Xcode 복사본을 새 원본으로 삼지 마세요.
- 1번은 `ReachMeasurement_Preview`와 `ReachPalmSource`/`MeasurementOrigin`/`ReachMeasurementPreview`, 2번은 기존 `HandPoseFollower`의 선택형 `PalmMidpoint`입니다. 전체 측정 플로우의 2단계와 혼동하지 않습니다.
- 기존 Follower는 기본 `SingleJoint`를 유지합니다. Scene/Prefab에서 모드를 바꾸면 그 변경과 관련 `.meta`를 따로 확인합니다.
- 측정 Scene·표시 재질·새 코드의 `.meta`를 함께 커밋합니다. Scene의 YAML 줄 수는 직접 작성한 C# 줄 수와 구분합니다.
- 패키지·Editor 자동 갱신은 기능 구현과 구분해 검토합니다. 현재 선언 버전은 `ProjectVersion.txt`/`manifest.json`을 기준으로 확인합니다.
- 문서 업데이트 시 [아키텍처](ARCHITECTURE.md), [브리지](BRIDGE-CONTRACT.md), [검증](TESTING.md), [실행 안내](MEASUREMENT-STEP1-KO.md)를 함께 확인합니다.
- PR에는 Editor 모의 입력 검사와 미검증인 Vision Pro 실제 손 추적을 구분해서 기재합니다.


## 7. 세 동작 수동 플로우의 수정 위치

- `ReachMovementFlow.cs`: ReachMeasure의 세 동작 제목·준비/동작 안내와 순서, 센서와 분리된 상태 전환.
- `ReachMeasurementPreview.cs`: 기존 좌표·렌더링·기록을 재사용하고 동작별 라벨/요약 추가. 별도 중복 추적기를 만들지 않습니다.
- SwiftUI/`ReachMeasurementPlugin.swift`: 기존 창의 단계 안내, 명령 7, 새 상태 게시 계약을 함께 변경합니다.
- Scene은 기존 `ReachMeasurement_Preview`에 bool 설정 한 줄만 추가합니다. 새 XR 리그나 Scene 전체 복사본은 만들지 않습니다.
- 자동 완료·환경 검사·범위 계산·홀드 배치는 이 변경 범위 밖입니다. 코드/기기 검증 상태를 구분해서 기록하세요.


## 8. 휴식·품질 변경 범위

`ReachMovementFlow`의 휴식 상태, 기존 `ReachMeasurementPreview`의 기록 gating과 `ReachTrackingQuality`의 별도 gap/rest 기록을 함께 봅니다. `ReachPalmSource.QualityReason`은 제공 가능한 상태만 구분하며 개별 관절의 미확인 원인은 추정하지 않습니다. `ReachTrackingQuality.cs`와 해당 .meta를 함께 포함합니다.

휴식 중 동작 완료 차단, 준비/휴식의 누락 시간 제외, JSON schema 3, native 명령 8/9와 상태 함수 계약을 확인하세요. 주변 공간 검사·홀드 후보 계산·추정 영역·홀드 배치는 여전히 별도 작업입니다. 왕복 자동 완료는 아래 후속 구현에 포함됩니다. Scene·기존 Follower·패키지·버전은 변경하지 않습니다.


## 9. 자동 왕복 완료 변경 범위

ReachRoundTripDetector.cs/.meta를 추가하고 기존 recorder의 공통 종료 경로를 재사용합니다. 감지기는 외부 환경·후보·홀드 시스템을 추가하지 않습니다. 자동 결과를 수동 결과로 저장하지 말고 completionReason과 두 bool을 확인하세요. 중단 전후 연속성은 원본보다 강하게 초기화하므로 관련 차이와 테스트를 함께 리뷰합니다. 기존 측정 Scene에는 automaticMovementCompletion bool만 추가했으며 전체 Scene을 재생성하지 않았습니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.
