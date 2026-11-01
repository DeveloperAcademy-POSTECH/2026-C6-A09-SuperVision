# Issue #30 — 저장·기록 조회 정책 확정 및 F1~F4 수정

대상: `refactor/#30-reach-measure-data-flow`, 기준 HEAD `20c74f1049b5259b8a7e14fab6e1f157bc847441` + 이번 미커밋 수정.

**확정 정책: 앱 종료 후에는 여섯 동작을 처음부터 새로 측정한다. 기존 미완료/완료 파일은 조회용으로 보존하고 새 raw와 결합하지 않는다.** '저장본 복구'는 파일 조회의 fallback을 의미하며 '미완료 측정 재개'를 의미하지 않는다.

## 1. 변경된 파일 및 함수

| 파일 | 함수/부분 | 변경 |
| --- | --- | --- |
| `Native/AppUI/ReachMeasure/ReachMeasurementCoordinator.swift` | `begin`, `load`, `capture`, `movementCompleted`, `recalibrate`, `referenceLocked`, `completeArmOrSession`, `refreshSaved` | 기록 조회 상태 분리, 조회 중 capture/완료/재보정 차단, 새 세션/attempt/frame, 재개·수동 좌표 재등록 제거, 닫힌 공간에서 다음 팔 전환 금지 |
| `Native/AppUI/ReachMeasure/ReachSession.swift` | `completedArm`, `restoreCompleted`, `useRecoveryReference` 제거 | 미완료 잘라내기/합계 복원/구-신 좌표 결합의 유일한 production 경로 제거. tick/run/record/왕복 판정식은 변경하지 않음 |
| `Native/AppUI/ReachMeasure/ReachWorkspaceStore.swift` | `Snapshot`, `Listing`, `listEntries/list`, `load`, `loadSnapshot`, `readRevision` | 목록과 로딩 동일 검증, 커밋 확인 여부를 메모리에서 구분, 손상/고아 후보의 정상 완료 표시 방지, final mode/status 검증 |
| `Native/AppUI/ReachMeasure/ContentView.swift` | 저장 목록, `start`, `results`, `liveControls` | 이어서 측정/이전 자세 재등록 UI 제거. 중간/완료/커밋 확인 불가 기록 라벨, 새 시작 안내. 미저장 데이터가 있으면 start도 차단 |
| `Tests/ReachDataFlowChecks.swift`, `Tests/WorkspaceChecks.swift` | 기존 회귀 | 정상 공간 열린 상태 명시, 과거 재개 기대를 기록 보존/새 측정 분리 검증으로 교체, 닫힌 공간 저장 실패/재시도 검증 추가 |
| `Tests/ReachDataFlowAuditChecks.swift`, `Tests/check_reach_data_flow_audit.py` | 추가 감사 | F1~F4 정책 테스트, 파일 해시 변조·목록 제외, 1/5/10/20초 단일·여섯 동작 벤치, 목록 시간 계측. 긴 측정은 `--stress`로 분리 |
| `Docs/REACH-DATA-FLOW.md`, 기존 감사 보고서, 기기 체크리스트 | 정책/현재 상태 | 과거 감사 결과를 삭제하지 않고 새 정책/후속 검증 문서 연결. 기기 미실행 유지 |

새 보고서 및 `REACH-DATA-FLOW-POLICY-EVIDENCE.json`에 결과를 보관한다. 기존 미커밋 감사 파일을 삭제하지 않았다. 클라이밍/C# Reader/Unity 설정·Scene/Immersive 생명주기 소유 구조는 변경하지 않았다. Commit/Push하지 않았다.

## 2. 복구 정책 변경 전후

| 항목 | 이전 | 현재 |
| --- | --- | --- |
| checkpoint 로드 | 완료 동작부터 이어서 측정 가능 | **읽기 전용 과거 기록**. 새 측정은 왼팔 수평부터 |
| 새 실행의 머리 기준 | 새 머리 frame으로 이전 local point를 합침 | 새 sessionID/attemptID/worldEpochID/frameID, 빈 양팔 raw/보고서로 시작 |
| 과거 좌표 메타데이터 | 재개 시 frame을 교체하고 report의 기준 정보 수정 | 파일의 기존 frame/axes/origin/epoch를 그대로 조회, 새 측정과 분리 |
| 동일 프로세스 왼팔→오른팔 | 같은 고정 frame | **유지**. 공간이 열려 있고 정상 왼팔 완료일 때만 전환 |
| 기존 Final | 결과 조회 | **유지**. 검증된 pointer 또는 named previous의 final을 기존 result로 제공 |
| 포인터 손상 fallback | 정상 revision을 직접 찾을 수 있지만 목록 누락/커밋 구분 없음 | 검증 가능한 후보는 목록에도 표시. 커밋 입증 불가는 조회 전용으로 구분 |
| 파일 삭제 | 최신/직전 스냅샷 보존 | 변경 없음. 새 측정 시작이 과거 attempt를 삭제하지 않음 |

