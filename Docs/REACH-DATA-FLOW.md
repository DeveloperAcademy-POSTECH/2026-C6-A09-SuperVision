# ReachMeasure 기록·저장 흐름 리팩터링

> 현재 제품 정책: **앱 재실행 시 새 측정을 처음부터 시작**합니다. 파일 fallback과 기록 조회는 유지하며, 미완료 이어서 측정은 제거했습니다. 최신 수정·정상 시간 성능·검증 범위는 [후속 보고서](REACH-DATA-FLOW-POLICY.md)를 참고하세요.

대상: `refactor/#30-reach-measure-data-flow`. 클라이밍 콘텐츠와 Unity 런타임 DTO/Reader는 변경하지 않는다.

## 구현 전 확인

| 기존 위치 | 확인한 동작 / 원인 |
| --- | --- |
| `ReachSession.run` | `Task.sleep(.milliseconds(33))`로 약 30Hz 손·머리 입력 갱신. 실제 빈도는 실행 환경에 따라 다름. |
| `ReachSession.tick`의 `defer` | 기준 프레임 확정 후 준비·안내·휴식에도 raw 항목 추가. 비측정 데이터는 excluded였지만 배열과 JSON 비용은 발생. |
| `ReachUnityCoordinator.activate` → `periodicCheckpoint` | 라이프사이클 루프에서 약 2초마다 capture/checkpoint 호출. |
| `ReachWorkspaceStore.save` | 매번 전체 작업공간·추정 영역 계산 후 누적 raw/workspace 전체 JSON 변환·쓰기. |
| `saveTail` | 이전 Task를 기다리는 새 Task를 계속 연결. 느린 저장 시 요청/스냅샷이 누적될 수 있음. |
| `completeArmOrSession` | UI 결과용 계산 후 저장에서도 같은 계산 반복. 최종 저장을 기다리지 않음. |
| `flush` | 정의만 있고 앱 실행 경로의 호출 없음. `Void`이므로 실패도 반환하지 않음. |
| `storageMessage` | 오류를 콘솔에만 남기는 코드는 아니었음. 화면 문자열로는 표시하지만 호출부가 성공·실패를 받지 못함. |
| Python 검증 도구 | parity 기본값이 특정 개발자 Desktop의 원본 폴더. Swift 모듈 캐시도 고정된 `/private/tmp` 경로 사용. |

현재 브랜치의 준비 UI에는 명시적 출발점 확인과 이후 3초 자동 시작이 있다. 이번 변경은 그 진입 조건·왕복 판정·추적 공급자를 바꾸지 않는다. 기존 `RoundTripDetector`와 기하 계산 소스는 그대로 유지한다.

## 변경 범위와 흐름

1. 추적은 약 30Hz로 그대로 갱신한다.
2. raw ledger는 실제 측정 중에만 추가한다. 정지 좌표도 유지한다. 측정 중 누락/무효/중복 공급 데이터도 제외 사유와 함께 유지한다.
3. 준비·안내·휴식은 phase 시작/끝, 휴식 시작/끝, 추적 누락/복구 이벤트의 시간으로 표현한다. 출발점에 필요한 최근 준비 입력은 0.2초/최대 16개 임시 버퍼에만 둔다.
4. 자동 왕복 완료와 수동 완료가 같은 `completeMovement`를 통과한다. 마지막 측정 tick의 raw/품질 데이터를 추가한 뒤 완료 콜백을 호출한다.
5. 좌/우 각 세 동작 완료마다 한 번 저장 요청한다. `(attempt, hand, route)`로 중복 요청을 막는다.
6. 처음 다섯 경계는 복구용 checkpoint. 여섯 번째는 final 저장 요청이다. 일반 동작 경계에서 팔 종료/라이프사이클 루프가 다시 중복 저장하지 않는다.
7. 작업공간은 store actor에서 final 요청에 대해 계산한다. UI는 같은 계산 결과를 받아 사용한다. 같은 final 요청의 디스크 쓰기 재시도는 계산 캐시를 재사용한다.
8. 명시적 종료·실패·재보정 시에는 기존 진단 데이터 보존을 위해 checkpoint 아카이브를 만들 수 있다. 이때도 작업공간을 계산하지 않는다. 복구에서는 완료되지 않은 동작을 제거하고 다시 측정한다.

```mermaid
flowchart TD
    A[손·머리 추적 약 30Hz] --> B{실제 측정 중인가?}
    B -->|아니오| C[상태 전환 이벤트 / 준비 임시 버퍼]
    B -->|예| D[시간·정지 좌표·추적 누락을 포함한 raw 기록]
    D --> E{동작 완료?}
    E -->|아니오| A
    E -->|예| F[누적 스냅샷 저장 요청 한 번]
    F --> G{양팔 6개 완료?}
    G -->|아니오| H[작업공간 계산 없는 checkpoint]
    G -->|예| I[최종 작업공간 계산 후 final 저장]
    H --> J[current.json 원자적 갱신]
    I --> J
    J --> K[성공 상태 전달 / 실패 시 메모리 보존·재시도]
```

