# Issue #32 Step 1 — 자동 완료 오류 진단 및 수정

기준: `feat/#32-reach-measurement-flow`, HEAD `6bfcd28580bea502da1143aa7e63b54a477a7fed` + 미커밋 변경. 2026-11-01.

## 1. 확인된 오류와 수정

### A. 데모의 파란 출발점 불일치 — 수정

기존 `ReachSession.run`은 `initialHandWorld + roundTripPoint(t) * scale`로 가상 손을 만들었다. `roundTripPoint(0)`과 `roundTripPoint(1)`은 원점이 아니므로, 측정 후 손이 돌아와도 파란 출발점에서 수평/정면 약 40cm, 시상 약 45cm 떨어졌다. 기존 5~8cm 복귀 반경 안에 들어오지 않아 자동 완료되지 않았다.

새 `demoPalmPosition(progress:)`는 **고정된 `movementStartWorld` + (현재 궤적 − 첫 궤적)의 변환값**을 반환한다. 원래 동작/스케일/12초 데모 시간과 머리 기준 축을 유지한다. 동작별로 출발점을 새로 선택했을 때도 이전 `initialHandWorld`를 기준으로 돌아가지 않는다. 실제 손 입력에는 적용되지 않는다.

좌우 세 동작 각각 시작/끝 일치와 실제 production helper 입력의 자동 완료를 테스트했다. 평행 이동/회전된 머리 기준과 새 동작 출발점도 확인했다. 과거 잘못된 식은 negative control로 남겨 어떤 오류를 잡는 테스트인지 보존했다.

### B. 짧은 환경 차단 시 체류 연속성이 남는 문제 — 수정

기존 `record`는 약 0.09초마다 legacy sample/왕복 판정을 갱신하고 그 안에서 환경 차단 시 `invalidateContinuity()`를 호출했다. 두 record 사이의 센서 tick에서만 차단됐다가 해제되면 이 호출을 건너뛰었다. 따라서 이전 복귀·체류가 이어져 잘못 완료될 수 있었다.

환경 차단이 관측된 tick에서 즉시 `invalidateContinuity()`를 호출하도록 했다. 출발점·이미 확인된 최대 이탈값은 유지하고 복귀/체류 연속성만 끊는 기존 함수를 재사용한다. 차단 이후 새로 관측된 왕복은 정상 완료된다.

수정 전 HEAD에 같은 측정 중 입력을 주입해 `brief-environment-loss-clears-dwell` 실패를 확인했고, 수정 후 통과했다. 이 수정은 **미완료뿐 아니라 잘못된 완료를 방지하는 경계 수정**이다. 환자가 경험한 자동 완료 실패의 원인이라고 입증한 것은 아니다.

### C. 실기기 실패 원인을 구분할 진단 부재 — 진단 추가

`RoundTripDetector.Diagnostic`, `ReachSession.automaticCompletionDiagnostic`을 추가했다. 판정식/임계값은 바꾸지 않는다.

- 손/머리/provider/관절 유효성 및 거부 이유.
- 마지막 source age, 실제 tick 간격, detector 관측 간격.
- 고정된 월드 출발점, 거리, peak, 복귀 반경, 이탈 여부, 복귀 이동/여부, dwell 및 최소 관측 시간.
- 면 관측 여부/개수, `environmentUnobserved`와 `environmentConflict`의 구분.
- 휴식, 최소 이탈 부족, 복귀 미관측, 영역 밖, 체류 대기, 완료 등 현재 차단 이유.
- 팔/동작/frameID, 합성 입력 여부.

메모리에는 최신 snapshot 한 개만 유지한다. Debug 빌드에서 Xcode Scheme → Run → Arguments Passed On Launch에 `--reach-auto-diagnostics`를 켜면 `[ReachAuto]` JSON 로그가 약 1초마다 나온다. 완료 시에는 추가 한 줄을 남긴다. 인자를 끄면 콘솔 직렬화는 수행하지 않는다. **환자 raw/workspace JSON에 진단 필드를 추가하거나 주기적 디스크 저장을 재도입하지 않았다.**