`isViewingSavedRecord`는 history를 live session으로 바꾸는 API를 차단한다. `begin`은 기록을 복원하지 않고 완전히 새 측정을 만든다. 같은 실행에서 재보정하는 기존 동작의 진단 아카이브/parent session 유지 규칙은 그대로다. 앱 재실행이나 과거 기록 조회 후의 새 측정은 새로운 parent session을 사용한다.

## 3. F1~F4별 수정 내용

### F1 — 잘라낸 미완료 구간의 누락 시간 합계

**PASS — 문제 경로 제거 및 조회 통계 보존.**

의존 관계를 확인한 결과 `completedArm/restoreCompleted/useRecoveryReference`는 미완료 재개에서만 호출됐다. 저장소의 raw 로딩, Final/Checkpoint 조회, Unity DTO는 이 helper에 의존하지 않는다. 따라서 합계를 임의로 재계산하거나 schema에 dt를 추가하지 않고 해당 재개 경로를 제거했다.

기존 재현 입력을 유지했다: 완료 동작 100 유효 tick/legacy samples 34개 뒤 미완료 동작에서 누락 90tick(3초), 추가 legacy sample 0개. 지금은 전체 중간 기록의 trackingFrames 190개와 missingTrackingSeconds 3초를 그대로 저장·조회한다. 완료 route만 남겨놓고 품질 합계를 합치는 변환 자체를 하지 않는다. 로드한 기록에 complete/capture/recalibrate를 호출해도 phase/JSON이 바뀌지 않음을 확인했다.

source-level 검사도 production의 재개/잘라내기 함수가 사라졌는지 확인한다. 테스트 삭제·숫자 완화가 아니라 **같은 입력의 전체 기록 의미 보존 + 재개 불가능**을 시험한다. 기존 파일에 이미 과거 재개로 오염된 통계가 들어 있는 경우 이를 자동 수정하거나 삭제하지 않는다. 완전한 이전 실행 이력 없이 신뢰할 수 있는 수치로 소급 보정할 수 없으므로 이 파일의 정확성은 **RISK**로 남는다.

### F2 — current.json 누락 시 목록과 로딩 불일치

**PASS — 동일 loader 검증으로 후보 발견. 커밋 이력 복원에는 명시적 한계가 있다.**

`listEntries`는 UUID 폴더별로 `loadSnapshot`을 사용한다. 파싱/기본 schema/frame/해시/pair 일치 검증에 성공한 snapshot만 표시한다. 디렉터리가 존재하거나 pointer 파일만 있다고 목록에 넣지 않는다. `.pending-*`만 있는 폴더, 양쪽 리비전 손상, schema-valid JSON이지만 state 해시가 다른 경우는 제외한다. 정상 state snapshot의 목록 조회는 Workspace를 재계산하지 않는다.

`commitVerified`는 **직렬화하지 않는 Swift 메모리 메타데이터**다:

- 유효 current가 가리키는 정상 revision → true.
- current가 가리킨 최신본이 손상돼 명시적 `previousRevision`을 읽음 → true.
- pointer 누락/파싱 실패로 revision 스캔, 또는 previous ID 없는 legacy pointer에서 임의 다른 revision을 선택 → false.

false인 경우 라벨은 '저장 완료 확인 불가 · 기록'이고 `storageState`를 saved로 만들지 않는다. raw/report는 조회하지만 `ReachMeasurementCoordinator.result`는 제공하지 않는다. 기존 `store.load` convenience API도 미확인 결과를 정상 Final로 반환하지 않고 throws한다. 직접 `loadSnapshot`을 쓰는 호출자는 commitVerified를 확인해야 한다.