## 파일 구조와 호환성

```text
Library/Application Support/ReachMeasurements/v1/<attemptID>/
  current.json
  <최신 revision UUID>/
    raw.json
    workspace.json
    state.json
  <직전 revision UUID>/
    raw.json
    workspace.json
    state.json
```

- `raw.json`: 기존 schema 1, 내부 ReachReport schema 16 유지. 중간 보고서는 `completed=false`와 완료한 routes/samples/품질 기록을 포함한다. 비측정 raw 제거로 observation 개수/sequence/segment ID는 이전 실행과 달라질 수 있다.
- `workspace.json`: 기존 schema 1 envelope/키/단위/좌표계 유지. checkpoint는 `workspace`와 `assumedRegion`이 없는 팔 목록이며 workflowStatus가 완료 상태가 아니다. final은 기존 계산 알고리즘의 실제 결과다. checkpoint를 홀드 배치용 최종 결과로 사용하면 안 된다.
- `state.json`: 저장 계층 전용 부가 파일. checkpoint/final/legacy-derived 구분과 raw/workspace SHA-256을 기록한다. Unity DTO 변경은 없다. 해시는 파일 손상 확인용이며 인증/서명 기능이 아니다.
- `current.json`: schema 1 유지. 기존 `revision`에 optional `previousRevision`을 추가한다. 이전 pointer 파일도 읽는다.
- 임시 `.pending-*` 폴더에 세 파일을 완성한 뒤 revision으로 이동하고 pointer를 원자적으로 갱신한다. 커밋 후 최신/직전 revision만 유지한다. 두 파일에 독립적으로 덮어쓰지 않는다.
- 새 스냅샷은 해시와 envelope로 검증하므로 읽을 때 재계산하지 않는다. 이전 state.json 없는 v1 파일은 기존 raw → workspace 일치 검증 경로를 유지한다.
- `save(raw)`의 명시적 legacy/부분 결과 생성 API는 기존 테스트·기존 데이터 검증용으로 유지한다. 앱의 checkpoint 경로는 이를 사용하지 않고 `.checkpoint`를 명시한다.

## 비동기 저장과 오류

- 쓰기 작업자는 하나이며, 같은 attempt에는 대기 중인 최신 누적 스냅샷 하나만 유지한다. 서로 다른 attempt의 재보정 아카이브는 보존한다.
- 저장이 느리면 후속 누적 스냅샷이 이전 대기 스냅샷을 대신할 수 있다. 각 동작의 요청은 한 번씩 발생하지만 실제 쓰기는 합쳐질 수 있다. 대체 스냅샷에 이전 완료 데이터가 포함되므로 정상 완료 데이터를 잃지 않는다.
- 파일 쓰기와 전체 공간 계산은 store actor에서 수행한다. MainActor에서 동기 파일 저장을 하지 않는다.
- 실제 pointer 갱신 후에만 성공을 표시한다. 측정 완료와 파일 저장 완료는 별도 상태다.
- `flush() async -> Result<Void, Error>`를 최종 완료 경로에서 호출한다. 성공 여부를 상위 라이프사이클에 반환한다.
- 실패한 요청은 원래 raw/요청 ID와 함께 보존한다. UI의 ‘저장 다시 시도’가 같은 요청을 재실행한다. 동시 재시도는 하나의 작업을 기다린다.
- 저장 중/실패 상태에서 ‘처음으로’는 데이터를 지우지 않는다. 과거 attempt의 실패 아카이브도 재시도까지 보존한다.
- 실제 측정 구간의 raw/품질 프레임은 계속 메모리에 남는다. 이번 변경이 임의 길이 측정의 메모리 상한을 보장하는 스트리밍 저장은 아니다.

## 비정상 종료와 저장 기록 조회

