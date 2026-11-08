# 시스템 이탈·창 닫기 복구 검증 (#97)

기준: develop `e3a6abb`(#93 포함) + #96 `58bb47e`. PR 대상은 선행 손 전환 PR #98의 브랜치다.

## 변경 및 회귀 기준

- 게임 중 타이틀의 원래 장면을 투명·입력/시스템 제어 비활성으로 유지하고 복귀 시 같은 중앙 위치에 표시한다.
- 작은 HUD의 실제 시스템 X를 닫으면 일시정지 메뉴를 제공하며 같은 Unity 몰입 장면을 유지한다.
- 큰 메뉴의 위치는 닫힌 HUD의 `WindowProxy`를 참조하지 않는다. 수정 전 Simulator에서 `swift_abortRetainUnowned` → `WindowPlacement.apply` → `restoreControls` 크래시를 재현했다. 사용자 실기기 종료와 동일 원인이라고 확정하지 않는다.
- 실제 앱 이탈은 코스 정리→타이틀→새 게임 정책을 유지한다. 진행 보존·이어하기는 후속 #100이다.

## PR 정리 후 검증 (2026-11-05)

타이틀 숨김 처리로 도달할 수 없어진 게임용 디버그 UI와 카운트다운 상태, 중복 장면 조회·전달 함수, UI 검사 중 전체 장면 덤프를 제거했다. XCTest의 강제 언래핑은 실패를 보고하는 `XCTUnwrap`으로 교체했다.

| 검사 | 결과 | 로컬 근거 |
| --- | --- | --- |
| 순수 정책·복구 정리 UUID 검사 | 147 assertions 통과 | `Tests/DevelopmentSessionRecoveryChecks.swift` |
| 실제 후처리 업그레이드·반복 안정성·잘못된 입력 거부 | 통과 | `Tests/check_session_recovery_export.py` |
| 전체 Apply 두 번 적용 | 통과 | `.local-work/recovery97-pr-{sim,device}-sync.log` |
| Simulator / Device Debug·Release Xcode 빌드 | 4개 통과 | `.local-work/recovery97-pr-{sim,device}-{Debug,Release}.log` |
| 실제 OS Home·HUD/메뉴 X 검사 | 1 test / 0 failures / 0 skipped,69.964초 | `.local-work/recovery97-pr-ui.{log,xcresult}` |

Xcode27.1 / visionOS27.0 전용 Simulator에서 `Tests/SimulatorSessionRecoveryUITests.swift`를 별도 UI 테스트 타깃으로 실행했다. 작은 HUD scene의 RealityChrome X→일시정지→같은 Unity scene/이어하기, OS Home5초→동일 프로세스/원래 타이틀 scene→새 게임, 큰 메뉴 X→HUD/메뉴 재열기/이어하기까지 검사했다. Mac 마우스·키보드·포인터 캡처나 앱 복구 함수/상태 주입을 사용하지 않았다. 중앙 타이틀과 게임 표시도 실제 녹화에서 확인했다.

녹화: `.local-work/recovery97-pr-ui.mp4`. 보기용: `.local-work/recovery97-pr-review.mp4`(2배속). 녹화 정상 마감 및 보기용 영상 전체 디코딩을 검사했다. 검증 실행기 Xcode 프로젝트·로그·영상은 로컬 산출물이며 Git에 포함하지 않는다.

## 빌드·실기기 범위

Simulator는 이전 #68 Unity/IL2CPP 콘텐츠, Device는 #96과 동일한 C#/Scene/리소스·기기 archive의 별도 사본을 재사용하고 최종 Swift/후처리를 재적용했다. 최신 develop 전체 Unity export를 새로 성공한 것으로 기록하지 않는다.

정리 전 `95df03d`의 **DYNO Recovery 97 / dev.supervision.recovery97 / build20261105.9703**은 POS Vision Pro27.2에 개발 서명·설치 exit0 및 기기 앱 목록 동일 버전을 확인했다. 기존 DYNO/Hands96은 보존했다. 이번 PR 정리 후 앱은 재설치하지 않았고, 실제 착용의 크라운/손 홈 제스처·X·손 전환은 추가 확인 대상이다. 설치 근거는 `.local-work/recovery97-stable-device-{install,app}.json`이다.

## 정책 검사 재실행

```sh
xcrun swiftc Native/AppUI/DevelopmentSessionPolicy.swift Native/SwiftCore/DevelopmentTitleMailbox.swift Tests/DevelopmentSessionRecoveryChecks.swift -o /tmp/dyno-session-checks
/tmp/dyno-session-checks
python3 Tests/check_session_recovery_export.py
```

실제 OS 검사는 Unity 출력의 앱을 설치한 뒤 visionOS UI 테스트 타깃에 `Tests/SimulatorSessionRecoveryUITests.swift`를 추가해 실행한다. Dyno1105 테스트 앱의 Bundle ID는 `com.dongsun3658.Dyno1105`다. 시뮬레이터 검사는 실제 착용 검증을 대체하지 않는다.
