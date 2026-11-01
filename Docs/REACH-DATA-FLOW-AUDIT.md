# Issue #30 — ReachMeasure 데이터 기록·저장 흐름 추가 검증

> 이 문서는 **수정 전 감사 기록**입니다. 아래 FAIL/권고는 당시 기준이며, 확정된 재측정 정책과 F1~F4 수정·후속 결과는 [저장·기록 조회 정책 및 수정 보고서](REACH-DATA-FLOW-POLICY.md)를 참고하세요. 과거 측정치/실패 증거는 보존합니다.

**결론: 합성 테스트에서 복구 통계·저장 목록·공간 종료 경합 문제가 재현되었다. 재실행 후 양팔 좌표 정합은 보장되지 않는다. 현재 상태를 실환자 장시간 측정까지 검증 완료로 판단하면 안 된다.**

기능 코드를 수정하지 않았다. 테스트/검증 문서만 추가했으며 Commit/Push하지 않았다. 승인되지 않은 수정 방안을 구현 완료로 표현하지 않는다.

분류 기준:

- **PASS**: 명시한 조건에서 실제 실행으로 확인. Mac 합성 PASS는 Vision Pro PASS가 아니다.
- **FAIL**: 테스트에서 기대한 불변조건을 만족하지 못함. 음성 좌표 테스트는 '잘못된 자세에서도 공간 정합 보장'이라는 요구를 시험하며, 문서에 적힌 '동일 자세' 전제를 일부러 위반한다. 해당 전제까지 만족한 센서의 오작동을 입증한 것은 아니다.
- **RISK**: 설계/복잡도/실행 결과에서 위험이 있으나 실제 제품 장애나 기기 한계 초과는 입증하지 못함.
- **NOT TESTED**: 직접 실행하지 않았거나 해당 환경/시점의 증거가 없음.

## 1. 현재 구현과 검증 범위

- 브랜치 `refactor/#30-reach-measure-data-flow`, HEAD `20c74f1049b5259b8a7e14fab6e1f157bc847441`. 시작 시 Git 상태는 clean이었다. 분석 기준 문서는 `Docs/REACH-DATA-FLOW.md`다.
- `ReachSession.run`은 33ms sleep과 실제 처리 시간을 포함한 반복이다. 30Hz는 명목값이며 기기 실측이 아니다. phase와 무관하게 `HandTrackingService.refreshDevice`를 호출하고, tick의 **진입 상태**가 `.measuring && !isUserPaused`일 때 raw/품질 ledger를 기록한다. 정지 유효 좌표도 보존한다.
- `ReachSession.tick`의 defer → `completeMovement` → `onMovementCompleted` → `ReachMeasurementCoordinator.movementCompleted` → capture/enqueue. 자동 완료 마지막 tick은 콜백 전 기록된다. 수동 완료는 마지막 실제 poll까지 저장하며 버튼 누른 시각의 가상 손 좌표는 만들지 않는다.
- `movementCompleted`는 attempt/hand/route 중복을 막고 1~5번째 checkpoint, 6번째 final을 요청한다. 명시적 중단·재보정은 진단 checkpoint를 추가할 수 있다. 따라서 전체 앱 저장 횟수가 항상 정확히 6회라는 뜻은 아니다.
- 단일 worker와 동일 attempt당 최신 pending 하나를 사용한다. actor에서 쓰고, `current.json` 커밋 후 receipt를 반환한다. 실패는 raw/요청 ID와 함께 메모리에 남긴다. checkpoint는 `ReachWorkspaceBuilder.build`를 호출하지 않는다. 팔 종료 때 기존 `makeReport(includeEstimates: true)`의 요약 계산까지 전혀 없다는 의미는 아니다.
- 손·머리·면 센서 입력과 단조 시각을 합성했다. 실제 Swift 세션/어댑터/코디네이터/저장소/계산기를 컴파일해 실행했다. UIKit/SwiftUI 라이프사이클, Unity 렌더링, 실제 ARKit 공급자/권한은 Mac 테스트에 포함하지 않았다.
- 임시 컴파일 사본에만 tick 접근, pending 개수 조회, 저장 경계 `_exit(77)` 관찰 훅, 계산/인코딩 시간 관찰을 추가했다. 원본 소스 실행 순서·판정식은 바꾸지 않았다. `UnityFramework` import 대신 가짜 transport를 연결했으며 실제 `HandTrackingService`를 사용했다.
- 기존 보고서에 기록된 parity/geometry 1,474개 및 일반 저장 회귀/unsigned visionOS 빌드는 **이전 실행 결과**다. 이번에 다시 실행한 것으로 집계하지 않는다. 이번에는 미검증 경계 사례를 우선했다. 새 macOS Swift 실행 파일의 컴파일과 Unity Reader 배치는 직접 실행했다. 새 전체 Unity export/visionOS 앱 빌드는 **NOT TESTED**다.

