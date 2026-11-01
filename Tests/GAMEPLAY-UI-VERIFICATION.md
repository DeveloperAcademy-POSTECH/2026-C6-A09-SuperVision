# #22 게임 UI 검증

2026-10-31 · 브랜치 feat/#22-gameplay-ui

- Unity 6000.3.27f1 `DevelopmentCourseChecks.Run`: exit 0 / DEVELOPMENT_COURSE_CHECKS_PASSED. 입력 부족 거부, reveal→3초 준비+시작 표시, 휴식/재개 판정, 휴식 중 시간 정지, 그만하기→종료→결과, 중복 종료 무시, 재시작 시 180초 복구, 큰 합성 시간 경과로 0초 종료를 확인했다. 실제 3분 대기나 실손 검증은 아니다.
- visionOS 27 Simulator SDK의 GameplayViews.swift 독립 타입 검사: 통과.
- Unity SearchDatabase의 기존 인덱싱 IndexOutOfRangeException이 로그에 있었으나 위 자동 검사는 통과했다. 앱 런타임 오류와 구분한다.
- 새 Unity Simulator Export: DEVELOPMENT_LAUNCHER_EXPORT_PASSED. 커스텀 dim 셰이더의 일반/양안(STEREO_INSTANCING_ON) Metal 변형 컴파일을 확인했다.
- Xcode Debug: BUILD SUCCEEDED. 설치 성공. 기존 앱을 보존하기 위해 로컬 출력만 별도 bundle `org.dyno.gameplay-ui.dev` / 표시 이름 `DYNO UI #22`로 바꾸었다. 이 개인 테스트 설정은 공유 코드에 포함하지 않는다.
- Simulator 첫 실행은 xpcproxy_sim의 dyld shared-cache mmap에서 약 3분 지연됐으나 이후 앱이 실행됐다. Device Hub 실제 화면에서 테스트 신호 기반 준비·카운트다운·타이머·휴식/재개·그만하기→결과·재시작·모의 완등/시간 종료→결과를 확인했다. 초기 반복 openWindow로 HUD가 여러 개 생기는 문제를 발견해 단일 창 유지/중앙 메뉴 배치로 수정했고 수정본 화면에서 중복이 사라진 것을 확인했다.
- 72초 녹화: `.local-work/gameplay-ui-flow-v2.mp4`. 테스트 자동 신호는 로컬 Xcode Export에만 주입했으며 Git 원본에는 없다. 실제 버튼 마우스 클릭은 action 전달을 확인하지 못했으며 녹화를 실제 클릭 성공 근거로 사용하지 않는다. 테스트의 완등·시간 종료 화면은 모의 종료다. 실제 0초 로직은 위 Unity 합성 시간 검사와 구분한다.
- Debug/Release 최초 빌드와 단일 창 수정본 빌드 통과. 로컬 자동 신호를 제거하고 최종 원본을 다시 복사한 Debug/Release도 모두 BUILD SUCCEEDED. 최종 Debug 앱을 별도 bundle에 재설치하고 자동 신호 없이 실행했다.
- 실제 시선/핀치·실손·실기기·효과음 청취는 미검증. BGM 음원이 연결되지 않아 배경음 Slider는 설정/연결 지점만 제공하며 실제 BGM 소리는 검증하지 않았다.

## 디졸브 후속 (2026-10-31)

- 중앙 UI를 항상 살아 있는 ZStack으로 유지하고 phase identity의 opacity transition(0.25초), 준비 숫자 contentTransition(0.18초), HUD 강조(0.25초)와 링 보간(0.1초)을 적용했다. 시스템 동작 줄이기 설정에서는 중앙 UI 전환을 0.12초로 단축한다. Unity 장면 dim은 _Opacity를 unscaledDeltaTime으로 0↔0.4, 0.25초에 걸쳐 갱신한다. 게임 시간·판정 상태 전환은 지연하지 않는다.
- 새 Unity Export 성공, Simulator Debug/Release 빌드 통과, SwiftUI 타입 검사 통과. 기존 게임 규칙은 변경하지 않았다.
- Device Hub 화면·녹화 프레임에서 패널이 투명→반투명→불투명으로 나타나는 중간 단계와 장면 dim 변화를 확인했다. 로컬 테스트 신호로 시작/휴식/재개/종료/결과/재시작을 진행했다. 사용자 클릭·실손·실기기 체감은 미검증이다.
- 전체 녹화 `.local-work/gameplay-ui-dissolve.mp4`(약94초), 핵심 구간 `.local-work/gameplay-ui-dissolve-review.mp4`(약55초). 녹화용 신호를 Export에서 제거하고 최종 Debug를 다시 빌드했다. 원본 소스에는 자동 조작 코드가 없으며 원격 푸시/PR은 하지 않았다.