source age와 Swift polling 간격은 원시 ARKit 공급자 주기 자체의 측정값이 아니다. source timestamp는 현재 어댑터가 packet 수신 시각/age로 구성하는 기존 값이다. 이를 근거로 실제 공급자가 몇 Hz인지 단정하지 않는다. Debug 로그만 추가했으므로 Release 콘솔 수집은 이번 범위에 없다.

## 2. 원인별 판정

| 분류 | 확인 내용 | 상태 |
| --- | --- | --- |
| 손 추적 | 손/머리 손실 시 기록 제외 및 detector 연속성 초기화. 복구 위치에서 정지만 해서는 완료 안 됨 | PASS 합성 테스트 / 실제 환자 추적 NOT TESTED |
| 센서 관측 간격 | 0.5초 입력 공백은 기존 0.4초 조건을 넘어 자동 완료 못 함. raw 30Hz와 legacy/detector 약 10Hz를 구분해야 함 | PASS 합성 재현. 실제 공급자 지연 NOT TESTED |
| 출발점 | 데모의 40~45cm 오프셋, 다음 동작의 새 출발점 기준, 회전 축 | PASS 수정/회귀 |
| 복귀 판정 | 정지·작은 움직임·짧은 체류·손실 후 순간 복귀는 완료 안 됨. 정상 왕복 완료 | PASS. 기존 임계값 유지 |
| 환경 차단 | 면 미관측/실제 표면 근접 모두 기존 정책상 자동 완료 차단 | PASS 합성 재현. 정책 유지 |
| 환경 차단 경계 | record 사이의 한 tick 차단도 기존 dwell을 끊어야 함 | 수정 전 FAIL → 수정 후 PASS |
| 실제 사용자의 미완료 | source age/관절/환경/거리/dwell 로그가 아직 없음 | NOT TESTED. 원인 확정 불가 |

면 미관측을 안전하다고 간주하거나 경고만으로 바꾸지 않았다. 면 미관측 상태에서는 **여전히 자동 완료가 멈출 수 있다.** 이를 허용할지 여부는 후속 정책 논의이며 이번 수정으로 조용히 우회하지 않는다.

## 3. 변경 파일

Production 변경은 두 파일뿐이다.

- `Native/AppUI/ReachMeasure/ReachSession.swift`: 고정 출발점 데모 helper/호출, 환경 차단 tick 처리, 진단 snapshot 및 opt-in Debug 로그.
- `Native/AppUI/ReachMeasure/ReachGeometry.swift`: 읽기 전용 detector 진단, 관측 간격 계측. 왕복 임계값/반경/체류 판정식 유지.

기존 미추적 QA 파일 중 이번에 수정한 파일:

- `Tests/ReachFlowPreview/AutomaticCompletionChecks.swift`: 데모 6개·시작점·환경 단절·진단 회귀 보강.
- `Tests/ReachFlowPreview/check_automatic_completion.py`: 수정된 production helper를 검사. 과거 오류 재현만 성공으로 취급하던 guard를 교체.
- `Tests/ReachFlowPreview/PreviewApp.swift`: QA 자체의 보정 궤적/수동 tick 대신 production `ReachSession.run()` 데모 루프를 실행. 양팔 전환 전에 runner 종료 대기.
- `Tests/ReachFlowPreview/build_preview.py`: 선택 소스에 이번 helper가 없는 경우 명시적으로 중단.
- `Tests/ReachFlowPreview/README.md`: 현재 입력 경로/제약/진단 실행법 정리.

`run_preview.py`와 `inspect_video.swift`는 기존 파일을 변경하지 않았다. 이번 QA 폴더 전체가 아직 Git 미추적 상태이므로 커밋 파일 선택 시 구분해야 한다. 기존 `Docs/REACH-WINDOW-FLOW-*` 두 파일은 수정하지 않았다. 과거 검증 증거를 이번 수정 결과로 덮어쓰지 않았다.

## 4. 테스트/빌드