## 2. 자동 테스트로 확인된 항목

상세 기대값/실제값은 `REACH-DATA-FLOW-AUDIT-EVIDENCE.json`의 `cases`와 `crashCases`에 있다.

| 분류 | 검증 | 실제 근거 / 제한 |
| --- | --- | --- |
| PASS | positioning/calibrating/movementPreview/휴식에도 추적 poll 유지, raw 0 | 실제 `run`+실제 어댑터, 합성 transport, 짧은 wall-time 실행 |
| PASS | 측정 시작 경계 1개, 자동 완료 마지막 tick 포함, 완료 후 중복 없음 | `entry-boundary`, `auto-final-tick`, `exit-boundary` |
| PASS | 누락→정지 복구만으로 자동 완료하지 않음 | `loss-no-false-completion`; 실제 손 정확도는 NOT TESTED |
| PASS | 왼팔→오른팔 각 세 동작, 완료 요청 6개, final 계산 1회 | `six-boundary-final`; 변경된 완료 규칙 없음 |
| PASS | 동일 attempt pending 1개로 병합, 누적 데이터 보존 | writer gate로 강제 겹침; 요청 3개→실제 쓰기 2회 |
| PASS | 쓰기 전 저장 중 상태, MainActor 이용 가능 | `ui-saving-before-commit`; 전체 UI 프레임 성능은 NOT TESTED |
| PASS | 실제 디렉터리 생성/포인터 파일 쓰기 오류의 throws→Result, raw 보존·재시도 | `mkdir-error/retry`, `pointer-write-error/retry` |
| PASS | NaN report 값 직렬화 오류 | `json-nonfinite`, EncodingError.invalidValue; 자연 센서 입력에서 NaN report가 생성된다는 뜻 아님 |
| PASS | 취소된 저장 task가 동기 쓰기를 완료해도 유효 snapshot 유지 | `cancel-atomic`; 취소가 IO 중단을 보장하는지는 별도 RISK |
| PASS | checkpoint/final 10개 프로세스 종료 경계 및 4개 손상/누락 loader 시험 | Mac 하위 프로세스 종료, Vision Pro OS 종료는 NOT TESTED |
| FAIL | 미완료 동작에 누락만 있었던 경우 복구 품질 합계 | frames는 잘렸지만 누락 3초가 남음 |
| FAIL | current.json 누락 시 저장 목록 발견 | direct loader는 성공하지만 list는 0개 |
| FAIL / RISK | 알려진 머리 변환 후 합친 공간 정합 | 20cm 이동→20cm, 30도 회전→약24.1cm 불일치. 수동 동일 자세 전제 위반이 감지되지 않음 |
| FAIL | 왼팔 완료 직후 닫힌 공간에서 오른팔 진입 | `closed-space-arm-switch`; 실제 UIKit 타이밍 재현은 NOT TESTED |

추적 누락 전후 segment 단절, pause/resume, interrupted/recalibrated 아카이브, final 실패/동시 retry는 기존 테스트에도 있다. **이번 실행에 없는 기존 항목은 과거 PASS 근거로만 인용**하며 실기기 확인 완료로 확장하지 않는다. 자세 확인 전체 UI 재개 경로와 실제 오래된 source 프레임의 렌더링 반응은 수동 체크리스트에 남긴다.

## 3. 추가된 테스트 및 실행 결과

추가 파일:

- `Tests/ReachDataFlowAuditChecks.swift`: 실제 Swift 구현 기반 음성·경계·오류·장시간 테스트와 Swift 생성 fixture.
- `Tests/check_reach_data_flow_audit.py`: 저장소 상대 경로/명시적 인자, 임시 컴파일, 격리된 시나리오별 프로세스, 종료/손상/성능 결과 수집.
- `Tests/ReachDataFlowReaderAudit.cs`: 격리 Unity Editor에서 Swift 생성 JSON을 기존 Reader로 읽는 추가 검사. 원본 프로젝트 Assets에는 넣지 않았다.
- 본 보고서, 기기 수동 체크리스트, 작은 JSON 증거 파일. 거대한 raw/작업공간/바이너리/개인 컨테이너는 저장소에 추가하지 않는다.

재현 명령(저장소 루트, macOS+Xcode):

```sh
python3 Tests/check_reach_data_flow_audit.py --output "$TMPDIR/ReachAudit-new-run" --strict
```

