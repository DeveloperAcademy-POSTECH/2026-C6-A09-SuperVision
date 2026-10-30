# 실행·검증 가이드: Unity Editor / visionOS Simulator / Vision Pro

## 1. Clone 후 준비

1. `DYNO unity/Assets`, `DYNO unity/Packages`, `DYNO unity/ProjectSettings`가 존재하는지 확인합니다.
2. `Native/AppUI/RehabBridgeProbeViews.swift`가 저장소에 있는지 확인합니다. v2 Postprocessor의 **필수 파일**입니다.
3. `DYNO unity/Assets/Plugins/Native/`에 `GestureReachPlugin.swift`, `RehabBridgeProbePlugin.swift`, `ReachMeasurementPlugin.swift`가 있는지 확인합니다.
4. Unity Hub에서 저장소 안의 `DYNO unity`를 Unity **6000.3.27f1**로 엽니다.
5. Unity가 패키지를 로드하도록 둡니다. 현재 `Packages/manifest.json`에서 확인한 핵심 버전: `com.unity.xr.visionos 3.3.1`, `com.unity.xr.hands 1.7.3`, `com.unity.xr.interaction.toolkit 3.3.2`, `com.unity.render-pipelines.universal 17.3.0`.
6. 프로젝트에서 `.meta`가 사라지거나 GUID가 바뀌지 않았는지 확인합니다.

**Scene 주의:** 현재 기본 `EditorBuildSettings.asset`는 `SampleScene`만 포함합니다. 실제 `Assets/Settings/Build Profiles/visionOS.asset`의 `Override Global Scene List`에는 `Level_Fade(0)`, `Level_Scroll(1)`, `Level_Sphere(2)`가 설정되어 있습니다. **visionOS Build Profile 활성화와 Scene 목록을 먼저 확인**하세요.

## 2. 환경별 테스트 매트릭스

| 환경 | 검사할 내용 | 이 환경만으로 확인할 수 없는 내용 |
|---|---|---|
| Unity Editor | 모의 손 좌표 이동, 홀드 완료, 3가지 연출, 기본 Scene 참조 | Swift 네이티브 계산 및 SwiftUI Window |
| visionOS Simulator | Unity Xcode 빌드, SwiftUI 코스 명령, 수동 디버그 홀드, Window 전환 | 실제 XR Hands 관절 신뢰성 및 환자의 움직임 측정 |
| Vision Pro Device | 실제 손 추적, 거리·체류 시간 Swift 판정, 공간 안정성 | 실기기에서 검증하지 않은 기능을 선제적으로 완료 표시하지 않기 |

### Unity Editor

1. `Level_Fade` Scene을 열어 Play합니다.
2. `HandPoseFollower` 모의 입력: `A/D` 좌우, `Q/E` 상하, `W/S` 전후 이동.
3. 손이 홀드 반경 안에서 설정된 체류 시간만큼 머무르면 `HoldCompleted`가 호출되는지 확인합니다.
4. `NativeGestureBridge`의 Editor 폴백이 **C# 계산**을 수행한다는 점을 기록합니다. Swift 구현의 검증으로 간주하지 않습니다.

### visionOS Simulator — 기본 흐름

1. Unity `File > Build Profiles > visionOS`에서 **Simulator SDK**를 선택하고 **Development Build**를 켭니다.
2. 새 Xcode 출력 폴더로 Build합니다. `[SuperVisionPostprocess] OK: AppUI=..., SwiftCore=..., newReferences=...` 로그를 확인합니다.
3. Xcode 앱 타깃의 `RehabBridgeProbeViews.swift`, Framework 타깃의 네이티브 Swift 소스 등록을 확인합니다. **수동 파일 추가나 WindowGroup 삽입을 반복하지 않습니다.**
4. Xcode **Debug** 구성으로 Apple Vision Pro Simulator에서 Run합니다.
5. `[RehabNative] Ready`, `[SwiftBridge] Ping result = 12345`, `[ProbeUI] Settings Window appeared`를 확인합니다.
6. 설정창에서 Scroll 선택·시작 → `[RehabBridge] Selected mode=2 -> Level_Scroll` 및 `Loaded Level_Scroll`을 확인합니다.
7. **5초 이상 기다려도 자동으로 결과창이 열리지 않아야 정상**입니다. 시작 후 약 2초에 설정창이 열리는 별도 POC 동작은 남아 있습니다.
8. `DEBUG · 다음 홀드 1개 성공`을 눌러 홀드를 하나씩 완료합니다. 전환 애니메이션 중에는 다음 명령이 무시될 수 있으므로 전환 후 진행합니다.
9. 모든 홀드를 완료하면 `[RehabBridge] Course completed: ... source=simulated`와 결과 Window, `SIMULATED DATA` 표기를 확인합니다.
10. 결과창에서 같은 코스 재시작 → 두 번째 완료 이벤트가 **한 번만** 처리되는지 확인합니다.