**RISK / 현재 형식의 한계:** pointer가 유실된 이전 정상 final과, revision move 뒤 pointer 커밋 전에 남은 완성 고아본은 같은 raw/workspace/state 모양이다. 해시는 파일 내용의 무결성만 증명하며 과거 커밋을 증명하지 않는다. 이번에는 marker/journal/schema를 추가하지 않고 둘 모두 확인 불가 기록으로 분류했다. 과거 데이터를 삭제하지 않으며 정상 완료 결과로 승격하지 않는다. raw 안의 `workflowStatus=completed`는 손 동작 완료 사실이고 파일 커밋 증거가 아니다.

### F3 — 과거 좌표계와 새 좌표계 결합

**PASS — 재개/좌표 재등록 코드·버튼 제거.**

과거 기록을 로드한 뒤 머리를 합성으로 20cm 이동/30도 회전시켜 새 측정을 시작하는 두 음성 시나리오를 유지했다. 각각 새 IDs/frame, 왼팔 route 0, 빈 양팔 raw/report를 확인하고 과거 디스크의 world 좌표가 바뀌지 않았음을 확인했다. '같은 frameID로 재등록이 통과했다'는 기존 FAIL을 단순 성공으로 바꾸지 않았다. **두 데이터를 결합하는 동작이 불가능하고 별개 새 측정이 생기는지**를 검증한다.

지속 anchor/신체 등록/좌표 정합 알고리즘은 추가하지 않았다. 기존 Final의 조회와 geometry 데이터 제공은 유지하며 저장된 epoch를 새 실행의 실제 world 등록으로 간주하지 않는다. 실제 Unity world 적용 시 기존 epoch/등록 검사는 계속 필요하다.

### F4 — 닫힌 공간에서 오른팔 시작

**PASS(논리/저장), 실제 scene 이벤트는 NOT TESTED.**

`completeArmOrSession`의 왼팔→오른팔 분기에 `session.spaceIsOpen`을 추가했다. 공간이 닫혔으면 다음 팔을 prepare하지 않고 기존 중단 저장 경로에서 왼팔 완료까지 포함한 interrupted checkpoint를 보존하고 flush를 기다린다. 이를 raw reset으로 해결하지 않았다.

정상 열린 공간에서 여섯 동작은 그대로 진행한다. 닫힌 공간에서 저장 실패도 주입해 raw 유지/오른팔 미시작/reset 차단/재시도 후 같은 누적 데이터 커밋을 확인했다. `ReachUnityCoordinator.activate`의 loop/runner/scene 소유권 구조는 변경하지 않았다.

## 4. 자동 테스트 결과 및 남은 실패

| 분류 | 실행 | 결과 |
| --- | --- | --- |
| PASS | 정책 감사의 세션/목록/통계/좌표 분리/경합/오류 검사 | **34/34**, strict exit 0 |
| PASS | Mac 하위 프로세스 종료 경계 10개 + 손상/누락 로딩 4개 | **14/14**. 실제 Vision Pro OS 종료는 아님 |
| PASS | 정상 시간 단일 4개 + 여섯 동작 4개 | **8/8**, 예상 raw 수/중간 build 0/final build 1 |
| PASS | 기존 데이터 흐름 회귀 | **10개 시나리오 그룹**, final 실패·동시 retry·레거시·공간 종료 중 쓰기 실패 포함 |
| PASS | 기존 상태/기하 parity | 기존 세션 검사와 기하 **1,474개**, 불변 source hash baseline 일치 |
| PASS | 기존 Workspace/추정 영역 회귀 | 양팔 순서·동일 live frame·왕복·정지/누락·결정성·legacy 저장/JSON |
| PASS | 기존 Unity Reader 추가 배치 | 실제 Swift 출력 **7개 검사**, DTO/Reader 원본 유지 |
| PASS | visionOS Release unsigned build | 기존 Unity export **격리 사본**에 변경한 Native Swift 4개 동기화 후 BUILD SUCCEEDED |
| NOT TESTED | 이번 수정 후 전체 새 Unity export / 기기 설치·실행 | 수행하지 않음 |
| NOT TESTED | 이번 정책 수정 후 장시간 스트레스 재실행 | 이번에는 정상 1~20초 우선. 이전 감사의 60분 결과는 역사적 스트레스 증거로만 유지 |

**현재 실행한 테스트의 남은 FAIL: 0.** 과거 감사의 5개 FAIL assertion은 F1~F4의 네 문제였다. F1/F3은 정책상 재개 제거와 기록 분리로 해결했고 F2/F4는 실제 로직을 수정했다. 위 감사 합계(34+14+8) 56개에 기존 Unity 검사 7개를 더한 **63개 검사 PASS**이며, 별도의 기존 회귀/기하 수를 이 숫자에 중복 집계하지 않는다.