output은 기존에 없는 디렉터리를 지정한다. 현재 기대 결과는 **재현된 실패 때문에 exit 1**이며 컴파일 실패/테스트 crash와 다르다. `cases.json`, `crash-cases.json`, `metrics.json`, `environment.json`, `audit.log`를 확인한다. 실패를 숨기지 않기 위해 `--strict`를 권장한다. 수정 후 같은 테스트가 통과하는지 확인해야 한다. 경로 변경에 대응하는 `--repo`, 시간 절약용 `--skip-benchmarks`도 지원한다.

Unity 추가 검증은 격리한 프로젝트에 현재 `Assets/Scripts/ReachWorkspace` Reader 파일을 그대로 복사하고, 새 C# 테스트만 `Assets/Editor/ReachDataFlowReaderAudit.cs`로 복사한 뒤 실행한다.

```sh
REACH_AUDIT_UNITY_FIXTURES="<Swift output>/unity" \
  "<Unity Editor executable>" -batchmode -nographics \
  -projectPath "<isolated Unity project>" \
  -executeMethod ReachDataFlowReaderAudit.Run -logFile "<test log>"
```

Swift 일반/음성 검사 **26개 중 21 PASS / 5 FAIL**, 프로세스 종료·손상 검사 **14 PASS**, 장시간 시나리오 **9 PASS**(샘플 수/실행 확인), Unity Reader 배치 **7 PASS**. 합계 **56개 중 51 PASS / 5 FAIL**이며, 두 좌표 음성 FAIL은 하나의 정합 정책 문제다. Reader 배치 **7개 PASS**. 이 중 '서로 다른 revision의 두 파일이 독립적으로 읽힌다'는 검사는 파서 동작 확인이며, 쌍 무결성이 보장된다는 PASS가 아니다. 이번 Swift 출력은 실측 모드를 합성 입력으로 구동하므로 JSON `isSynthetic`은 demo 설정을 따른다. 환자 데이터로 취급하거나 기존 측정 예제로 배포하지 않는다.

Python 도구에는 개인 `/Users/...` 기본 경로를 추가하지 않았다. 모든 기존 `Tests/*.py`의 `/Users/`, 고정 `/private/tmp`/`/tmp` 문자열을 검사했으며 해당 일치가 없었다. 새 실행기도 `__file__`/인자/TemporaryDirectory를 사용한다.

## 4. 발견된 오류 및 재현 방법

### F1 — 완료 동작 복원 후 누락 시간 합계가 남는다 — FAIL

근거: `ReachSession.completedArm`(686행 이후), `restoreCompleted`.

1. 첫 동작을 유효한 정지 샘플 100tick으로 수동 완료하고 checkpoint 성공.
2. 두 번째 동작 진입 후 유효 손 없이 90tick(3초) 기록. 새 legacy samples는 0개.
3. capture 후 `completedArm`으로 완료 동작만 추출.
4. retained samples 34개, retained trackingFrames 100개로 첫 동작과 같지만 `missingTrackingSeconds`는 **0→3초**.

원인: 품질 frames/gaps는 route로 자르지만 합계 재계산은 **samples 개수가 달라진 경우에만** 한다. 추적 누락만 있는 미완료 동작은 samples가 늘지 않아 조건을 건너뛴다. 복원된 합계가 이후 결과에도 이어진다.

수정안(미적용): raw/품질 frame/route 필터 변화까지 고려해 완료 구간 합계를 복원한다. 저장된 per-frame dt가 없어 단순 시간차 재합산은 휴식/준비 간격을 포함할 위험이 있으므로 원래 합계와 맞는 규칙 및 회귀 테스트를 먼저 정해야 한다. JSON 스키마 추가는 별도 검토한다.

### F2 — 정상 revision이 있어도 포인터 누락 시 목록에서 보이지 않는다 — FAIL

근거: `ReachWorkspaceStore.list` 158행, `loadSnapshot` 168행, `ReachMeasurementCoordinator.refreshSaved`.

유효 checkpoint 성공 → `current.json`만 삭제 → 새 store에서 직접 load는 정상 복원 → list는 빈 배열. UI는 list를 사용하므로 사용자가 정상본을 선택할 수 없다. malformed pointer가 **존재**하는 경우와 다르다.

수정안(미적용): 목록 발견 정책과 loader의 fallback 정책을 맞춘다. UUID 폴더를 무조건 정상 데이터라고 표시하지 말고 유효 revision 존재 검증/오류 표시와 목록 비용을 함께 고려한다. 원래 쓰기가 pointer 전에 끝난 첫 저장의 고아 revision을 발견할지에 대한 정책도 필요하다.

### F3 — 재실행한 머리 좌표계를 기존 측정과 정합한다고 보장할 수 없다 — 음성 테스트 FAIL, 제품 사용 RISK

근거: `ReachMeasurementCoordinator.prepareRecovery/referenceLocked`, `ReachSession.confirmSeatReference/useRecoveryReference`, `ReachFrame.unityWorld/measurementPosition`.

