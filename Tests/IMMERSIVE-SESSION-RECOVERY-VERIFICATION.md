# 시스템 이탈·창 닫기 복구 검증 (#97)

날짜: 2026-11-05. 소스 기준: develop `e3a6abb` + #97/#96 통합 `fix/#97-device-validation`.

## 2026-11-05 실기기 피드백 후 최종 수정 / build9703

9701에서 사용자는 홈/크라운 이탈 뒤 타이틀이 우상단에 표시되고, 작은 HUD의 시스템 X가 게임까지 종료한다고 보고했다. 진행 상태 보존·이어하기는 [#100](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/issues/100)으로 분리했으며 #97은 중앙 타이틀 복귀와 HUD X를 수정한다.

- 타이틀은 게임 동안 같은 중앙 창을 투명·입력 비활성·시스템 제어 숨김으로 유지한다. 복귀 시 같은 장면을 다시 표시한다. 새 UUID/기본 배치/utilityPanel/정면 표시 요청만으로는 중앙 배치가 보장되지 않아 최종 구현에서 제외했다.
- 닫힌 HUD를 상대 배치 기준으로 사용하던 큰 메뉴에서 실제 Simulator 크래시를 재현했다. `swift_abortRetainUnowned` → `WindowPlacement.apply` → `DevelopmentSessionRecovery.restoreControls` 스택을 확인하고 해당 상대 참조를 제거했다. 사용자 실기기의 종료 원인이 같은 크래시였다고 확정하지 않는다.
- 몰입 장면이 `foregroundInactive`인 동안 일반 창만 닫혀도 Unity를 중단하지 않으며, 창 background 전환에서 즉시 일시정지/대체 메뉴를 제공한다. 실제 전체 background 이탈은 기존 타이틀 복구를 유지한다.
- visionOS26 이상에서 게임/타이틀 창의 자동 상태 복원을 비활성화한다. 버전 분기 값으로2.0 최소 지원을 유지했다.

**최종 실제 OS 검사 통과:** 전용 `DYNO 97 Window Origin` / visionOS27.0, Xcode27.1 XCTest `testHUDSystemXAndHomeReturn`, **1 test / 0 failures / 0 skipped,107.506초, TEST SUCCEEDED/exit0**. 같은 PID19181에서 다음을 검증했다.

1. 게임 중 작은 HUD scene의 실제 RealityChrome X를 눌러 일시정지 메뉴를 열고, 같은 Unity 몰입 scene 유지 및 이어하기를 확인했다.
2. 실제 OS Home 입력 후5초 체류, 같은 프로세스로 복귀했다. 복구 안내·처음과 동일한 타이틀 scene ID를 확인하고 **실제 화면에서 중앙 배치를 직접 확인**했다. 다시 게임에 진입했다.
3. 큰 메뉴에 포커스를 준 뒤 해당 scene의 실제 시스템 X를 닫고 HUD·같은 몰입 scene 유지, 메뉴 재열기·이어하기까지 확인했다.

사용자 Mac의 마우스/키보드·포인터 캡처, 앱 상태/복구 함수 주입은 사용하지 않았다. 큰 메뉴에 포커스를 주기 전 Chrome 입력이 다른 창에 전달된 실패와 실제 HUD 상대 배치 크래시도 별도로 보존했고 통과로 합산하지 않았다.

최종 근거: `.local-work/recovery97-stable-ui.log`, `recovery97-stable-ui.xcresult`, 원본 녹화 `recovery97-stable-ui.mp4`(104.747초), 보기용 `recovery97-verified-review.mp4`(약42초,2.5배속), 중앙 타이틀 `recovery97-stable-title.png`. 녹화 exit0, 보기용 영상 전체 디코딩 통과. 이전 배치 실험의 화면은 성공 근거에서 제외했다.

**자동 검사 및 빌드:** 정책147 assertions, 실제 후처리 함수 업그레이드/반복 안정성·닫힌 HUD 상대 참조 제거 검사, 실제 전체 Apply 두 번 적용이 통과했다. Simulator/Device 각각 Debug·Release 전체 Xcode 빌드가 통과했고 두 출력의 Swift38개가 최종 원본과 일치했다. 로그는 `recovery97-stable-{sim,device}-{Debug,Release}.log`, `recovery97-stable-source-check.json`이다. Simulator는 이전 #68 Unity/IL2CPP 콘텐츠, Device는 #96의 동일 C#·리소스·기기 archive를 별도 사본으로 재사용했다. 최신 develop 전체 Unity export를 새로 성공한 것으로 기록하지 않는다.

**설치 완료:** DYNO Recovery 97 / `dev.supervision.recovery97` / **20261105.9703**을 POS Vision Pro27.2에 업데이트했다. 개발 서명 검증·설치 exit0 및 기기 앱 목록의 이름/ID/버전 일치를 확인했다. 중간9702는 배치 화면 확인에서 불합격해 최종9703으로 교체했다. 기존 DYNO/Hands96은 보존했고 앱을 자동 실행하지 않았다. 실제 착용의 크라운·손 홈 제스처·HUD X·손 전환 성공은 사용자 확인 전이다. 근거: `recovery97-stable-device-{install,app}.json`, `recovery97-device-ready.json`.

아래는 최초 구현/검증/9701 설치의 이력이다. 현재 검증 상태는 위9703 기록을 기준으로 한다. 원격은 이슈 관리만 수행하며 코드 푸시·PR·병합은 하지 않았다.

## 사용자 관찰과 코드 근거

사용자는 크라운/홈 이탈 때 네이티브 창이 흐려지고 홈 앱 아이콘이 나타나며, 복귀 시 Unity 몰입 화면 없이 창만 남는다고 보고했다. 창 X 닫기 뒤 소프트락도 보고했다. 이번 작업에서 Unity 프로세스가 종료됐다는 실기기 로그는 확보하지 않았다.

기존 게임 메뉴는 재개 명령만 전송하고, 창 캐시는 실제 닫힘을 반영하지 않았다. 시작 복구는 프로세스당1회였으며 Unity 갱신이 멈추면 타이틀 정리 ACK도 받을 수 없었다. Unity3.3.1 scene delegate는 개별 창의 비활성화를 Unity 앱 전체 통지로 직접 전달하고 있었다.

## 완료한 자동 검사

- `DevelopmentSessionRecoveryChecks.swift`: **142 assertions 통과**. 모든 게임 phase의 시스템 이탈/복귀·같은 프로세스 재진입·Unity 프레임 중단·준비 유예·중복 복구 방지·최종 창 background 복구·여러 창/몰입 공간 활성 합산·시작 명령보다 우선하는 복구 정리·늦은 UUID ACK를 검사했다. UIKit/Unity를 실행한 실기기 입력 검사가 아니다.
- `DevelopmentTitleReturnChecks.swift`: 기존 UUID/오래된 ACK/지연/취소/재시도와 실제 transport 정지 검사를 통과했다. 복구 뒤 오류가 다음 게임의 다시하기를 막지 않는 검사도 포함했다.
- `DevelopmentLaunchRecoveryChecks.swift`: 기존 설정·측정 데이터 보존과 최초1회 시작 복구 검사 통과.
- `check_session_recovery_export.py`: **실제 후처리 함수**를 추출·컴파일·실행하여 타이틀/제어 창의 고정 값, 기존 출력 업그레이드, 알 수 없는 delegate 거부, 반복 적용 동일성 및 Unity 중단 전 네이티브 이탈 통지 연결을 확인했다.
- Xcode27.1 / xrsimulator27 SDK 타입 검사: 복구/게임 메뉴 및 실제 transport/mailbox/네이티브 plugin 문법·타입 검사 통과. visionOS 최소 타깃2.0을 유지했다.

## 네이티브 통합 빌드

기존 일반 Unity Simulator 출력 `arrow68-normal-export`의 **별도 사본**에 최신 AppUI/SwiftCore/변경 plugin을 반영했다. Unity의 실제 PBX/Plist 라이브러리와 실제 `SuperVisionVisionOSPostprocessor.Apply`를 사용하고, Editor 컨텍스트만 검증용으로 제공해 두 번 적용한 결과가 동일함을 확인했다. 생성 delegate와 창 등록 및 모든 대상 Swift 파일의 원본 일치도 확인했다. 원래 출력/DerivedData는 수정하지 않았다.

이 검증의 Unity/IL2CPP 콘텐츠는 이전 #68 출력에서 재사용했다. 이번 변경은 Swift·Editor 후처리이며 게임 C#과 기존 C ABI를 바꾸지 않았지만, 이를 최신 develop 전체 콘텐츠의 새 빌드로 설명하지 않는다.

- [x] 최종 원본 동기화 후 Debug 전체 Xcode 빌드 — exit0 / BUILD SUCCEEDED
- [x] 최종 원본 동기화 후 Release 전체 Xcode 빌드 — exit0 / BUILD SUCCEEDED

로그: `.local-work/recovery97-native-{Debug,Release}-verified.log`, `recovery97-native-sync-verified.log`.

최신 develop 전체 일반 export도 시도했으나 숲/지형 셰이더 처리 중 본인 프로세스만 종료했다(exit143). 변경된 네이티브 소스 검증은 위 별도 출력으로 수행했다. 새 일반 Unity export 성공으로 기록하지 않는다. 빌드가 옮기거나 변경한 XR 설정·SDK 설정은 복원하고 본인이 생성한 임시 에셋은 정리했다.

## 실행·녹화 및 남은 확인

최초 전용 `DYNO Recovery 97` 부팅은 `launchd failed to respond` / NSPOSIXError60으로 실패했다. 2026-11-05 재시도에서는 CLI 부팅에 `Invalid connectionUUID specified`/22, Device Hub에 화면 연결 시간 초과/4002 및 display identifier 없음/19가 기록됐다. 이 단계는 앱 실행 전 환경 실패다.

새 전용 `DYNO Recovery 97 Retry`(visionOS27.0)에서는 초기 화면 연결 시간 초과 뒤 compact 뷰로 전환하여 홈 화면을 확인했다. 최종 네이티브 Debug 앱 설치(exit0)·실행(PID24755)·스플래시→타이틀 표시, Device Hub의 실제 Home 버튼으로 타이틀이 흐려지고 앱 아이콘이 나오는 동작은 **직접 관찰하고 녹화했다**. Unity/IL2CPP 콘텐츠는 위 #68 재사용 빌드라는 제한이 동일하다.

직전 수동 재검증에서는 게임 진입·게임 도중 홈 복귀·X 닫기 복구가 미완료였다. 화면 내 타이틀 버튼과 홈 앱 아이콘 모두 클릭으로 전환되지 않았다. 콘텐츠 입력 모드 선택·반복/긴 클릭·포인터 캡처도 시도했으나 해결되지 않아 앱 코드의 원인으로 확정하지 않는다. 새 기기만 재시작한 뒤에도 화면 연결 시간 초과가 재발했다. 뷰어를 재연결하여 앱 재실행(PID27918)·타이틀을 다시 확인했으나 시작 버튼 입력 문제는 동일했다. 다른 작업의 기기나 공용 CoreSimulator 서비스는 종료하지 않았다.

로컬 재녹화: `.local-work/recovery97-title-home-confirmed.mp4`(H.264,3840×2160,약39초,정상 종료 및 전체 디코딩 검사), 보기용 `.local-work/recovery97-title-home-review.mp4`. 최초 녹화는 기기 종료와 겹쳐 파일이 손상되어 근거에서 제외했다. **타이틀/홈 표시 및 입력 시도 영상이며 소프트락 해결 성공 영상이 아니다.**

### 마우스를 사용하지 않은 실제 OS 입력 재검증

같은 전용 Simulator / Xcode27.1에서 별도 XCTest UI 실행기를 구성했다. 사용자 Mac의 마우스·키보드 입력, 포인터 캡처, 앱 내부 복구 함수/상태 주입을 사용하지 않았다. 설치된 최종 네이티브 앱을 외부 XCTest로 조작했다. 검사 소스는 `Tests/SimulatorSessionRecoveryUITests.swift`, 로컬 실행기 프로젝트는 `.local-work/recovery97-ui-probe/Probe.xcodeproj`다.

- **최종 검사 통과:** `testHomeDwellAndMenuXResume`, 1 test / 0 failures / 0 skipped, 67.944초, xcodebuild exit0 / TEST SUCCEEDED. 같은 앱 PID87411에서 다음 흐름을 검사했다.
- 게임 시작 후 일시정지 버튼이 활성화될 때까지 기다린 뒤 **`XCUIDevice.shared.press(.home)`로 실제 OS Home 입력**, 5초 체류, `XCUIApplication.activate()`로 복귀했다. 타이틀과 복구 안내를 확인하고 새 게임의 활성 HUD·새 몰입 장면을 확인했다. 재실행/프로세스 종료로 복구를 대신하지 않았다.
- Home 체류 중 외부에서 읽은 Unity `updatedAt`은 2초 간격의 두 관측에서 동일했다. Unity 갱신 중단 조건을 실제로 거쳤으며 네이티브 복구 함수를 호출한 모의 검사가 아니다.
- 일시정지 메뉴를 열고, 메뉴의 실제 scene ID와 연결된 **RealityChrome `CloseButton`**을 눌렀다. 메뉴가 닫히고 활성 HUD가 남는 것을 확인했다. HUD로 메뉴를 다시 열어 **이어하기를 누르고** 메뉴가 사라지며 게임 조작이 복원되는 것까지 통과했다.
- 별도 HUD X 검사(`testHUDSystemClose`)는 **실패(exit65 / 1 failure)**했다. HUD의 시스템 X가 `Disabled`로 노출되어 두 번의 해당 좌표 입력에도 창이 닫히지 않았고, 기대한 메뉴가 나타나지 않았다. 따라서 HUD X 복구는 성공으로 기록하지 않는다. 실제 닫힘이 성립하지 않은 입력 제약과 앱 복구 결함 판정은 구분한다.
- 초기 탐색 실행에는 X 후보가 여러 개라 skip한 검사가 있었다. 최종 통과는 실제 메뉴 scene ID로 특정한 별도 실행이며 skip 결과를 성공으로 합산하지 않았다.

실제 화면은 `simctl io recordVideo`로 녹화했다. XCTest 자체 screenshot API는 이 환경에서 지원되지 않아 근거로 사용하지 않았다. 최종 원본 `.local-work/recovery97-ui-final.mp4`, 보기용 `.local-work/recovery97-home-X-verified.mp4`, 로그 `.local-work/recovery97-ui-final.log`, 결과 `.local-work/recovery97-ui-final-result.xcresult`, Home 관측 `.local-work/recovery97-final-home-observations.json`. 녹화는 테스트 종료 전에 정상 마감했다.

위 실행도 **#68 Unity/IL2CPP 콘텐츠를 재사용한 최종 네이티브 통합 빌드**다. 최신 develop 전체 콘텐츠의 새 Unity export/실기기 성공으로 확대하지 않는다. 물리 크라운·손 홈 제스처, HUD/결과 창의 X 및 실기기 장시간 이탈은 남은 확인이다.

Vision Pro에서 크라운/홈 이탈→복귀→타이틀→새 게임, HUD/큰 메뉴/결과 X 닫기와 실제 렌더러 재생성이 남은 확인 항목이다. UIKit/Unity 실제 생명주기 순서와 기기 부하에서의 유예시간 적합성을 자동 검사 성공으로 대체하지 않는다. 실기기 설치/실행·해결 확인, 원격 코드 푸시/PR/병합은 수행하지 않았다.

## 재실행

```sh
xcrun swiftc Native/AppUI/DevelopmentSessionPolicy.swift Native/SwiftCore/DevelopmentTitleMailbox.swift Tests/DevelopmentSessionRecoveryChecks.swift -o /tmp/dyno-session-checks
/tmp/dyno-session-checks
python3 Tests/check_session_recovery_export.py
```

## 2026-11-05 Vision Pro 설치

사용자 설치 요청으로 `fix/#97-device-validation` / 로컬 `76f0c94`에서 #97과 #96 손 전환 수정(`58bb47e`,런타임 f815576)을 통합했다. 원격 develop/기존 작업 브랜치는 변경하지 않았다. #96의 완성된 Device export와 기기용 archive를 별도 사본으로 재사용했다. 통합 원본의 게임 C#·Scene·리소스는 #96과 동일하며 변경된 Swift와 실제 후처리를 모두 다시 반영했다. 원본 일치/후처리 반복 안정성·기존 142 assertions 및 통합 후처리 검사, xros Debug/Release 전체 빌드와 설치 앱 개발 서명 검증 통과. 새 Unity 전체 export를 수행한 것으로 기록하지 않는다.

**DYNO Recovery 97** / `dev.supervision.recovery97` / build `20261105.9701`을 POS Vision Pro27.2에 별도 앱으로 설치했다. 최초 RSD 연결 오류 뒤 재연결한 설치는 exit0이며, 기기 앱 목록에서 이름·ID·동일 버전을 확인했다. 기존 DYNO/Hands96 앱은 대체하지 않았다. 설치/조회는 명령 기반이며 사용자 Mac 마우스·키보드 조작은 없었다. 앱을 자동 실행하지 않았고 실제 착용의 홈/크라운·HUD/결과 X·현실 손 전환은 사용자 검증 전이다.

설치용 manifest와 앱 경로: `.local-work/recovery97-device-ready.json`. 근거: `recovery97-device-{Debug,Release}.log`, `recovery97-device-install-retry.json`, `recovery97-device-installed-app.json`, `recovery97-device-archive-hashes.json`.