## 타이머/중앙 메뉴 창 분리 (2026-10-31)

- 사용자 확정에 따라 타이머는 시스템 손잡이 숨김, 중앙 휴식/결과 패널만 손잡이 표시. 시작/종료 자막은 별도의 입력 비활성 창으로 분리했다. 이전 1100×660 투명 컨테이너를 제거했다.
- 새 Unity Export 성공, Swift 타입 검사 및 최종 원본 Simulator Debug/Release BUILD SUCCEEDED. 창 등록 원본은 DevelopmentLauncherExport.cs이다. 처음 상대 배치 시 타이머가 너무 오른쪽에 생겨 배치에 실제 크기를 명시하는 방식으로 수정했다.
- Simulator 실제 화면/모의 신호: 플레이 때 중앙 아래 손잡이 없음, 타이머 아래 손잡이 없음, 휴식/결과 패널 바로 아래 손잡이 표시 확인. 휴식→재개 및 두 번의 재시작/모의 종료 과정에서 중복 창 없음 확인. 메뉴 퇴장은 opacity 전환 후 0.4초에 닫히며 최신 상태를 검사한다.
- 녹화 `.local-work/gameplay-ui-split-v2.mp4`(약87초), 앞부분 60초 `.local-work/gameplay-ui-split-review.mp4`. 자동 조작은 로컬 Export에만 사용 후 제거하고 최종 원본 Debug 앱을 재설치/실행했다.
- 시뮬레이터 마우스 클릭·실제 시선/핀치·실기기·사용자 손잡이 드래그와 메뉴 수동 닫기/재열기 검증은 미완료. 코드상 수동 메뉴 닫기는 자동 재개하지 않고 타이머 버튼으로 재열기를 제공한다. 자막 창은 allowsHitTesting(false)이며 실손 입력 통과는 실기기 확인 대상이다.

## 재시작 위치 누적 수정 (2026-10-31)

- 사용자 제보: 다시하기를 반복할 때 패널들이 위로 이동했다. 이전의 중복 창 없음 확인은 위치 안정성을 보장하지 못했다.
- Preparing/Dissolving도 게임 방문으로 취급해 재시작 시 창을 닫거나 다시 열지 않는다. 중앙 휴식/결과는 520×600으로 고정하고 숨긴 동안 마지막 내용을 유지하며 입력/시스템 손잡이를 비활성화한다. 자막 창이 연결된 뒤 타이머를 열어 최초 상대 배치의 경쟁도 피한다. 숨김 후 같은 휴식 상태로 돌아오면 버튼 대기 상태도 초기화한다.
- 최종 원본 Simulator Debug/Release 빌드 통과. Device Hub 실제 화면과 녹화에서 로컬 모의 명령으로 4회 연속 재시작(총 5회 플레이/결과)을 확인했다. 로그의 창 열기는 자막/타이머/메뉴 각각 한 번, 반복 중 닫기는 없었다. 첫/후반 휴식·결과 화면에서 누적 상승 없이 같은 위치를 유지했고 플레이에는 중앙 손잡이, 타이머에는 손잡이가 없었다.
- 핵심 녹화: `.local-work/gameplay-ui-stable-restart-review.mp4`(78초). 전체 원본은 `.local-work/gameplay-ui-stable-restart-v2.mp4`. 실제 버튼 클릭·시선/핀치·실기기는 미검증이며 자동 명령은 로컬 Export에만 주입한 후 제거했다.
- 자동 명령 없는 최종 Debug 앱을 별도 `DYNO UI #22` bundle에 재설치/실행했다. 원본 #17 체크아웃의 작업 트리는 변경하지 않았으며 푸시/PR은 하지 않았다.

## #23 시드 등반 코스와 PR #24 사전 통합 (2026-10-31)