빌드는 실제 `ContentView`의 목록 타입/삭제된 재개 UI까지 컴파일한다. 신규 플레이어 전체 내보내기·서명·설치·Vision Pro 실측은 아니다. 기존 export에서 생성된 GameAssembly의 SDK/최소 OS 링크 경고, AppIntents 메타데이터/스크립트 phase 경고가 남았다. 이번에 생성한 Swift 컴파일 오류는 없다.

재현 명령(저장소 루트, macOS/Xcode):

```sh
python3 Tests/check_reach_data_flow_audit.py --output "$TMPDIR/ReachPolicy-new-run" --strict
python3 Tests/check_reach_data_flow.py
python3 Tests/check_reach_parity.py
python3 Tests/check_reach_workspace.py
python3 Tests/check_assumed_region.py
```

출력 폴더는 기존에 없어야 한다. 추가 감사 기본 벤치는 정상 시간 8개 조건이다. `--stress`를 붙이면 준비 10분/안내 5분/휴식 10분/정지 5분/단일 11분/누락 반복/여섯 동작 각 10분을 예외 스트레스로 실행한다. 이번에는 정책에 따른 정상 시간 측정을 우선했으며 긴 조건의 재실행 여부는 결과 표에 명시한다.

남은 설계 위험을 자동 테스트 PASS로 덮지 않는다: pointer 없는 파일의 커밋 출처 불명, 오래된 이미 오염된 품질 합계, 무제한 길이 raw 및 서로 다른 재보정 attempt backlog는 RISK다. 실기기 권한/정확도/UI/강제 종료/물리 메모리는 NOT TESTED다.

## 5. 정상 측정 시간 기준 성능 결과

**아래는 Mac 합성 30Hz 입력, Swift -O, 가속 시계의 값이다. Vision Pro 실측값이 아니다.** 준비·동작 설명·사용자 조작 시간을 뺀 기록 구간 1/5/10/20초다. 1초 자동 왕복이 가능해졌다는 뜻이 아니다. 기존 자동 완료의 최소 3초 및 이탈/복귀/체류 조건은 그대로이며, 1초 조건의 여섯 동작은 기존 수동 완료 경로를 사용한다.

| Mac 합성 입력 | 기록 시간 | raw | 쓰기 | capture ms | JSON ms | checkpoint/save ms | 공간 계산 ms | 목록 검증 ms | peak RSS MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 단일 1초 | 1초 | 30 | 1 | 0.084 | 0.735 | 2.493 | 0.068 | 1.094 | 11.59 |
| 단일 5초 | 5초 | 150 | 1 | 0.112 | 2.768 | 4.780 | 0.236 | 3.017 | 13.83 |
| 단일 10초 | 10초 | 300 | 1 | 0.158 | 5.396 | 7.152 | 0.502 | 5.423 | 16.67 |
| 단일 20초 | 20초 | 600 | 1 | 0.225 | 10.749 | 12.616 | 1.150 | 10.325 | 22.91 |
| 6동작 × 1초 | 6초 | 180 | 6 | - | 12.098 | 20.681 | 0.250 | 4.460 | 15.11 |
| 6동작 × 5초 | 30초 | 900 | 6 | - | 54.892 | 68.012 | 1.521 | 18.264 | 29.91 |
| 6동작 × 10초 | 60초 | 1,800 | 6 | - | 109.733 | 129.995 | 4.211 | 35.622 | 55.58 |
| 6동작 × 20초 | 120초 | 3,600 | 6 | - | 212.777 | 250.729 | 12.721 | 70.236 | 78.34 |

