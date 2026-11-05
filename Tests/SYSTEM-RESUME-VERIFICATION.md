# 동일 프로세스 홈 복귀 이어하기 검증 (#100)

최초 구현 기준: develop `eecd3b3`(#93 삭제·#96 손 표시·#97 복구·#95 진입 준비 및 #109/#110 컴파일 수정 포함). 브랜치 `feat/#100-resume-after-system-exit`.

## 완료한 검사

| 검사 | 결과 / 근거 |
|---|---|
| 보관 JSON·코스 ID·세대·준비/재개 구분·콜드 시작 초기화 | `DevelopmentRetainedSessionChecks.swift` 통과 |
| 기존 전체 장면/제어 창 복구·cleanup 정책 | `DevelopmentSessionRecoveryChecks.swift` 147 assertions 통과 |
| 기존 타이틀 UUID/legacy 종료·추적 중지 | `DevelopmentTitleReturnChecks.swift` 통과 |
| 기존 첫 창 복원 | `DevelopmentLaunchRecoveryChecks.swift` 통과 |
| 실제 Unity 코스/모터의 보존·추적 준비·원점 조정·재개 | `SystemResumeChecks.Run` 통과, `.local-work/resume100-editor-5.log` |

Editor 검사는 실제 생성 코스에서 홀드1개 이상과 인정 높이0.05m 이상을 얻은 뒤 코스 인스턴스·홀드 월드 위치·남은 시간을 보존한다. 머리 추적이 유효하지 않을 때 준비/재개를 막고, 추적 원점을 이동·회전한 뒤 마지막 게임 머리 기준으로 한 번 조정한다. 새 세대에서 이전 ready를 거부하며 결과 재개는 종료 사유/결과를 유지한다. 준비 중 이탈은 타이틀로 복구한다. **공간 이탈 입력과 머리 추적은 Editor 대역이며 실제 OS 검사가 아니다.**

## 새 Unity 빌드 및 실제 OS 검사

- Unity6000.3.27f1 / 비 Development measurement+forest 씬으로 새 Simulator export가 통과했다(`resume100-sim-export-2.log`, `TITLE_ENTRY_ORDINARY_EXPORT_PASSED`). 이전 #68/#97 C#·IL2CPP 콘텐츠를 재사용한 실행이 아니다.
- 실제 후처리 Apply를 두 번 적용해 AppUI28·SwiftCore8 등록과 반복 안정성을 확인했다(`resume100-sim-sync-4.log`). 최종 AppUI 소스와 export 사본의 일치를 확인했다.
- Xcode27.1 / Simulator SDK27.0 Debug 빌드 통과(`resume100-sim-Debug-4.log`). Release 빌드도 통과했다(`resume100-sim-Release.log`).
- 전용 visionOS27.0 Simulator에서 `SimulatorSystemResumeUITests.swift`가 **1 test / 0 failures / 0 skipped,120.756초**로 통과했다(`resume100-ui-7.log`, `resume100-ui-7.xcresult`). Mac 마우스·키보드·포인터 캡처 또는 앱 상태 주입을 사용하지 않았다.

실제 OS Home→5초 체류→앱 활성화→원래 중앙 타이틀 scene의 이어하기→같은 게임 복귀를3회 검사했다. 이어하기 선택 전 표시된 시간이2초 동안 그대로이며, 재개 후에는 다시 감소한다. AX 스냅샷/입력 대기 시간을 허용하는 시계 비교도 통과했다. Home 왕복 전후6개 `launchctl` 관측의 PID는 모두27972이며, 읽기 전용 UserDefaults 샘플의 코스 ID는 모두−412다. 파일 반영 간격 때문에 모든 프레임의 정지 시간을 증명하는 샘플로 취급하지 않는다. 정확한 게임 시간/획득 진행 보존은 위 Editor 검사에서 별도로 확인했다.

이어 실제 HUD scene의 RealityChrome X→일시정지 메뉴→이어하기, 큰 메뉴의 RealityChrome X→HUD→메뉴 재열기/이어하기가 통과했다. 각 X 이후 실제 시간 진행도146→142초,134→130초로 확인했다. 코스 진행을 얻는 실손 입력은 이 OS 검사에 포함하지 않는다.

전체 녹화 `resume100-ui-7.mp4`와 보기용 `resume100-review.mp4`(2.5배속)는 `.local-work`의 로컬 산출물이다. 중앙 복귀 선택 창·동일 코스/홀드와 게임 화면 복귀를 녹화 프레임에서 직접 확인했다. 보기용 영상은 47.6초이며 정상 마감과 전체 디코딩이 통과했다. 마지막 프레임에서도 메뉴가 닫히고 같은 홀드·HUD가 표시되는 게임 복귀를 확인했다.

## 검증 중 발견한 문제

첫 새 Unity export는 복사한 Library/Bee의 누락된 플레이어 어셈블리 캐시로 `MeasurementOrigin` 링크 실패가 났다. 해당 작업 폴더의 Bee·BuildPlayerData·PlayerDataCache를 지우고 새 export를 통과했다. ShaderCache는 재사용했다. 실패 로그는 `resume100-sim-export.log`에 남긴다.

초기 OS 검사에서 메뉴 X가 닫은 창을 복구 감시가 다시 여는 현상을 확인했다. 이전 창의 늦은 표시 알림과 메뉴의 중복 키 쓰기를 제거하고 창 인스턴스 소유자를 구분했다. 재개 시 cue가 연결된 후 HUD를 열며, 플레이 상태에서 불필요한 메뉴를 미리 열지 않는다. 두 번의 추가 실패는 AX 시계 읽기/입력 대기 시간을 고정2초로 가정한 검사 오차였으며 실제 측정한 대기 시간과 AX 지연 허용으로 교체했다. 이 실패들은 최종 통과 수에 포함하지 않는다. 타이머 진행을 추가한 첫 검사에서는 Simulator 재부팅 직후 최초 공간 열기가 취소되어 오류 안내를 표시했다. 같은 프로세스의 타이틀에서 실제 시작 버튼으로 재시도한 최종 검사가 통과했으며, 이 초기 취소를 성공으로 세지 않는다.

## 최신 기준 코드에서 함께 수정한 준비 선행 조건

- Unity가 직렬화한 빈 workspace 문자열을 자료 없음으로 처리한다. 기존 null 비교만으로는 JSON 빈 문자열을 파싱해 준비에 실패했다.
- 카메라에 숨긴 홀드를 먼저 활성화해 실제 모델 접점을 맞춘 후 절벽 생성을 기다린다. 비활성 홀드의 fit을 절벽이 먼저 요구하면 준비가 실패하거나 서로 기다린다. 실제 홀드 공개 순서는 유지한다.

## 재실행

```sh
xcrun swiftc Native/SwiftCore/DevelopmentRetainedSession.swift Native/AppUI/DevelopmentLaunchRecovery.swift Tests/DevelopmentRetainedSessionChecks.swift -o /tmp/dyno-retained-checks
/tmp/dyno-retained-checks
```

Unity6000.3.27f1의 VisionOS Editor에서 `SystemResumeChecks.Run`을 batch 실행한다. 실제 OS 검사는 새 Unity 출력 앱을 설치한 뒤 visionOS UI 테스트 타깃에서 `SimulatorSystemResumeUITests.swift`를 실행한다. 앱 ID는 `com.SuperVision.DYNO`이며 XCTest의 OS Home와 RealityChrome CloseButton을 사용한다. Mac 마우스·키보드 또는 Simulator 포인터 캡처를 사용하지 않는다.

실기기의 크라운·손 홈 제스처·실손 재획득·원점 안정성은 아직 검증하지 않았다. 프로세스 종료/메모리 회수 후 이어하기는 구현 범위에 포함하지 않는다.


## 실기기 빌드 및 무선 설치 (2026-11-05)

소스 `b15e763`에서 Unity6000.3.27f1 / Device SDK / 비 Development measurement+forest 씬으로 새 export를 통과했다(`resume100-device-export.log`). Native AppUI/SwiftCore 소스와 출력 사본의 일치를 확인했다. Xcode27.1 / xros27.0 Debug·Release 빌드 모두 통과했고, 앱/UnityFramework의 `LC_BUILD_VERSION`이 실기기 `VISIONOS`임을 확인했다.

**DYNO Resume 100 / dev.supervision.resume100 / version1.0 / build20261105.1001**의 설치용 Debug 앱을 개발 서명했다. 이1001은 개인화 옵션이 꺼진 일반 모드였다. 서명 전체 검증 뒤 POS Vision Pro27.2에 무선 설치 exit0 및 기기 앱 목록의 이름·번들·버전 일치를 확인했다. 기존 앱은 제거하지 않았으며 자동 실행하지 않았다.

로컬 근거: `.local-work/resume100-device-{Debug,Release}.log`, `resume100-device-sign-final.log`, `resume100-device-platform.txt`, `resume100-device-install.json`, `resume100-device-apps-installed.json`, `resume100-device-ready1001.json`. 프로필·서명·앱 산출물은 Git에 포함하지 않는다. 실제 착용의 크라운/손 홈 제스처·원점 안정성·실손 재획득은 아직 검증하지 않았다.


## 개인화 옵션 활성화 및1002 업데이트 (2026-11-05)

사용자 요청으로 `DYNO_PERSONALIZED=1`을 지정해 실제 후처리 Apply를 두 번 실행했다. 기존1001 Device export의 같은 런타임 C#/Scene 콘텐츠를 재사용하고 개인화 설정·EXP 아이콘을 적용해 Xcode xros Debug/Release를 재빌드했다. 앱 이름/번들은 유지하고 build를 **20261105.1002**로 올렸다. 서명된 설치 파일에서도 `PersonalizedCourseExperiment=true`를 확인했다.

`SystemResumeChecks`는 개인화 모드에서 생성기 검사와 실제 `PersonalizedCourse` 사용을 확인한다. 모의 손에 측정 손바닥 메타데이터를 제공하도록 Editor 입력 어댑터를 보완했다. 첫 시도는 해당 메타데이터 누락으로 TrackingLost가 나 실패했다. 보완 후 생성195,755조건과 실제 생성 코스의 홀드1개/높이0.05008464m 진행 후 시간·홀드 위치 보존/원점 조정/재개가 통과했다(`resume100-personalized-editor-2.log`, `personalized=True`). 이는 합성 자료·Editor 대역 검증이며 실제 측정/손 입력 성공이 아니다.

무선 설치 첫 시도는 연결 재설정으로 실패했고 기기에1001이 남은 것을 확인했다. 재시도 설치 exit0 및 기기 앱 목록 **DYNO Resume 100 / dev.supervision.resume100 /20261105.1002** 일치를 확인했다. 설치/서명 근거는 `.local-work/resume100-personalized-device-{Debug,Release,sign}.log`, `resume100-personalized-device-install-2.json`, `resume100-personalized-apps-installed.json`, `resume100-personalized-device-ready.json`이다. `resume100-device-ready.json`도 현재1002를 가리킨다.

기존 Simulator OS Home/X 녹화는 개인화 OFF 일반 모드의 결과다. 개인화 ON의 실제 착용·크라운/손 홈 제스처·실손 재획득 검증은 대기다. 양손 측정 자료가 없으면 앱의 ‘더미 데이터로 테스트’를 켜서 합성 자료 기반 배치 흐름을 시험할 수 있다. 합성 자료를 자동으로 강제하지 않았다.


## PR #111 최신 develop 통합 (2026-11-05)

PR 작성 도중 #104가 develop `5d99fcf`로 병합되어 해당 변경을 통합했다. 새 측정 결과 진입/공유 `openClimbingGame`과 `UsePersonalizedCourse` 분기를 보존했다. 실측 시작 명령9/10과 충돌하지 않도록 재개 준비를 명령11로 옮기고, 이어하기에서 시작 때 선택한 왼손/오른손 transport 설정을 유지한다. 중앙 보관 패널은 측정 화면 분리 후에도 보관 상태에서 표시한다.

통합본의 일반/개인화 `SystemResumeChecks`가 모두 통과했다. 재개 준비는 공개 명령11 경로를 사용해 실제 디스패치를 검증하며, 코스 인스턴스/획득 진행/시간 보존을 확인한다. Swift 보관/정책147 검사와 실제 후처리 반복 적용도 통과했다.

#104에서 손 브리지 ABI가 변경되어 이전 C# payload와 새 네이티브를 섞은 검사 출력은 링크에 실패했다. 검증용 사본으로 한정하며 설치하지 않았다. 이어 통합 소스의 새 Unity Device export를 통과했고 xros Debug 빌드가 통과했다(`resume100-pr-merged-device-{export,Debug}.log`). Release 빌드도 통과했다(`resume100-pr-merged-device-Release.log`).

이 통합 단계까지 기기에 설치된1002와 OS Home/X 녹화는 #104 통합 전 소스의 결과였으며, 통합본의 기기 설치·OS 왕복·실손 재검증은 미수행이었다. 후속 일반 긴 코스 변경의 최신 Simulator 검증은 다음 절을 따른다. 기기1002는 이번에도 재설치하지 않았다.

## 일반 직접 시작도 긴 코스로 통일 (2026-11-05)

기존 일반 OFF 진입은 생성 코스 조건을 통과하지 않아 예전32홀드 코스를 사용했다. 직접 시작 명령1을 개인화 옵션과 관계없이 생성 경로로 연결했다. OFF는 `Resources/GeneratedWorkspaces/wide` 기본 합성 자료만 사용하고 ON은 기존 실측/명시적 더미 선택을 유지한다. 기본10.584m·seed1/7/42/73/97 무작위이며 재시작은 같은 코스, 새 게임은 새 선택이다. 측정 결과의 명령9/10은 기존 단일 손 경로를 보존한다.

- `resume100-long-default-editor.log`: 개인화 환경값 없이 생성195,755조건, 실제 명령1의 생성 코스 타입/10.584m/5개 후보 검사, 진행·시간·동일 홀드 위치 보관/명령11 재개 통과.
- `resume100-long-default-play.log`: 개인화 환경값 없이 실제 motor의10.584m 완등, 모든 B, 양손 정상/안착, 결과·재시작 시 동일 최종 접점·휴식/재개·타이틀 정리·새 게임 선택 통과. 기본 마커/방향선 생성0개도 검사했다.
- `resume100-long-personalized-editor.log`: 개인화 ON·명시적 더미 seed1의 생성195,755조건 및 진행 후 보관/재개 통과.
- `resume100-long-default-sim-export.log`: 개인화 OFF의 새 일반 non-Development Unity Simulator 출력·반복 후처리 통과. 출력 Info.plist와 설치 Debug 앱의 `PersonalizedCourseExperiment=false`, 타이틀 Swift 원본 일치를 확인했다.
- `resume100-long-default-sim-Debug.log`, `resume100-long-default-sim-Release-retry.log`: 같은 새 출력의 xrsimulator Debug/Release 전체 빌드 통과. 첫 Release 실행은 중단되어 성공 기록으로 사용하지 않고, 재실행의 exit0/BUILD SUCCEEDED를 최종 근거로 사용한다.
- `resume100-long-default-ui.log/.xcresult`: 실제 일반 시작 버튼·긴 코스 안내 확인, OS Home5초 왕복3회·원래 타이틀 창·동일 PID5969/코스−412, HUD/메뉴의 RealityChrome X와 재개 후 시계 감소 검사 통과. **1 test / 0 failures / 0 skipped,141.795초**. 게임의 게시 홀드 수58개를 확인했다.
- 최종 화면에서 Unity 홀드·절벽·실행 중 HUD를 직접 확인했다. 원본 녹화 `resume100-long-default-ui.mp4`, 전체를2.5배속으로 줄인 보기용 `resume100-long-default-review.mp4`를 `.local-work`에 보존한다. Mac 마우스·키보드·Simulator 포인터 캡처·앱 상태 주입은 사용하지 않았다.

Editor 검사는 합성 입력이며 Simulator 검사는 실제 OS Home/X와 화면 복귀를 확인한 범위다. Vision Pro의 실제 크라운/손 홈 제스처·실손/착용 검증은 미수행이다. 기존 SearchDatabase 인덱싱 예외는 로그에 남아 있으며 최종 검사 성공과 별도 이력이다. 이전 기기1002는 이 기본 진입 변경 전 설치본이다.


## PR #116 병합 후 호환 통합 (2026-11-05)

검토 중 #116이 develop `dabc09b`로 병합됐다. #111과 `DevelopmentCourseController`/`ClimbBackdropView` 두 파일에서 실제 merge conflict를 확인하고 통합했다. 직접 게임은 개인화 옵션과 관계없이 생성 코스를 사용하며, #116의 준비 시작 시 자료 출처 캡처는 그 안의 실측/합성 선택에 적용했다. 이전 짧은 코스 분기를 일반 진입으로 복원하지 않는다. 홀드 활성화는 준비 try 안에서 한 번 수행하고, 숨긴 모델의 접점 피팅 뒤 절벽을 생성한다. #116의 공백 JSON 처리·불필요한 meta 삭제도 유지한다.

- `pr116-integrated-general.log`: 일반 명령1 직후 Editor 개인화 플래그를 OFF→ON으로 바꿔도 캡처한 기본 합성 자료로10.584m/5개 후보 코스를 준비한다. 생성195,755조건·획득 진행·정확한 시간/동일 코스 보존·명령11 재개 검사가 통과했다.
- `pr116-integrated-personalized.log`: 개인화 ON·명시적 합성 seed1의 생성195,755조건·준비·획득 후 보존/재개 검사 통과.
- `pr116-integrated-export.log`: 새 일반 Unity Simulator 출력 및 실제 후처리 반복 적용 통과. 새 C++ 출력의 자료 출처 캡처 필드와 생성 코스 진입을 확인했다.
- `pr116-integrated-{Debug,Release}.log`: 새 통합 출력의 xrsimulator 전체 빌드 모두 exit0/BUILD SUCCEEDED.

#116 통합본에서 OS Home/X 자동 시나리오와 실기기 검사는 다시 실행하지 않았다. 위141.795초 OS 검사·55.533초 보기 영상은 `9972621`의 통합 전 근거다. 이번 추가 검사는 Editor 모의 입력·새 통합 빌드이며 실제 손/착용 검증을 대체하지 않는다.