동일 물리 세계에서 손 표식은 그대로 둔 합성 데이터로 복구하고 새 head를 0.2m 이동/30도 회전한다. 함수는 새 origin/axes/epoch를 받아들이고 **old frameID를 재사용**한다. 기존 local 좌표는 변환하지 않는다. 동일 local point의 Unity world 위치가 각각 0.2m/0.2410771m 달라지지만 registration-required가 해제된다.

이 테스트는 '동일 자세를 다시 취했다'는 안내 전제를 위반한다. 따라서 올바른 동일 자세에서 센서가 틀린다는 증거는 아니다. **환자가 그 전제를 재현하지 못한 것을 코드가 구별할 수 없고, 좌표 보존을 보장할 수 없다는 증거**다. 현재 보고서도 수동 자세 확인이 검증된 anchor 복원이라고 주장하지 않는다.

수정안(미적용): 7절의 B안(재실행 시 새 측정)을 기본으로 결정하거나, 이전/새 월드와 신체 자세 관계를 검증하는 등록·잔차·거부 정책을 설계한다. epoch 문자열 변경만으로 공간 정합을 해결했다고 판단하면 안 된다.

### F4 — 왼팔 마지막 동작 완료와 공간 종료가 겹치면 다음 팔이 닫힌 공간에서 시작된다 — 논리 FAIL, 기기 재현 NOT TESTED

근거: `ReachSession.spaceClosed`, `ReachMeasurementCoordinator.completeArmOrSession` 80행, `ReachUnityRootView.ReachUnityCoordinator.activate`.

spaceIsOpen=true로 왼팔 세 동작 완료 → 다음 프레임에서 spaceClosed → completeArmOrSession 호출. `.success(true)`, 오른손 `.checking`, `spaceIsOpen=false`다. 라이프사이클은 다음 runner를 열 수 없고 손 확인 UI에 머무를 가능성이 있다.

원인: completed left report이면 space가 닫혔어도 무조건 다음 팔로 prepare한다. scene-close가 감지된 동일 loop에서 completed 처리를 실행할 수 있다. **parent `480da1b`에도 동일한 무조건 팔 전환 분기가 있어 #30에서 새로 도입됐다고 단정하지 않는다.**

수정안(미적용): 공간 종료와 정상 팔 전환을 분리하고, 닫힌 공간에서는 다음 팔을 시작하지 않거나 재개용 명시 상태를 거친다. 기존 완료 조건/사용자 순서를 바꾸지 않는 해결책으로 별도 승인 후 수정한다.

## 5. 장시간 측정 성능 분석

환경: Apple Silicon Mac `Mac17,2`, macOS 26.7.1, Swift 6.3.3, `-O`. 원본 해시는 증거 JSON에 보관했다. **모두 합성 입력/가속 시계의 Mac 시뮬레이션**이다. 10분 루프를 실제 10분 기다린 것이 아니며 센서/렌더링/열/OS footprint를 재현하지 않는다.

| Mac 합성 시나리오 | 가상 시간 | raw | 쓰기 | capture ms | JSON ms | save ms | 공간 계산 ms | raw MiB | peak RSS MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 준비(손 누락으로 대기) | 10분 | 0 | 0 | - | - | - | - | - | 9.25 |
| 안내 대기 | 5분 | 0 | 0 | - | - | - | - | - | 9.27 |
| 휴식 | 10분 | 0 | 0 | - | - | - | - | - | 9.30 |
| 정지 측정 | 5분 | 9,000 | 1 | 2.45 | 160.02 | 168.32 | 8.52 | 22.51 | 139.83 |
| 이동 측정 | 1분 | 1,800 | 1 | 0.60 | 30.52 | 36.25 | 5.99 | 4.54 | 40.86 |
| 이동 측정 | 5분 | 9,000 | 1 | 2.52 | 163.91 | 166.09 | 117.10 | 22.68 | 140.19 |
| 이동 측정 | 11분 | 19,800 | 1 | 5.42 | 333.26 | 348.36 | 526.65 | 49.91 | 317.34 |
| 누락 반복 측정 | 11분 | 19,800 | 1 | 3.74 | 318.36 | 335.17 | 280.66 | 46.72 | 280.97 |
| 6동작 각 10분 | 60분 | 108,000 | 6 | - | 6614.57 | 14894.06 | 7821.78 | 271.76 | 2078.27 |

PASS는 예상한 raw 수와 시나리오 실행을 확인했다는 뜻이며, 이 메모리가 기기에 안전하다는 판정은 아니다. 단일 동작 공간 계산은 별도 partial builder 시험이고, 6동작만 실제 final 계산이다.