- PR #24의 `7888ec4`를 #23 브랜치에 병합합니다. 케빈 측정과 헨젤의 홀드 소스·프리팹은 변경하지 않습니다. 원격 PR 병합/푸시는 하지 않았습니다.
- Phase 7 충돌을 #22의 종료 표시(7) → 결과(8)로 통일하고, `VerticalClimbMotor.Completed`·사용 홀드 수·모의 입력 여부를 연결했습니다. 완료 홀드 대신 실제 상승에 기여한 ‘당긴 홀드’ 수를 표시합니다. 타이틀 복귀는 Unity 정리 응답 뒤 공간을 닫습니다.
- Unity Play 자동 검사 통과: 입력 검증, 카운트다운 3초+시작 0.6초, 32개 코스 모의 완주 5.292m, 입력을 바꾸는 동안 휴식 시 시간/높이 유지, 재개 때 과거 변위 미보상, 반복 재시작 초기화, 그만하기, 시간 종료, 종료 이유 보존, 결과와 타이틀 정리. 로그: `.local-work/ui-integration-play.log`.
- 자동 입력 없는 원본 Export의 Simulator Debug/Release 모두 BUILD SUCCEEDED. 로그: `.local-work/ui-climb-normal-debug.log`, `.local-work/ui-climb-normal-release.log`.
- Device Hub 화면/녹화 검증은 별도 로컬 테스트 앱에서 모의 손 입력과 UserDefaults 자동 명령을 사용했습니다. 휴식·재개·처음부터·그만하기·모의 시간 종료·완등 결과·타이틀 복귀를 확인했습니다. 휴식 3초 동안 remaining이 정확히 유지됐으며, 재시작마다 높이 0/180초/사용 홀드 0으로 돌아왔습니다. 한 게임 공간에서 네 차례 플레이하는 동안 타이머·메뉴가 누적 이동하거나 중복 생성되는 모습은 없었습니다.
- 마지막 완등은 종료 명령으로 주입하지 않았습니다. 모의 손이 팀 홀드를 실제로 잡고 당겨 5.292m에 도달했고, 결과는 완등(reason=3), 당긴 홀드 31/32, 모의 입력으로 표시됐습니다. 시작 홀드 2개 중 하나만 사용하므로 32개 전부 사용을 요구하지 않습니다. 종료 시간은 74초, 남은 시간은 약 105.35초였습니다.
- 녹화: `.local-work/ui-climb-integrated-raw.mp4`; 핵심 흐름: `.local-work/ui-climb-integrated-review.mp4`. 속도를 바꾼 구간과 모의 입력/자동 명령임을 영상에 표시합니다. 시뮬레이터 클릭 도구가 visionOS 버튼에 입력을 전달하지 못해 실제 버튼 클릭 성공으로 보고하지 않습니다. 0초 판정은 합성 시간 검사이며 녹화의 시간 종료 화면은 명시적인 모의 종료입니다.
- 최종 일반 앱 `DYNO Climb 23`을 별도 로컬 bundle에 설치·실행했습니다. 일반 Export에는 `SeededRecordingPilot`/`RecordingCourseReplay`와 자동 SwiftUI 명령이 없음을 확인했고 녹화 앱은 제거했습니다. 실제 손·기기·시선/핀치·메뉴 수동 닫기/재열기·효과음 청취는 미검증입니다. 배경음 클립도 미선정입니다.


## PR #24 결과 → 타이틀 응답 확인 (2026-11-01)

- 실제 AppUI 대기 코드와 UnityFramework 요청 보관 코드를 함께 컴파일하는 `DevelopmentTitleReturnChecks.swift`를 추가했다. 이전 phase=0/응답 무시, 중복 요청 방지, 소비와 완료 구분, 정상 응답, 시간초과, 재시도, 이전 요청의 늦은 응답, 취소 및 미소비 요청 제거를 검사한다.
- 실행: `swiftc -parse-as-library Native/AppUI/DevelopmentTitleReturn.swift Native/SwiftCore/DevelopmentTitleMailbox.swift "DYNO unity/Assets/Plugins/Native/ReachUnityTransport.swift" Tests/DevelopmentTitleReturnChecks.swift -o /tmp/dyno-title-return-checks && /tmp/dyno-title-return-checks`.
- Unity `DevelopmentCourseChecks.Run`은 결과에서 타이틀 정리 요청 후 즉시 응답하지 않는지, 후속 프레임에 코스 GameObject의 지연 파괴가 끝난 뒤 응답하는지 추가 확인한다.
- Swift 요청/응답 검사 및 부모 PR #21의 출력 정리 회귀 8개 통과. Unity Play 검사 `DEVELOPMENT_COURSE_CHECKS_PASSED`/exit 0, AppUI·네이티브 플러그인의 visionOS Simulator 타입 검사 통과. 새 Unity Export는 `DEVELOPMENT_LAUNCHER_EXPORT_PASSED`/exit 0이며 AppUI=21·SwiftCore=1 자동 등록과 원본/사본 일치를 확인했다. 기존 SearchDatabase 인덱싱 예외는 Editor 로그에 남아 있으며 게임 검사 실패와 구분한다. 동일한 새 Export(`.local-work/title-return-export`)의 visionOS 27 Simulator SDK Debug/Release 모두 `BUILD SUCCEEDED`/exit 0이며 두 Framework 바이너리에서 `RC_DevelopmentAcknowledgeTitleReturn` 심볼을 확인했다. 이번 수정의 Simulator 화면·실손·실기기 검증은 수행하지 않았다.
