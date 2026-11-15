# 개발 타이틀 증폭 끄기 검증 (#197)

2026-11-14. 기준 `39ecd17` (#194 / PR #195), 별도 `feat/#197-title-amplification-option` / `SuperVision-title-amplification`. 원격 develop은 작업 시작 시 `b74683a`. #196 작업 경로는 수정하지 않았다.

## 변경 동작

개발 타이틀의 ‘증폭 끄기’는 기본 꺼짐(기존 증폭 유지)이다. 켜면 다음 코스의 양손 장갑/홀드 접촉점을1:1로 유지하고 증폭 안내 글자·실제 손바닥 점을 생성하지 않는다. 코스 하위 밧줄·바위 구간에서도 같은 link와 선택을 유지한다. 일시정지의 기존 개인화 증폭 설정으로 덮어쓸 수 없다. 타이틀에서 끈 동안 일시정지의 증폭 스위치·상태 문구도 숨겨 표시와 실제 동작이 다르게 보이지 않게 한다. 재시작은 같은 저장 선택을 사용하고, 타이틀에서 해제하면 다음 게임에서 기존 증폭을 허용한다.

UI와 네이티브 설정 읽기 모두 기존 `DYNO_DEVELOPMENT_LAUNCHER` 조건을 사용한다. Release에서는 이 개발 옵션 UI를 컴파일하지 않고 저장된 개발 선택도 무시한다. 새 고빈도 공유 키 읽기는 없다.

## 완료한 자동 검증

- `TitleAmplificationChecks.Run`: Unity6000.3.27f1, 실제 개발 Controller/코스 생성과 디오라마 진입, 재시작(명령6), 타이틀 복귀와 재진입을 실행했다. 증폭 끄기 상태·양손 전 관절의1:1 매핑·양손 접촉 오프셋0·증폭 디버그 오브젝트 미생성·일시정지 중 재활성화 차단·재시작의 새 link·타이틀에서 다시 켜기 후 접점 매핑과 표시 복구를 확인했다. 활성 경계/잔여 오프셋은 Editor 검사에서 주입했으며 Swift/실손 출력으로 설명하지 않는다. 로그: C6 `output/amplification-title-20261114/unity-flow.log`.
- `python3 Tests/check_reach_amplification.py`: 실제 Swift 증폭 원본·측정 모델·C ABI를 production / `DEBUG + DYNO_DEVELOPMENT_LAUNCHER` 두 조건으로 각각 컴파일해 통과했다. 기본값, 끄기, 다시 켜기 및 production에서 남아 있는 개발 설정 무시를 확인했다. 기존 증폭 수학/경계/연속성/추적유실/JSON 검사도 두 구성에서 통과했다. 로그: `swift-amplification.log`.
- `DevelopmentLaunchRecoveryChecks`: 앱 시작의 임시 상태 정리가 새 설정을 유지하는지 검사했다.
- Unity 첫 임포트 중 기존 `UnityEditor.Search.SearchDatabase` 색인 예외가1회 발생했지만 제품 스택이 아니며 코스 흐름 검사는 종료코드0으로 통과했다.

## 빌드와 화면 확인

- 새 VisionOS 일반 export(`BuildOptions.None`, Development Build 꺼짐)와 `TitleEntryBuildVerification` 통과. 측정/Forest 씬, 타이틀 생성·중복 후처리·창 등록을 확인했다. AppUI41 / SwiftCore8 등록과 변경한 Swift 원본3개의 export 사본 일치를 확인했다.
- 같은 export에서 Xcode **Debug / Release, xrsimulator27.0** 전체 빌드가 모두 `BUILD SUCCEEDED`. Debug UnityFramework의 `_RC_ReachAmpDevelopmentDisabled` 실제 심볼과 C#→Swift 링크를 확인했다. Debug 앱에는 개발 설정 키가 있고 Release 앱에는 없다. Release 네이티브가 저장된 설정을 무시하는 동작은 앞의 실제 Swift 검사로 별도 확인했다.
- 전용 VisionOS27 Simulator `DYNO Amplification 197`에서 Debug 앱의 타이틀을 실행해 ‘잔디 끄기 / 나무 끄기 / 증폭 끄기’가 잘림 없이 표시됨을 화면 캡처로 직접 확인했다. 설정값을 각각 NO/YES로 주고 재실행해 스위치 두 상태를 확인했다. **자동 실행 인자로 미리 지정한 상태 비교이며 직접 클릭 검사나 실제 손 증폭 검증이 아니다.** Simulator 화면 앱이 이 환경에 없어 직접 UI 조작은 수행하지 않았다. 첫 실행의 FrontBoard 등록 지연은 재설치/등록 확인 후 재실행으로 해결했다.
- 같은 Simulator에서 Release 앱도 실행했다. 개발 설정을 YES로 전달해도 개발 옵션 없는 일반 디오라마 타이틀이 표시됨을 `release-title.png`로 확인했다.
- C6 `output/amplification-title-20261114/title-amplification-enabled.png`, `title-amplification-disabled.png`, `title-option-preview.mp4`(약10초, 두 상태 비교)를 남겼다. 게임의 진입/재시작/타이틀 전환은 위 Unity Controller 검사이고 Simulator 화면 확인과 구분한다.
- 빌드 근거: 같은 출력 폴더의 `export.log`, `xcode-debug.log`, `xcode-release.log`, `build-results.json`.

## 남은 확인

새 버전의 Vision Pro 설치·실제 손/양안 착용 검증은 수행하지 않았다. 사용자의 ‘문제없는 것 같다’는 실착 결과는 **#196 `eae5eee` / 20261114.19601**에 대한 보고이며 이번 #197 검증으로 전용하지 않는다. 바위 근접 품질 개선은 [계획](../Docs/TUTORIAL-ROCK-CLOSEUP-PLAN.md)만 작성했다.

## 2026-11-14 후속 요청 — 일시정지 절벽 표시 조절 제거

현재 부유석 코스에서 사용하지 않는 ‘절벽 표시’ 슬라이더·백분율·윤곽선/반투명 안내와 화면의 저장값 바인딩을 제거했다. 게임의 진입/퇴장 연출에 쓰는 내부 표시 기능은 유지한다. 이 변경은 `c35d342`이며 Debug/development 조건 및 Release 조건의 SwiftUI 구문 검사를 통과했다. 새 Device 일반 export와 Xcode Debug/xros 전체 빌드, 개발 서명 strict 검증을 통과했다. 실제 기기용 앱 실행 파일에서 폐기한 UI 저장 키가 없고 증폭 끄기 설정 키는 있는지 확인했다. export의 변경 Swift3개도 원본과 일치했다.

**기기 설치 완료:** 1세대 Vision Pro의 앱 목록에서 **DYNO Amp 197 / dev.supervision.amplification197 / 1.0 (20261114.19702)**를 확인했다. 기존 DYNO Rocks와 구분되는 별도 앱이다. 첫 전송의 연결 종료와 재시도 시간 초과 후 사용자가 잠금을 해제하고 원격 기기 화면을 열었다. 이후 같은 서명 앱 설치가 성공했고 앱 목록 버전까지 확인했다. 근거는 C6 `output/amplification-title-20261114/device/build-result.json`, `install-unlocked.json`, `installed-app.json`이다. 새 앱의 실제 손/착용 체감은 확인 전이다. 앞의 미설치 문단은 최초 Simulator 검증 당시 기록이다.

## 알려진 현상 — 후속 수정으로 보류

기기 사용 중 게임 시작 직후 투명한 벽에 홀드가 잠깐 보였다가 사라지고 흰 화면으로 전환되는 현상이 보고됐다. 흰 화면 이후에는 숲·디오라마와 게임에 정상 진입한다. 홀드 생성/모델 맞춤과 숨김 처리, 기기 렌더 시점 사이의 노출이 조사 후보이며 정확한 원인은 아직 확정하지 않았다. 초기 프레임 화면 재현은 위 모의 흐름 검사 범위 밖이다. 진입 연출 코드는 이 변경에서 수정하지 않았고, 이 현상은 후속 수정 대상으로 보류한다.


## 2026-11-15 후속 요청 — 게임 중 타이머 패널의 오른쪽 여유

게임 중 상시 보이는 타이머·‘일시정지’ 버튼 패널만 조금 더 오른쪽에 기본 배치한다. 버튼을 누른 뒤 열리는 일시정지 메뉴 창은 이동하지 않는다. 기존 자막 창의 오른쪽이라는 기준은 유지하고, `defaultWindowPlacement`의 배치 계산 크기만188×240→428×240pt로 늘렸다. `.windowResizability(.contentSize)`와 실제188pt 패널은 유지해 표시 크기·이동 손잡이를 함께 보존한다. 숫자는 배치 여유이며 물리적20cm 보장은 아니다. 새 설정이나 게임 내 별도 UI는 추가하지 않았다.

- 실제 C# 후처리를 실행하는 `Tests/check_session_recovery_export.py` 통과. 새/기존 export의 동일 규칙·반복 적용·타이머의 기존 cue 기준/contentSize·일시정지 메뉴의 기존 시스템 기본 배치를 확인했다.
- 기존 Device export에 정식 `SyncMeasurementExportBatch`를 적용했고, 최종 생성 선언의428×240pt와 메뉴의520×600pt 기본 배치를 확인했다. Xcode Debug/Release(xros27.0) 전체 빌드가 모두 성공했다. 로그: C6 `output/amplification-title-20261114/timer-placement/sync-final.log`, `xcode-debug-final.log`, `xcode-release-final.log`.
- visionOS27 Simulator에서 실제 `GameSnapshot`·`DevelopmentPausePanel`·고정 값 창 선언과 최종 배치 코드를 사용한 별도 미리보기를 실행했다. 같은 실행의 동일 cue를 기준으로 이전188pt와 새428pt 배치 요청을 비교했고, 타이머·버튼·손잡이가 크기를 유지하며 조금 오른쪽으로 옮겨짐을 캡처/영상으로 직접 확인했다. 상태는 phase3/환경 준비 완료를 미리 지정했고 오디오·복구 서비스는 대체했다. Unity 게임 전체 실행·직접 일시정지 클릭·실제 손/양안 착용 검증이 아니다.
- 화면 근거: 같은 폴더의 `timer-before.png`, `timer-after.png`, `timer-right-preview.mp4`(약14초). 비교를 위해 미리보기에서 타이머를 닫았다 다시 열며 실제 게임에 비교 전환은 포함하지 않는다.
- 이 배치 변경은 PR #198에 추가했다. 사용자 설치 요청 후 `d715e5d`의 Debug 개발 서명을 검증하고 Vision Pro에 **DYNO Amp 197 / dev.supervision.amplification197 / 1.0 (20261115.19703)** 업데이트 설치를 완료했다. 설치 성공과 기기 앱 목록의 새 빌드 번호를 모두 확인했다. 근거는 위 폴더의 `install.json`, `installed-app.json`, `build-result.json`이다. 새 배치의 실손·착용 체감은 사용자 확인 대기다. 게임 시작 직후 홀드 선노출은 계속 후속 수정 대상으로 보류한다.


## 2026-11-15 타이틀 간격·메뉴 순서·최초 체크포인트

- 타이틀 세 옵션을 제목 위/스위치 아래로 묶고 항목 간28pt·내부12pt 여백을 적용했다. 기존 설정과 접근성 제목을 유지한다.
- 일시정지 버튼은 기존 문구로 이어하기→체크포인트부터→처음부터→그만하기 순이다. 체크포인트부터는 초기에도 표시하며 로프 체크포인트가 없으면 현재 코스의 출발 위치로 복귀한다. 디오라마를 다시 시작하지 않고 기존 코스를 재개한다. 로프 이후 복귀는 기존 경로를 사용한다.
- 실제 Controller의 TitleAmplificationChecks에서 초기 로프 부재·이동 root 주입 후 명령14·동일 코스/진입 객체 유지·root 및 모터 높이0·Playing 재개를 확인했다. 기존 진입/재시작/타이틀/증폭 검사도 exit0으로 통과했다. 로그 checkpoint-start.log의 Unity Search 색인 예외는 제품 경로와 별개다. Swift 구문·diff 검사 통과.
- 간격 변경과 문구 정정 전 메뉴는 Device Debug/Release 빌드·서명 및 DYNO Amp197 build20261115.19704 설치/기기 앱 목록 확인을 완료했다(ui-install.json, ui-installed-app.json). 최신 문구 복구·초기 체크포인트 변경은 이 설치본에 없으며 새 전체 앱 빌드·실기기 설치/착용 검증 전이다.