6동작 누적 저장 후 high-water RSS: 1번째 250.0MiB, 2번째 516.8MiB, 3번째 834.8MiB, 4번째 1141.2MiB, 5번째 1500.3MiB, 6번째 2077.9MiB.
최종 별도 raw 인코딩 **이전** peak 2077.9MiB; 전체 peak 2078.3MiB. 즉 전체 peak를 마지막 크기 측정용 인코딩만의 탓으로 설명할 수 없다.

측정 해석:

- 준비는 movementPreview에서 손 누락으로 준비 시간을 정지시킨 조건, 안내는 calibrating에서 대기, 휴식은 measuring에서 user pause다. 세 경우 raw 0/쓰기 0을 확인했다. 비측정 JSON 크기 1109바이트는 coordinator begin 직후의 미capture envelope이므로 '전체 이벤트 checkpoint 크기'로 인용하지 않는다.
- 단일 동작의 capture는 `progressReport` 포함 snapshot 생성 시간이다. encode는 raw만 별도로 인코딩한 microbenchmark. save는 검증/두 JSON/hash/파일 쓰기/pointer/cleanup 포함 checkpoint 전체 시간이다. **encode+save는 같은 작업을 일부 중복 측정하므로 더하지 않는다.**
- 단일 동작의 '공간 계산' 열은 같은 partial raw에 builder를 별도로 호출한 microbenchmark다. 실제 중간 저장에서 호출된 것이 아니며 store.workspaceBuildCount는 0이다. six는 실제 final 저장에 들어간 builder 시간(1회), raw+workspace 인코딩 시간의 6회 합계, 전체 저장 대기 합계다. six capture 단독값은 계측하지 않았다.
- RSS는 macOS `ru_maxrss` 바이트 기준의 **프로세스 high-water mark**다. 줄어든 현재 메모리가 아니다. 시나리오마다 새 프로세스지만 단일 동작 행은 독립 encode/build microbenchmark도 포함한다. six는 final 저장 전후 단계도 기록했으며 별도 마지막 raw encode 이전 peak를 함께 제공한다. 실제 기기 footprint나 지속 resident 값으로 인용하지 않는다.
- raw뿐 아니라 legacy samples(~0.09초), 품질 frames, event, snapshot COW, JSONEncoder/Data, 결과 그래프도 자원을 쓴다. 2초 저장 제거가 active raw/품질 배열의 무제한 길이 증가까지 해결하지는 않는다. **RISK**: 동작/세션 시간 상한이나 스트리밍 모델이 없어 장시간 메모리 상한을 보장할 수 없다.
- `ReachWorkspaceBuilder.build`의 링크 중복 확인은 기존 links를 선형 검색한다(226행). 연결이 많은 이동 자료에서 최악 O(N²) 후보 경로다. 관측된 비선형 계산 증가의 원인 후보지만 프로파일러로 전체 시간 기여를 분리한 것은 아니다. 현재 단계에서 알고리즘을 바꾸지 않는다.
- `ReachUnityCoordinator.publishDisplay`는 매 loop 전체 samples를 filter한 뒤 120개로 줄인다. 최대 trail이 120이어도 입력 탐색 비용이 상수는 아니다. SwiftUI 결과/원본 보고서 계산도 본 tick 벤치에 포함되지 않았다. 기기 지연 위험 **RISK**, 실제 프레임 시간 **NOT TESTED**.
- 동일 attempt pending 상한은 PASS지만 서로 다른 attempt 재보정 20회를 막힌 writer 앞에 만들면 pending 20개를 보존했다. 올바른 아카이브 보존 동작이며 **전체 queue 상한은 없다(RISK)**. 일반 6동작만으로 pending 무한 증가가 관측된 것은 아니다.
- 이전 `480da1b`는 `periodicCheckpoint`가 약 2초마다 capture→전체 build/save를 요청했고 Task chain으로 대기했다(정적 비교). 현재는 정상 완료 경계에서만 쓰고 중간 build 0회다. **동일 조건의 이전 성능 실측이 없으므로 개선율·배수는 제시하지 않는다.**

## 6. 비정상 종료 및 복구 분석