- 마지막 **저장에 성공한** 동작까지의 snapshot을 조회할 수 있다. 진행 중/미저장 동작은 프로세스 종료 시 유실될 수 있다. 조회 가능한 데이터가 있다는 뜻이지 그 지점부터 재개한다는 뜻은 아니다.
- 앱 재실행 후에는 왼팔 첫 동작부터 새 sessionID/attemptID/frame/epoch로 측정한다. 이전 raw/보고서/좌표계를 새 측정에 합치지 않는다. 같은 live 세션의 정상 왼팔→오른팔 전환은 유지한다.
- 저장된 checkpoint/final은 읽기 전용 기록이다. 재개용 completedArm/restoreCompleted/수동 좌표 재등록 및 이어서 측정 버튼은 제거했다. 과거 파일/메타데이터는 삭제·변환하지 않는다.
- 목록과 로딩은 같은 schema/frame/hash/pair 검증을 사용한다. 최신 손상 시 named previous를 시도하고, pointer 누락/손상 시 유효 revision을 탐색한다. pending/손상 데이터는 정상 기록으로 표시하지 않는다.
- pointer 자체가 없거나 해석 불가하면 과거 커밋과 고아 revision을 현재 형식만으로 구분할 수 없다. 이때 '저장 완료 확인 불가' 기록으로 조회하며 정상 final result로 제공하지 않는다. 새 schema/marker를 추가하지 않았다.
- 공간이 닫히면 새로운 팔을 시작하지 않고 기록을 interrupted checkpoint로 보존/저장한다. 저장 중·실패 상태의 raw와 retry 요청은 유지한다.

## 변경 파일

- `ReachSession.swift`: 측정 전용 ledger, 상태 이벤트, 준비 임시 버퍼, 동작 완료 콜백, 중간 보고서/완료 동작 복구.
- `ReachMeasurementCoordinator.swift`: 동작 경계 저장, bounded/coalescing worker, 실제 완료 대기와 Result, 오류 보존·재시도·복구 제어.
- `ReachWorkspaceStore.swift`: 계산 없는 checkpoint, final 계산 재사용, 부가 상태/무결성/직전본 복구.
- `ReachUnityRootView.swift`: 2초 타이머 호출 제거, async 완료 Result 처리.
- `ContentView.swift`: 저장 상태·재시도·미저장 초기화 방지·복구와 수동 기준 재등록 안내.
- `Tests/`: 기존 테스트 유지, 비동기 API만 조정. 개인 경로/고정 모듈 캐시 제거, 새 실패/동시성/복구 검증 추가.
- `ReachWorkspaceReaderChecks.cs`: 기존 Reader를 바꾸지 않고 실제 Swift checkpoint/final JSON을 읽는 검증 추가.

## 재현 가능한 검증 명령

macOS와 Xcode가 필요하다. 저장소 루트에서 실행한다. 기본 경로는 모두 `__file__` 기준이고 임시 파일/모듈 캐시는 `TemporaryDirectory`에 둔다.

```sh
python3 Tests/check_reach_parity.py
python3 Tests/check_reach_workspace.py
python3 Tests/check_assumed_region.py
python3 Tests/check_reach_data_flow.py
```

- parity 기본 검증은 저장소에 포함된 기존 상태/기하 테스트와 5개 미변경 소스의 SHA-256 baseline을 사용한다. 외부 원본 비교가 필요하면 `--original <ReachMeasure 소스 폴더>` 또는 `REACHMEASURE_ORIGINAL`을 명시한다. 더 이상 개인 Desktop 경로를 기본값으로 사용하지 않는다.
- Unity Reader용 합성 파일이 필요하면 `check_reach_data_flow.py --output <임시 출력 폴더>`로 생성하고, 같은 폴더를 `REACH_DATA_FLOW_FIXTURE`에 지정해 Editor의 `ReachWorkspaceReaderChecks.VerifyBatch`를 실행한다.
- 기존 fixture 렌더링 도구는 입력/출력을 인자로 받으므로 유지한다. 실제 쓰는 테스트를 삭제하지 않았다.

## 검증 결과와 제한

- 기존 상태/기하 회귀: 통과(1,474개 기하 검증 포함).
- 기존 양팔/워크스페이스 회귀: 통과.
- 기존 추정 영역/이전 파일 호환: 통과.
- 초기 구현 당시 새 저장 회귀: 준비·휴식 raw 증가 없음, 측정 중 정지/누락 유지, 6개 경계 요청/저장, 중간 계산 0회·최종 계산 1회, 현재/직전본, 비정상 종료·당시 수동 등록·구간 단절, 중첩 저장, 디스크 오류 주입·전달·보존·중복 재시도·최종 계산 재사용, legacy v1 검증을 포함한다.
- visionOS Release unsigned 빌드: 기존 Unity 내보내기를 격리 복사하고 이번 Swift 원본을 동기화하여 통과했다. 기존 export의 SDK/최소 OS 경고는 남는다. 새로운 전체 Unity 플레이어 내보내기나 기기 설치 검증은 아니다.
- Unity Editor 배치: 기존 부분/양팔/추정 영역 JSON 검증과 실제 Swift가 만든 checkpoint/final JSON의 기존 DTO/Reader 읽기를 통과했다.
- Vision Pro 미검증: 권한/실제 손·머리 입력, 재실행 후 새 세션 분리 및 과거 조회 UI, OS 강제 종료 시 마지막 pointer 보존, 실제 디스크 부족 안내/재시도 UI, 장시간 CPU·메모리·저장 지연, 창 이동/닫기와 공간 종료 경합.