| 실행 | 결과 | 범위 |
| --- | --- | --- |
| `check_automatic_completion.py` | 58/58 PASS | 정지/작은 이탈/짧은 dwell/느린 관측/손실/휴식/머리 손실, 좌우 데모/새 기준/환경 경계/진단, 6회 자동 완료·저장 |
| `check_reach_data_flow.py` | 10개 시나리오 그룹 PASS | 중복 저장, Final 실패/재시도, 공간 종료, 기록 보존, legacy JSON |
| `check_reach_parity.py` | 상태 회귀 PASS + 기하 1,474개 PASS | 고정 좌표/준비 버튼/카운트/휴식/기존 판정 |
| `check_reach_workspace.py` | PASS | 양팔·공통 frame·자동 완료·관측 그래프·제외 데이터·JSON/store·좌표 guard |
| `build_preview.py` | visionOS 26.5 Simulator 빌드 성공 | 실제 SwiftUI/세션/Store, Debug 로그 코드 포함. Unity player 빌드 아님 |
| `run_preview.py` | PASS: 6회 automaticRoundTrip, 3+3, requests/writes=6, builds=1, saved=true | 실제 production run 데모 → 왼팔 3개/오른팔 3개 → Final 저장 |
| Vision Pro 설치·실측 | NOT TESTED | 서명/권한/실제 관절·환경·Unity 렌더 |

Simulator 컴파일 시 도구체인의 sysroot/target 경고가 남지만 빌드는 성공했다. 이번 작업에서 새 Unity export/서명된 Xcode player 빌드는 수행하지 않았다. Simulator는 독립 QA 앱, 합성 손/머리·공간 입력이며 실제 Unity XR 공급자를 검증하지 않는다.

재현 명령(저장소 루트; output은 존재하지 않는 새 폴더):

```sh
python3 Tests/ReachFlowPreview/check_automatic_completion.py --output "$TMPDIR/ReachAuto32-new"
python3 Tests/check_reach_data_flow.py
python3 Tests/check_reach_parity.py
python3 Tests/check_reach_workspace.py
python3 Tests/ReachFlowPreview/build_preview.py --output "$TMPDIR/ReachAuto32-ui-new"
python3 Tests/ReachFlowPreview/run_preview.py --app-output "$TMPDIR/ReachAuto32-ui-new" --output "$TMPDIR/ReachAuto32-run-new" --device <visionOS-simulator-UDID>
```

현재 HEAD 자체에는 새 helper가 아직 없으므로 현 작업 트리로 실행해야 한다. 커밋 후 `--ref`를 쓰려면 이번 수정이 포함된 커밋을 지정한다. 오래된 분석 도구와 새 source를 섞어 과거 재현이 유효한 것처럼 보고하지 않는다.

## 5. 유지한 정책과 후속 영향

- 왼팔→오른팔, 각각 수평/정면 호/시상의 여섯 동작 유지.
- 자동 완료 후 다음 동작의 **안내 단계**로 전환. 실제 모드의 ‘이 위치에서 준비’ 버튼은 유지한다. 이번에 완전 무조작 흐름을 구현한 것은 아니다.
- 5~8cm 적응 반경, +2cm 이탈, 복귀 이동/비율, 0.6초 체류, 최소 3초 및 0.4초 연속성 조건 유지.
- 약 30Hz 추적/raw 규칙, 비측정 상태의 이벤트 기록, 동작 완료 Checkpoint 및 여섯 동작 후 Final 계산·저장 유지.
- 새 측정은 새 session/attempt/frame, 과거 미완료 재개/좌표 결합 없음. 실패 데이터 메모리 보존/재시도 유지.
- raw schema 1/report schema 16, workspace/state/current와 Unity DTO/Reader 변경 없음.
- Figma UI, Window/mixed 구성, 영상 노출 정책, 자동 준비, 시상면 정의, 클라이밍 연동은 변경하지 않았다.