| 분류 | 종료/오류 시점 | 마지막 보존본 / 유실 범위 / 재개 |
| --- | --- | --- |
| NOT TESTED | 첫 동작 중 실제 OS 종료 | 아직 커밋 없으면 복구본 없음; 전체 첫 동작 유실. 새로 측정. 코드상 추론이며 기기 강제 종료 미실행 |
| RISK | 동작 완료 직후 저장 요청 이전 | completeMovement→callback은 MainActor 동기 구간이라 일반 async 취소가 사이에 끼지 않지만 프로세스 종료는 가능. 직전 커밋까지; 방금 완료한 동작도 유실 가능. 정확한 이 지점 종료는 NOT TESTED |
| PASS(합성) | checkpoint raw/workspace/state 쓰기 후, pointer 전 | 1→2번째 갱신 Mac 종료 4지점 모두 **1개 완료 checkpoint** 선택. pending/새 revision은 최신 pointer보다 우선하지 않음 |
| PASS(합성) | checkpoint pointer 갱신 직후 | **2개 완료 checkpoint** 선택. receipt/UI 표시 전에 종료해도 파일 커밋이 앞섰다면 데이터 존재 |
| PASS / NOT TESTED | 여러 요청 병합 | live writer overlap는 PASS(최신 누적 snapshot). 병합 상태 그 순간 OS 종료는 NOT TESTED; pending 메모리 전부 유실 가능, 마지막 committed revision만 신뢰 |
| RISK | 6번째 완료 직후 아직 final pointer 전 | 성공 final 없음; 직전 다섯 동작 checkpoint로 복구. 정확한 계산 시작 이전 종료는 NOT TESTED |
| PASS(합성) | final raw/workspace/state/리비전 이동 후 pointer 전 | 5→6번째 갱신 Mac 종료 4지점 모두 **5개 완료 checkpoint** 선택 |
| PASS(합성) | final pointer 갱신 직후 | **6개 완료 final** 선택, workspace 있음 |
| PASS(합성) | current JSON 손상 | 남아 있는 유효 2동작 revision 스캔, recoveredPrevious=true |
| PASS(합성) / FAIL(UI 발견) | current 파일 없음 | 직접 loader는 2동작 정상본 선택; list에서 숨김(F2) |
| PASS(합성) | 최신 raw 손상 | state hash/파싱으로 거부, previousRevision의 1동작본 선택 |
| PASS(합성) / NOT TESTED(UI) | 최신/직전 모두 손상 | 새 actor의 loader가 명시적으로 throw. coordinator.load catch는 실패 상태/문구, 실제 화면 확인은 NOT TESTED |

`raw.json`은 누적 snapshot이다. 동작별 파일 분리 아님. 복구 시 completedArm이 완료 route만 남기고 미완료 route를 다시 수행한다. sequence/segment는 이어지되 재실행 구간은 연결하지 않는다. 품질 합계는 F1 때문에 신뢰성 보완 필요다.

atomic write/move는 프로세스 종료 시 관측한 일관성 근거이지 파일 시스템 전원 손실의 durable fsync 보장은 아니다(**RISK**, 전원/OS 장애 **NOT TESTED**). pointer가 손상되어 UUID 폴더를 스캔하면 pointer로 공개되지 않았던 완성 orphan도 선택 후보가 될 수 있다. 현재 fallback 설계이며 '반드시 마지막 UI 성공 receipt와 같은 revision'을 보장하지 않는다. `.pending-*`는 후보가 아니다.

## 7. 좌표계 정합성 검토와 권장 복구 정책

최초 `confirmSeatReference`는 현재 device translation을 baselineHead/origin으로 고정하고 머리 방향에서 수평 yaw만 추출한다. right=cross(forward,up); 높이축은 world up. `headLocalPosition`/`localPosition`은 이 고정 기준으로 변환한다. 손은 wrist-middleFingerKnuckle midpoint다.

checkpoint에는 `ReachFrame`의 4×4 column-major rigid transform, frameID/worldEpochID/축/단위/등록필요 플래그, 각 report의 baseline/initialHand/axes, local observations가 저장된다. **지속 AR anchor ID, 몸통/어깨의 공통 기준, 이전-새 세계의 실제 등록 transform 및 오차는 저장하지 않는다.**

복구는 positioning 확인으로 새 head frame을 만들고 old frameID를 재사용한다. report의 baseline/axes/initialHandWorld를 새 frame에 맞춰 바꾸지만 기존 local points 자체는 유지한다. 이전 frame transform은 record.frame 교체로 사라지므로 파일 사본 없이 완전한 전후 등록 진단도 어렵다.

수식: 기존 점 p가 M_old·p의 물리 위치였다면 보존 조건은 M_new·p_new = M_old·p이고, 같은 월드에서 p_new=M_new⁻¹·M_old·p다. 현재 복구는 p_new=p로 둔다. 다른 AR epoch라면 월드 사이 실제 등록 G까지 필요하다. 문자열 epoch 검사는 그 G를 추정하지 않는다. 단순 변환 역함수 roundtrip PASS는 개별 frame 내부의 수학적 일관성일 뿐 두 측정의 물리 정합 PASS가 아니다.