**주의:** 단계 8은 `TryDebugCompleteCurrentHold()`를 사용하므로 Swift의 `RC_EvaluateReach`를 실행하지 않습니다. 테스트 결과를 환자 측정 데이터로 저장하지 않습니다. 지금까지 공유된 Xcode 실행 로그에는 코스 선택·Scene 로딩은 있지만 **수동 홀드 전체 완료·재시작 통과 로그는 없습니다.**

### v2 새 Swift 파일 자동 등록 smoke test

1. `Native/AppUI/TestAdditionalView.swift`를 임시로 만들고 간단한 SwiftUI View를 정의합니다. Xcode 앱 타깃 `Compile Sources`에 등록되는지 확인합니다.
2. `Native/SwiftCore/SwiftCoreSmokeTest.swift`를 임시로 만들어 `public func smokeTestValue() -> Int { 1 }` 정도의 독립 Swift 함수만 작성합니다. UnityFramework 타깃 등록을 확인합니다.
3. 새 Unity Build 또는 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...`를 실행합니다.
4. Xcode Build가 성공하는지 확인합니다. 이 단계만으로 앱 타깃에서 Framework SwiftCore의 타입을 직접 참조할 수 있다고 가정하지 않습니다.
5. 임시 파일을 제거하고 **새 출력 폴더로 재빌드**합니다. 기존 Export는 삭제된 Swift 파일의 과거 Xcode 참조를 자동 정리하지 않습니다.

### Vision Pro Device

1. Unity **Device SDK**로 별도의 Xcode 출력을 생성하고 Signing/Bundle Identifier/기기 연결을 확인합니다.
2. 실제 기기에서 설정 Window, Unity Scene 선택, XR Hands 관절 추적, `RC_EvaluateReach` 호출, 홀드 완료를 순서대로 점검합니다.
3. Simulator 디버그 버튼/명령이 Device에서 동작하지 않는지 확인합니다.
4. 3개 Scene 간 전환·결과창·재시작·Immersive Space 전환을 점검합니다. **아직 전체 실기기 검증 완료라고 기록하지 않습니다.**

## 3. Xcode 및 공간 관리 주의사항

- **이미 Immersive Space가 연결되거나 opening 중**이라면 `openImmersiveSpace(id: "CompositorSpace")`를 다시 호출하지 않도록 관리해야 합니다. 최근 Simulator 로그에는 `Unable to present another Immersive Space when one is already requested or connected`가 발생했습니다.
- 현재 SwiftUI 코드의 `isOpening`은 **해당 View 내부의 중복 탭**을 막을 뿐, 앱 전체의 space 상태를 완전하게 동기화하는 해결책은 아닙니다.
- 첫 Scene에 XR Origin 등이 있고 `PersistentXRRoot`로 유지하므로 Scroll/Sphere → Fade 역방향 이동은 현재 `RehabBridgeProbe`에서 차단합니다.
- Xcode에서 변경한 내용은 `Native/` 또는 `DYNO unity/Assets/Plugins/Native/` 원본에도 반영하세요. 빌드 산출물은 Git에 올리지 않습니다.

## 4. 로그 메시지별 대응

| 로그/증상 | 해석/조치 |
|---|---|
| `[SuperVisionPostprocess] OK` | 소스 등록/WindowGroup 삽입 완료. **Xcode 컴파일·실행은 별도 확인** |
| `[SwiftBridge] Ping result = 12345` | 해당 네이티브 C ABI 연결 성공 |
| `Authorization requests cannot be performed on Simulator` | 시뮬레이터의 권한 제한. Device 손 추적과 구분 |
| `[HandFollower] Hand not tracked` | Simulator의 정상적인 제약일 수 있음. Device에서 별도 확인 |
| `Unable to present another Immersive Space` | SwiftUI 중복 open 요청. 앱 상태 전이 점검 |
| `SwiftUI View not in scope` | Xcode `Unity-VisionOS` 앱 타깃의 Compile Sources 확인 |
| `EntryPointNotFound` 또는 linker 오류 | `.swift` 플러그인 타깃/심볼, `@_cdecl` / `DllImport` 일치 확인 |
| `Scene missing from Build Profile` | 활성 Profile의 Scene List 확인 |
| `[RehabBridge] Returning to Fade ...` | XR Bootstrap 미분리로 인한 현재 설계상 제한 |
| `2 URP assets included in build` | 현재 두 RPAsset 포함 안내; 그 자체로 빌드 실패 원인이 아님 |
| `TestRunBuilder`가 `PerformanceTestRun*.json` 생성 | Performance Testing 패키지 산출물. 의도하지 않았다면 Git Stage 제외/ignore 여부 확인 |




## 5. 측정 1번·2번 검증

1번은 측정 전용 Scene의 점·궤적 확인, 2번은 기존 Follower의 PalmMidpoint 모드입니다. 현재 기본 Scene에는 아래 기반을 재사용하는 세 동작 수동 플로우도 추가되어 있습니다. 자유 궤적 기반 검사와 새 플로우 검사를 구분하세요.

### 1번: 측정 전용 Scene

1. `Tools > SuperVision > Measurement > Open Step 1 Preview`로 `ReachMeasurement_Preview`를 엽니다.
2. 기존 자유 궤적 검사에서는 Play 전에 `Use Three Movement Flow`를 끕니다. 손 선택 → 시작 → WASDQE 이동 → 종료 → JSON 저장을 확인합니다. 기본값은 세 동작 모드입니다.
3. T를 눌러 누락시키면 점이 숨겨지고, 복구 후 선이 새 구간으로 이어져야 합니다. 종료 후 관찰점 수는 증가하지 않아야 합니다.
4. 좌표 왕복 변환·−Z 앞 부호·고정 기준 검사는 `ReachMeasurementSetup.VerifyBatch`가 담당합니다.

### 2번: 기존 HandPoseFollower

1. `Level_Fade`에서 `HandTrarget_Right`의 `Tracking Point`를 `Palm Midpoint`로 선택합니다. 기본 `Single Joint`는 기존 동작입니다.
2. `Show Palm Markers`를 켜고 `Palm Marker Material`에 `MeasurementPreviewUnlit`을 연결합니다.
3. Editor에서 세 점, T키 누락 시 `IsTracked=false`, 손 변경 시 이전 입력 무효화를 확인합니다.
4. `ReachMeasurementVerification.VerifyPlayBatch`는 1번 검사와 함께 중간점 마커 위치·스케일·관절 갱신 누락·손 변경·비활성화를 검사합니다.

Editor 가상 손은 실제 관절 유효성과 기기 추적을 검증하지 않습니다. 위 자동 검사는 동일 코드의 별도 복사본에서 통과했으며, 자세한 기록은 [검증 기록](../Tests/STEP1-VERIFICATION.md)에 있습니다. 현재 Desktop 프로젝트의 실제 기기 검증 완료를 뜻하지 않습니다.

### Vision Pro에서 남은 확인

- 1번은 복제한 측정 테스트용 visionOS Profile의 Scene 목록을 `ReachMeasurement_Preview` 하나로 설정하고 Device 대상으로 빌드합니다. 기존 Fade/Scroll/Sphere 목록은 자동 변경하지 않았습니다.
- 2번은 해당 Follower 모드를 설정한 `Level_Fade`를 Device에서 확인합니다. 측정 Scene에 Follower를 추가하지 않습니다.
- 선택 손의 파랑 손목·노랑 관절·초록 중간점이 실제 손을 따라가는지 확인합니다.
- 손을 가리거나 관절 입력을 잃으면 점과 유효 입력이 중단되는지 확인합니다.
- 1번에서는 머리를 돌려도 기록 궤적이 실공간에 유지되고, 누락 구간이 선으로 연결되지 않는지 확인합니다.
- SwiftUI 제어 창, JSON 저장·컨테이너 추출, 네이티브 링크와 렌더링을 확인합니다.

visionOS Build Support 설치와 서명이 필요합니다. Simulator에는 이 구현의 Editor 키보드 모의 입력이 없습니다. 세 동작 텍스트 안내·수동 완료는 구현되어 있으며, 왕복 자동 완료는 추가되었으며 주변 장애물 검사·전체 가동범위/후보 생성은 포함되지 않습니다. 실제 손 추종 완료 기준은 Vision Pro 검사 전까지 대기입니다.


## 6. 세 동작 수동 대체 경로 검증

기존 측정 Scene의 `Use Three Movement Flow`를 켜고 수동 경로만 검사할 때는 `Automatic Movement Completion`을 끕니다. Editor Inspector 또는 기기 SwiftUI에서 준비→손 선택→시작(머리 기준 고정)→손 인식 2초→동작별 준비 3초→측정→수동 완료(N/버튼)를 세 번 수행합니다.

- 인식/준비 중 관찰점 수가 증가하지 않는지 확인합니다. 무효 입력 후 카운트다운이 다시 시작되어야 합니다.
- Measuring에서 손을 잃어도 phase/index가 유지되고 무효 좌표를 기록하지 않아야 합니다.
- 자동 모드를 끈 이 검사에서는 N/수동 완료 외에 다음 동작으로 넘어가지 않아야 합니다.
- 다음 동작의 첫 점은 이전 동작과 다른 segment이며, JSON의 movementId 순서는 horizontalSweep/frontalArc/sagittalArc입니다.
- 마지막 수동 완료는 Completed, 전체 종료/앱 중단은 Interrupted입니다. 준비 중 전체 종료도 가능하며 시작 전으로 자동 돌아가지 않습니다.
- schema 5(기존 schema 2/3/4의 확장)의 동작별 개수·수동 완료 여부와 JSON 직렬화 왕복을 확인합니다. 빈 동작을 가짜 관찰점으로 채우지 않습니다.
- UI에 주변 공간 검사·홀드 후보 계산·추정 영역·홀드 배치 미구현 안내가 표시되어야 합니다.

`ReachMeasurementVerification.VerifyPlayBatch`에 이 항목의 자동 검사를 추가했습니다. 별도 복사본에서 동일 코드의 Play 검사와 기존 궤적/Follower 회귀 검사 통과, 기기 분기 C# 컴파일과 Swift 문법 검사를 확인했습니다. Vision Pro 네이티브 링크·실제 추적·화면 배치는 아직 미검증입니다. 수동 플로우 사용법은 [실행 안내](MEASUREMENT-STEP1-KO.md)입니다.


## 7. 휴식·재개 / 동작별 추적 품질 검사

- Measuring에서 P/휴식 버튼 → 움직이거나 T로 손을 잃어도 좌표 수와 누락 구간 수가 늘지 않아야 합니다.
- 같은 동작 재개 후 동작 인덱스/고정 원점이 같고 첫 점은 다른 segment여야 합니다. N/수동 완료는 휴식 중 무효입니다.
- 인식·준비의 누락은 trackingGaps에 포함하지 않습니다. 측정 재개 후 손을 못 찾는 기간만 무효 관측으로 기록합니다.
- gap은 처음/마지막 무효 관측 사이로 계산하며, 복구가 늦었다는 이유로 마지막 관측 이후 시간을 더하지 않아야 합니다. 한 번의 무효 관측은 duration=0입니다.
- 사용자 휴식 구간과 누락 구간을 별도로 저장하고, 동작별 missingTrackingSeconds와 userRestSeconds가 서로 섞이지 않아야 합니다.
- 종료/동작 전환에서 열린 gap, 휴식 중 전체 종료에서 열린 rest를 닫고, 초기화에서 모두 지웁니다.
- schema 5의 JSON roundtrip, 동작별 요약, 모의 입력/비정상 좌표 원인 구분을 검사합니다. 개별 관절 실패나 가림 등 원인을 합쳐진 bool에서 추정하지 않습니다.

`ReachMeasurementVerification.VerifyPlayBatch`에 위 자동 검사를 추가했습니다. 동일 코드의 별도 복사본에서 휴식/품질과 기존 세 동작·궤적·Follower 회귀 검사 통과를 확인했습니다. 기기 분기 C# 컴파일 및 Swift 문법 검사도 통과했습니다. native 링크·기기 추적·기기 UI 배치는 여전히 Vision Pro 검증 대기입니다.


## 8. 왕복 자동 완료 회귀 검사

Play 전에 Automatic Movement Completion을 켭니다. 손을 잠깐 두고 출발 위치를 정한 다음 연속으로 나갔다 돌아와 머무르는 입력을 사용합니다. 정지 입력만으로는 넘어가지 않아야 하고, 자동 감지가 어려우면 기존 수동 버튼을 사용할 수 있어야 합니다.

검증용 복사본에서 아래 항목이 통과했습니다.

- 실제 Swift 원본 RoundTripDetector를 추출해 같은 연속 입력을 실행: 0.125초 간격의 입력에서 Swift/Unity 모두 index 39에 완료.
- 정지·단일 스파이크·3초 미만 입력으로 완료되지 않음.
- 출발/지지된 최대 거리 이후 휴식·추적 누락·좌표 점프에서 감지 상태 전체 초기화. 복구 후 복귀/정지만으로 이전 이동과 합쳐 완료하지 않음.
- 유효 연속 왕복의 자동 다음 준비 전환, 마지막 동작 자동 전체 완료.
- 자동 활성 상태의 수동 대체 완료, 마지막 점의 원래 동작 라벨 보존.
- schema 5의 자동/수동 원인과 JSON 직렬화 왕복, 기존 세 동작·휴식·품질·Follower 검사 유지.
- 기기 분기 C# 컴파일, 변경 SwiftUI 문법 검사.

`[ReachRoundTrip] VERIFIED: Swift parity, no stationary/spike/short-trip completion, rest/loss/jump resets, manual fallback, final auto completion, reasons/JSON.`

실기기 검증은 아직 대기입니다. 위 결과는 해당 합성 입력의 코드 동작 확인이며 실제 센서 오차·사용자별 왕복 검출 성능을 보장하지 않습니다. 원본과 다른 초기화 정책/개발 임계값은 [실행 안내](MEASUREMENT-STEP1-KO.md)를 참고하세요.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.


## 9. 관찰 범위 요약 검사

`ReachMeasurementVerification.VerifyPlayBatch`에서 signed X/Y/Z min/max/span, 동작별 분리, 빈 기록/전부 무효/1~2점/구간·시간 연속성 부족, 정지 폭 0, 준비·휴식·비유한 좌표·시간 제외, C# 스냅샷 독립성, 실제 JSON 파일 저장·역직렬화·환경 미실시를 검사합니다. 기존 플로우/휴식/품질/왕복/Follower 회귀도 함께 실행합니다. 검증용 복사본의 Unity 6000.3.27f1 Play 검사 exit 0, UNITY_VISIONOS C# 분기 컴파일 및 SwiftUI 문법 검사 통과를 확인했습니다. 네이티브 링크/실기기 추적/Inspector의 시각적 배치는 자동 검사 범위 밖입니다. 실행 중 Unity SearchDatabase 인덱싱 예외는 기존 환경 문제로 별도 기록했습니다. [검증 기록](../Tests/STEP1-VERIFICATION.md)과 [수동 확인 절차](OBSERVED-REACH-RANGE-KO.md)를 참고하세요.