다음 UX 단계는 이번 판정·저장 callback을 재사용해야 한다. 영상 종료나 화면 애니메이션이 별도로 완료/저장을 호출하면 안 된다. 실제 자동 완료 실패가 면 관측 때문이면 버튼 제거만으로 해결되지 않는다. 환경 정책/실기기 입력 로그 확인을 먼저 진행한다.

## 6. 실제 Vision Pro 확인 절차 — 모두 미실행

1. 수정된 Native 원본을 export 후처리로 Xcode에 반영하고 Debug로 실행한다. generated Xcode만 수정하지 않는다. `--reach-auto-diagnostics`를 켠다.
2. 선택한 팔의 준비 버튼으로 시작점을 확정한 뒤 손을 이동한다. `[ReachAuto]` start/frameID가 해당 동작 내 고정인지 확인한다.
3. 왼팔 3개/오른팔 3개에서 정상 이탈·복귀·체류를 수행한다. 각 동작 완료 이유와 callback/Checkpoint 요청이 한 번인지, 마지막 Final이 저장됐는지 확인한다.
4. 손 가림·관절 누락·provider 지연·head 누락을 구분한다. source age/tickInterval/detector observationInterval을 함께 확인한다. 손실 후 순간 복귀만으로 완료되지 않아야 한다.
5. 면 미관측과 실제 손 주변 표면 근접을 각각 재현한다. blocker가 다른지 확인한다. 차단이 해제돼도 이전 dwell만으로 완료하지 않아야 하며 새 유효 왕복으로 완료돼야 한다.
6. 휴식·수동 완료·공간 종료를 각각 확인한다. 기존 기록/저장 정책과 왼팔 종료 직후 오른팔 전환 보호를 유지해야 한다.
7. 검증 자료: Xcode `[ReachAuto]` 로그, 팔/동작·완료 시각, 해당 attempt의 raw/workspace/state/current. 민감한 raw를 불필요하게 저장소에 커밋하지 않는다.

## 7. 첫 커밋 권장 범위

- Production 두 Swift 파일.
- `Tests/ReachFlowPreview/` QA 도구 7개: AutomaticCompletionChecks.swift, check_automatic_completion.py, PreviewApp.swift, build_preview.py, run_preview.py, README.md, inspect_video.swift. 기존 QA 기반이 미추적 상태이므로 새 클론에서 재현 가능하도록 포함하는 권장안이다. 영상 검사 도구가 불필요하면 해당 파일과 README의 선택 명령을 함께 후속 정리할 수 있다.
- 이 문서와 `Docs/REACH-AUTO-COMPLETION-STEP1-EVIDENCE.json`.

기존 미추적 Window 사전 분석 보고서, 임시 JSON/영상/빌드 출력, Unity 생성물, unrelated 콘텐츠는 이 첫 커밋에 포함하지 않는 것을 권장한다. QA 전체 약 495줄은 이전 작업에서 만든 기반을 포함한 수치이고 production diff가 495줄이라는 뜻은 아니다.

제안 메시지:

```text
[fix/#32] 도달 범위 측정 자동 완료와 데모 출발점 수정

- 고정 출발점 기준으로 데모 왕복 궤적 보정
- 센서 tick 사이 환경 차단 시 복귀·체류 연속성 초기화
- 자동 완료 차단 사유 진단 및 production run 기반 QA 보강
```

이 보고서의 검증 시점에는 Commit/Push를 실행하지 않았다. 이후 사용자 승인에 따른 첫 작업 커밋과 두 번째 작업은 별도 이력으로 구분한다.

실행 결과 파일: [Simulator 최종 화면](</Users/ds/Documents/ChatGPT/C6(클라이밍)/ReachAuto32-Step1-2026-11-01/final-result.png>), [자동 검사](</Users/ds/Documents/ChatGPT/C6(클라이밍)/ReachAuto32-Step1-2026-11-01/automatic-cases.json>), [Simulator 결과](</Users/ds/Documents/ChatGPT/C6(클라이밍)/ReachAuto32-Step1-2026-11-01/preview-result.json>). 이번에는 새 동영상을 녹화하지 않았다.