기기 재착용/머리 위치·방향/환자 몸통/의자 위치가 바뀌면 같은 자세라는 전제가 깨진다. 머리만 같은 곳에 맞춰도 어깨 기준과 몸통 위치가 같다고 보장할 수 없다. 왼팔 후 재실행해서 오른팔을 합친 결과는 양팔 비교와 홀드 배치용으로 검증되지 않았다(**RISK / 실기기 NOT TESTED**).

| 항목 | A: 완료 동작부터 복구 | B: 재실행 시 처음부터 재측정 |
| --- | --- | --- |
| 데이터 신뢰성 | 미완료 데이터 절약. 실제 정합/자세 검증 전에는 서로 다른 기준을 섞을 위험 | 하나의 새로운 기준/세션으로 양팔 생성. 재실행간 혼합 위험 제거; 한 세션 내 자세 변화는 여전히 검증 필요 |
| 사용자 경험 | 피로/시간 절약, 수동 자세 재현 부담 및 잘못 합친 결과 위험 | 반복 부담·측정 피로 증가. 완료 전 종료 시 더 많이 다시 해야 함 |
| 구현 복잡도 | registration/실패 거부/품질 재계산/lineage 필요 | 측정 재사용을 차단하는 정책 변경. 기존 완료 파일/진단 아카이브 보존 가능 |
| 추가 검증 비용 | 실제 anchor/외부 표식/재착용/자세 조건의 정합 오차 시험 필요 | 다시 시작·이전 final 조회·미완료 표시/정리 검증. 상대적으로 작음 |
| 권장 | 검증된 실제 등록/허용 오차 정책이 갖춰진 경우에만 선택 | **현재 단계의 권장 기본값** |

**정책 권고(RISK)**: 실환자 홀드 배치용 데이터를 우선한다면 B안을 기본으로 합의하는 편이 안전하다. 기존 완료 파일을 삭제하자는 뜻이 아니다. 진단·과거 결과는 유지하되 재실행한 미완료 세션과 새 손 데이터를 자동 결합하지 않는 정책이다. 사용자 승인 없는 기능 변경은 이번에 하지 않았다.

## 8. Vision Pro 실기기 테스트 체크리스트

`REACH-VISION-PRO-AUDIT-CHECKLIST.md`에 V01~V14를 목적/사전 조건/순서/예상/실패 기준/로그/저장 파일과 함께 작성했다. **14개 전부 NOT TESTED / 미실행**이다.

권한/센서·mixed 렌더링, 10분 준비·5분 안내·10분 휴식, 실제 정지/왕복/수동 완료, 누락, 재보정/중단, 실제 종료, 손상 복구 UI, 재착용/머리·자세/의자 변경, 실제 공간 부족과 retry, 창/공간 종료 경합, 장시간 Instruments, 실제 Unity 좌표 전달을 포함한다. 실행자가 기기 결과와 증거 파일을 붙인 뒤에만 상태를 바꾼다.

## 9. 반드시 수정해야 할 문제 / 선택적으로 개선할 문제

**병합/환자 측정 전 해결 또는 명시적 정책 결정 권장**:

1. **FAIL F1**: 완료 route만 복구한 품질 합계 오염을 수정하고, 정지/누락-only/혼합/휴식의 복원 합계 테스트를 통과시킨다.
2. **FAIL F2**: pointer 없는 유효 revision의 목록/불러오기 정책을 일치시킨다. 복구 불가의 사용자 표시도 실제 확인한다.
3. **RISK F3 / 음성 FAIL**: A/B 복구 정책을 결정한다. 실제 registration 없이 자세 안내만으로 양팔 물리 정합이 검증됐다고 표시하지 않는다. 권장 B안도 승인 후 구현한다.
4. **FAIL F4**: 공간 종료와 팔 전환 경합을 처리하고 Unity/UIKit 실기기 시험을 통과시킨다. 기존 잠재 문제임을 PR에 명시한다.
5. **RISK**: 장시간 메모리·최종 build/encode 지연을 기기에서 측정하고 수용 가능한 사용 범위/예산을 정한다. 본 Mac 수치만으로 환자용 안정성 PASS로 올리지 않는다.

**선택적 개선 / 확인 후 결정**:

- **RISK** 서로 다른 attempt 아카이브 pending의 전역 상한/디스크 장애 중 반복 재보정 정책. 현재 보존 의도를 무시하고 삭제하지 않는다.
- **RISK** 선형 links 중복 검색과 매 loop samples filter의 프로파일링. 증거 없이 계산 규칙/DTO를 바꾸지 않는다.
- **RISK** 동기 actor save의 취소는 best-effort가 아니라 사실상 비협조적이다. 중간 취소를 도입한다면 커밋 경계·캐시·retry 의미까지 별도 설계. 취소된 Task인데도 정상 커밋 가능한 현행 동작을 UI에서 오해하지 않아야 한다.
- **RISK / NOT TESTED** `error.localizedDescription`을 그대로 포함한 실패 문구는 저장 실패/보존/재시도는 전달하지만 OS 기술 용어일 수 있다. 실제 공간 부족/보호 오류 문구의 사용자 이해성은 미검증.
- **RISK** 저장소 loader를 거치지 않은 Unity 파일 읽기는 유효 JSON의 변조/리비전 혼합을 검출하지 않는다. 기존 Reader는 파서이지 snapshot transaction loader가 아니다. 기존 전달 경로에서 Native 검증을 보장하는지 기기 확인이 필요하다.