- 단일 행의 capture는 중간 `progressReport` 포함. JSON은 raw 독립 인코딩 microbenchmark, save는 checkpoint 전체 검증/두 JSON/hash/파일 쓰기/pointer/cleanup이다. 두 시간을 더하면 일부 중복이다. 단일 공간 계산은 partial raw를 별도로 builder에 넣은 비용이며 **실제 중간 저장은 build 0회**다.
- 여섯 동작 행의 JSON/save는 여섯 경계의 누적 합계, 공간 계산은 실제 final 요청 1회 비용이다. capture 단독은 따로 계측하지 않았다. 1/5/10/20초 각각 전체 기록 시간은 6/30/60/120초, raw 180/900/1800/3600개다.
- RSS는 시나리오별 새 Mac 프로세스의 high-water mark이며 raw/품질/보고서/인코딩·결과·목록 로딩을 포함한다. 현재 resident/기기 physical footprint와 다르다. 실제 스냅샷/인코딩이 만든 피크와 별도 microbenchmark가 포함된다는 한계가 있다.
- 목록은 정상 기록 1개에 대한 최초 검증 시간이다. full decode/hash를 해도 geometry를 재계산하지 않는다. 목록의 모든 기록은 같은 규칙으로 검증하므로 파일 수/누적 크기에 비례하는 I/O가 있다. **여러 해의 대량 기록 목록 성능은 NOT TESTED**이며, 단순 파일 존재 검사였던 이전 목록과 동일 비용이라고 주장하지 않는다. 작업은 store actor에서 수행한다.
- 기존 60분 합성 결과는 예외 스트레스의 과거 관측으로 보관한다. '정상 측정이 Vision Pro에서 2GB를 쓴다'는 설명으로 사용하지 않는다. 정상 시간 결과를 근거로 기기 메모리 안정성을 PASS로 바꾸지도 않는다.

## 6. JSON 및 Unity 호환성

**PASS — 기존 raw schema1 / report16 / workspace1 / state1 / pointer1 유지.** `raw.json`, `workspace.json`, `state.json`, `current.json`의 키/구조를 변경하지 않았다. Listing/commitVerified/history 상태는 저장하지 않는 Swift 내부 값이다.

실제 Swift가 생성한 checkpoint와 final을 기존 C# DTO/Reader로 읽었다. checkpoint는 geometry가 없고 최종 배치 데이터가 아니며, final은 양팔의 세 완료 동작과 measured workspace를 유지한다. 레거시 state 없는 v1 읽기도 기존 회귀로 확인했다. C# Reader/계산 규칙/Unity bridge는 변경하지 않았다.

이번에 바뀐 Swift 호출 계약: 포인터가 없어 커밋을 확인 못한 파일은 `loadSnapshot`의 history 후보로 제공하되 coordinator의 final result 및 `store.load` 정상 결과로는 제공하지 않는다. 정상 pointer/명시적 previous의 Final 조회·Unity 데이터 제공은 유지한다. C# 파서 단독으로는 state/current의 거래 무결성을 검증하지 않는 기존 한계도 유지된다. Native 검증 경로 없이 임의 JSON 파일을 전달한 경우까지 커밋을 보장하는 변경은 아니다.

## 7. 실제 Vision Pro에서 확인해야 할 항목

**모두 NOT TESTED / 미실행.** 수정된 `REACH-VISION-PRO-AUDIT-CHECKLIST.md` 참고.

- 실제 앱 종료/재실행 후 이어서 측정 UI 없음, 새 왼팔 첫 동작/새 머리 기준에서 시작, 과거 파일 보존.
- 동일 live 세션의 왼팔→오른팔 전환, 왼팔 완료 직후 시스템 공간 닫기 경합, 저장 실패 중 종료/재시도.
- 1~20초 실제 손 정지·왕복·수동 완료·누락/휴식과 원본 조건 유지.
- pointer 누락/손상/고아 후보 목록 라벨 및 최종 결과 차단, 정상 과거 Final 화면과 Unity 전달.
- 실제 권한/추적/주변 면/mixed 렌더링, OS 강제 종료 파일 보존, 디스크 부족 UI, Instruments CPU/메모리/열/프레임 시간.

unsigned 빌드 성공은 설치/실제 손 입력/좌표 정확도 PASS가 아니다. 이전 export의 SDK/최소 OS 경고가 남아 있으면 별도로 기록하고 이번 수정의 기기 검증 결과로 대체하지 않는다.

## 8. 별도 Window 전환 이슈에서 처리할 내용

이번에는 기존 Window/Unity Immersive Space 소유 구조를 유지했다. '향후 일반 2D Window에서 안내·상태·결과를 표시하고 물리 공간에서 손 추적'은 **이번 작업 NOT IMPLEMENTED / 별도 이슈**다.

별도 이슈에서는 UI와 추적 세션 소유권, visionOS에서 손 추적 공급자가 동작하는 공간/권한 조건, Window 이동/닫기/재열기, 물리 손/표시 좌표 변환, 렌더링 책임과 Unity 연결, 앱 백그라운드/종료 정책을 함께 검토해야 한다. 공간 상태를 단순히 항상 true로 바꿔 F4를 회피하거나, 이번에 추적 권한·몰입 환경 요구를 임의로 제거하지 않았다.