### flush와 UI 갱신 순서(코드 추적)

`ReachUnityCoordinator.activate`는 completed/failed에서 runner를 cancel/await한 뒤 **await completeArmOrSession()**한다. 왼팔 정상 완료는 다음 팔로 이동하므로 flush 대기하지 않는다. 최종/중단 경로는 flush를 await하고 Result를 반환한다. `flush`는 현재 worker를 await하며 메인 스레드를 동기 block하지 않는다. 실패 dictionary가 남으면 failure다. worker는 store receipt 뒤 result/message를 갱신하고 queue 종료 후 saved/failed를 정한다.

`ContentView.storageStatus`는 saving에 ProgressView, canRetrySave일 때 retry 버튼을 표시한다. results의 '양팔 측정 완료'는 raw.workflowStatus(측정 완료) 기준으로 저장 전에 나타날 수 있으나 storageStatus는 별도다. **측정 완료 문구 자체를 저장 완료 증거로 쓰면 안 된다.** reset/설정 버튼은 hasUnsavedData에서 비활성화하고 reset 메서드도 guard한다. 일반 창 닫기는 singleton worker를 취소하지 않지만 실제 프로세스 종료는 메모리 데이터를 잃는다. 실패 메시지의 실제 보임/창 재열기/권한 UI는 NOT TESTED다.

### JSON / Unity 인터페이스

| 분류 | 파일/경로 | 확인 내용 |
| --- | --- | --- |
| PASS | raw.json | schema1, nested report16, 좌/우 ordered arms, 관측/제외 evidence 유지; 실제 Swift 출력 Reader 읽기 성공 |
| PASS | checkpoint workspace.json | 기존 schema1 envelope, inProgress, workspace/assumedRegion 부재. 최종 영역이 아님 |
| PASS | final workspace.json | completed, 양팔 measured workspace 존재. 추정 영역은 입력 근거 부족하면 없거나 제한적일 수 있음 |
| PASS | state.json | Native 저장소 전용 mode/해시. Swift loader의 손상 거부/이전본 선택 시험 |
| PASS | current.json | 공개 revision/optional previousRevision; 원자적 포인터 전후 종료 시험 |
| PASS | Unity Reader | 실제 Swift checkpoint/final 파싱, truncated workspace/invalid raw 거부 |
| RISK | Unity에 개별 파일 직접 전달 | Reader는 current/state를 읽지 않아 다른 revision의 합법 파일 쌍도 독립 수용. hash 무결성은 Native 검증 경로에 의존 |
| NOT TESTED | 실제 기기 결과→Unity Scene | 실제 배치 좌표·물리 정합·권한/렌더링은 V14 |

이번 추가 검증은 production JSON/Swift/C# DTO/Reader를 변경하지 않았다. 최종 JSON 스키마 영향 없음. '호환성 PASS'가 '정합성/실기기 활용 PASS'를 뜻하지 않는다.

## 10. Commit 또는 PR 병합 전 권장 조치

- 위 FAIL과 복구 정책을 이슈/PR에 분리해 원인·사용자 영향을 합의한다. 기능 변경은 별도 승인 후 진행한다.
- 재현 테스트를 수정 결과 검증에 재사용한다. 의도한 실패 조건을 삭제해 테스트만 초록색으로 만들지 않는다. 정책 B를 고르면 A 음성 테스트/기대값은 명시적으로 정책 변경에 맞춰 조정한다.
- V01/V03/V04/V08/V10/V11/V12/V13/V14를 기기에서 우선 실행한다. 특히 좌표/메모리/공간 종료는 환자 측정 전 확인한다.
- 프로덕션 소스 미변경과 작업 시작 시 clean 상태를 확인했다. Commit/Push는 하지 않았다. 테스트 fixture 생성물은 임시 폴더에만 두고 저장소에는 작은 증거 요약만 추가한다.
- **최종 판정: Mac 코드/파일 경계의 다수 PASS, 복구/경합 FAIL 잔존, 장시간 자원/좌표 정합 RISK, Vision Pro 전 항목 NOT TESTED. 병합 준비 완료라고 판단하지 않는다.**
