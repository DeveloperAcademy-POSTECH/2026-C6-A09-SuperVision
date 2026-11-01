# Issue #30 — Vision Pro 수동 검증 체크리스트

정책 갱신: 미완료 재개 제거, 재실행 후 새 측정. 최신 근거는 `REACH-DATA-FLOW-POLICY.md`.

상태: **모든 항목 NOT TESTED / 미실행**. Mac 합성 테스트의 PASS를 기기 PASS로 바꾸지 않는다.
대상 커밋 `20c74f1049b5259b8a7e14fab6e1f157bc847441`, 브랜치 `refactor/#30-reach-measure-data-flow`.
실행 전 테스트 담당자가 기기/OS/앱 빌드/Unity/Xcode 버전, 남은 저장 공간, 시작 시각을 기록한다. 실환자 대신 동의한 테스트 수행자와 합성/테스트 세션을 사용한다. 기능 코드 수정이나 실제 환자 데이터의 저장소 추가는 이 체크리스트 범위가 아니다.

정상 기록 시간은 동작당 1~20초다. 긴 대기·5분 정지·11분 동작·60분 세션 조건은 **예외/스트레스 테스트**이며 정상 사용의 기기 자원 추정치로 사용하지 않는다.

## 공통 관측 방법

- Xcode에서 실행하고 Console 시각, `phase`, 선택 손/route, `storageState`, `storageMessage`, raw/품질 프레임 개수를 관찰한다. 현재 모든 지표가 자동 로그로 출력되지는 않는다. 필요한 경우 LLDB의 읽기 전용 변수 확인 또는 Instruments를 사용하고, 로그 추가가 필요하면 별도 승인 후 진행한다. 실시간 breakpoint는 30Hz 타이밍에 영향을 주므로 성능 시험에서는 사용하지 않는다.
- Instruments Allocations/VM Tracker/Time Profiler로 실제 기기의 resident/physical footprint, CPU, 저장 지연, 메인 스레드 정지를 기록한다. Mac `ru_maxrss`와 동일 지표로 취급하지 않는다.
- 저장 위치는 **Vision Pro 앱 컨테이너**의 `Library/Application Support/ReachMeasurements/v1/<attemptID>/`다. Unity 프로젝트의 Library가 아니다. Xcode Devices and Simulators에서 해당 앱의 컨테이너 다운로드가 제공되면 내려받고, 제공되지 않으면 승인된 개발용 컨테이너 추출 방법을 사용한다. 지원 여부를 확인하지 않고 Mac에 파일이 자동 동기화된다고 가정하지 않는다.
- 각 저장 확인 시 `current.json`, 가리키는 UUID 리비전의 `raw.json`, `workspace.json`, `state.json`, `previousRevision`의 동일 세 파일, 잔여 `.pending-*`를 함께 보관한다. raw/작업공간의 attemptID/sessionID/frameID, state 해시, 완료 동작 수와 순서를 비교한다.
- crash 시험은 `Task.cancel()`이나 창 닫기와 구분한다. Xcode Stop 또는 OS 강제 종료를 사용하고 종료 시점과 마지막 저장 완료 표시 시각을 기록한다. 실제 디스크 커밋 사이의 정확한 중단은 현재 앱에 관측 훅이 없어 보장할 수 없으므로, 정확한 지점 미확인 시 '그 지점 검증 완료'로 표시하지 않는다.

## V01 — 권한·추적 공급자·혼합 공간 진입

- 상태/목적: **NOT TESTED / 미실행**. 실제 권한과 mixed 측정 공간에서 손·머리·면 입력이 시작되는지 확인.
- 사전 조건: 신규 설치 또는 권한 초기 상태의 테스트 기기, 연결된 Xcode.
- 순서: 환측 선택 → 측정 진입 → 손 추적/주변 공간 허용 → 손 확인 → 주변 공간 확인 → 동작 안내. 권한 거부 후 설정 변경/재진입도 별도 실행.
- 예상: 공급자가 시작되고 실제 선택 손 인식으로 진행하며, 거부 시 이해 가능한 안내가 보인다. 허용하지 않은 상태에서 측정 성공처럼 진행하지 않는다.
- 실패 기준: 공급자 대기 무한 지속, 허용 후에도 인식 불가, 선택 손 불일치, mixed 대신 의도하지 않은 full 환경 고정.
- 로그/지표: 권한 상태, 공급자/골격/손목/너클 유효성, frame 수신 시각/age, phase, immersion 상태.
- 저장 파일: 완료 동작 전에는 새 checkpoint가 없어도 정상. 첫 완료 뒤 공통 파일 세트를 확인.

## V02 — 준비·안내·휴식 장시간 대기

- 상태/목적: **NOT TESTED / 미실행**. 추적은 유지되고 비측정 raw 누적은 없는지 확인.
- 사전 조건: 손 추적 정상; 각 phase에 진입 가능.
- 순서: 준비에서 손을 가려 10분 대기 → 안내에서 5분 대기 → 측정 진입 후 휴식 10분 → 재개.
- 예상: 각 구간 raw 증가 0, 손/머리 추적 수신 유지, phase/휴식/누락 이벤트 존재. 준비 임시 버퍼는 짧은 최근 입력만 보유.
- 실패 기준: 비측정 동안 30Hz raw 누적, 멈춘 공급자, 재개 시 과거 좌표에 긴 직선 생성.
- 로그/지표: 시작/끝 raw 개수·sequence, provider 수신 수, 메모리/CPU, 휴식 이벤트 시각.
- 저장 파일: 다음 정상 동작 완료 checkpoint의 raw/events/trackingFrames; 비측정 poll이 ledger에 없는지 확인.

## V03 — 경계 샘플·정지·자동/수동 완료·여섯 동작 순서

- 상태/목적: **NOT TESTED / 미실행**. 실제 센서 타이밍에서 경계 누락/중복과 오완료 방지.
- 사전 조건: 새 세션, 시작 영역 확인 완료.
- 순서: 첫 동작에서 5분 정지 → 실제 이탈·복귀·체류로 자동 완료 → 다음 동작은 수동 완료 → 나머지 완료. 왼팔 수평/정면/시상 → 오른팔 동일 순서를 확인.
- 예상: 정지 raw 보존, 가만히 있어 자동 완료되지 않음. 자동/수동 모두 한 번의 완료 요청. 마지막 측정 tick이 raw에 포함되고 안내 tick이 들어오지 않음.
- 실패 기준: 중복 completion 이벤트/route, 정지 시 raw 제거, 조건 미충족 자동 완료, 순서 변경.
- 로그/지표: 원본 sourceTime/sequence, phase 전환, 완료 이벤트·저장 횟수(병합 가능), RoundTripDetector 상태.
- 저장 파일: 1~5번째 checkpoint에 geometry 없음, 6번째 final에 양팔 completed/세 route 및 geometry 존재.

## V04 — 반복 추적 누락·오래된 프레임·정지 복구

- 상태/목적: **NOT TESTED / 미실행**. 누락/재인식이 왕복 완료나 보간 연결을 잘못 만들지 않는지 확인.
- 사전 조건: 측정 중, 손을 가렸다가 다시 인식시킬 수 있음.
- 순서: 이탈 전/이탈 중/출발점 근처에서 각각 손 가림 1~5초를 10회 반복. 머리 추적/앱 포커스 변동도 구분.
- 예상: 누락 raw는 excluded/null 또는 유효한 제외 사유, gap 시작/종료와 segment 단절; 정지 복구만으로 완료되지 않음.
- 실패 기준: 누락 구간 좌표 생성/보간, 긴 점프 연결, 누락 중 체류/자동 완료 진행.
- 로그/지표: sourceTime, sourceAge, rejected 이유, accepted, gaps/segments, 자동 완료 시각.
- 저장 파일: raw와 최종 workspace.links가 누락 전후 점을 연결하지 않는지 확인.

## V05 — 재보정·자세 확인·명시적 중단

- 상태/목적: **NOT TESTED / 미실행**. 기존 예외 흐름과 진단/복구 데이터 범위 확인.
- 사전 조건: 완료 동작 하나와 진행 중 동작 하나.
- 순서: 진행 중 휴식/재개 → 자세 확인/재개 → 재보정 → 새 세션 한 동작 완료 → 종료. 실패를 유발하지 않은 정상 재보정과 저장 실패 중 재보정을 분리.
- 예상: 재보정 아카이브는 별도 attempt, parent session 유지; 진행 중 구간은 진단 기록으로 남더라도 재실행 시 전체를 새로 측정. 휴식/재실행 구간 연속 연결 없음.
- 실패 기준: 완료 동작 손실, 다른 attempt 덮어쓰기, 원치 않는 누락/휴식 raw, 미완료 동작을 완료로 복원.
- 로그/지표: attemptID, sessionID, phase, 저장 worker 상태, 재보정 횟수/메모리.
- 저장 파일: 이전 아카이브와 새 attempt 모두; 잘라내지 않은 전체 기록의 품질 통계와 전체 frames 일치 여부(재개용 completedArm 경로는 제거됨).

## V06 — 동작 중/완료 직후 강제 종료

- 상태/목적: **NOT TESTED / 미실행**. 마지막 성공 저장본까지만 보존되는 계약 확인.
- 사전 조건: 첫 동작 전 세션과 1개 완료 checkpoint 있는 세션을 따로 준비.
- 순서: 첫 동작 중 종료 → 재실행. 별도 세션에서 다음 동작 중 종료. 다시 별도 세션에서 완료 표시 직후 저장 완료 표시 전 종료를 반복.
- 예상: 첫 저장 전에는 복구본 없음. 이후에는 마지막 pointer 커밋 동작까지 과거 기록으로 조회; 새 측정은 전체 여섯 동작을 처음부터 수행. 종료 직전 메모리만 있던 데이터 복구를 약속하지 않음.
- 실패 기준: 손상본을 성공으로 로드, 미완료 route 완료 처리, 중복 sequence/route.
- 로그/지표: 종료 시각, 마지막 receipt/current revision, 완료 표시와 저장 완료 표시 구분.
- 저장 파일: 공통 파일 세트; 전후 pointer/해시/완료 수 비교.

## V07 — checkpoint 저장 중 및 병합 요청 상태에서 종료

- 상태/목적: **NOT TESTED / 미실행**. 실제 OS 파일 시스템의 커밋 안정성 확인.
- 사전 조건: 긴 테스트 데이터로 저장 시간이 관측되는 세션; 직전 정상 checkpoint 확보.
- 순서: 다음 동작 완료 후 저장 중 Xcode Stop/OS 종료 → 재실행을 여러 번 반복. 빠른 완료/재보정으로 후속 요청이 있는 경우도 별도로 반복.
- 예상: pointer가 갱신되기 전엔 직전본, 이후엔 새 누적본. 미커밋 pending은 읽지 않음. 요청 병합되어도 최종 커밋본의 앞선 동작 포함.
- 실패 기준: raw/workspace 혼합 리비전, 최신본 손상인데 정상본 복구 실패, 대기 데이터가 저장 성공으로 표시됨.
- 로그/지표: 쓰기 요청/receipt 시각, pending 수(읽기 전용 확인), 리비전 ID, 프로세스 종료 방식.
- 저장 파일: 공통 세트와 고아 revision/pending. 정확한 중단 위치 미확인이면 세부 경계는 NOT TESTED 유지.

## V08 — 여섯 번째 완료·final 저장 중/후 종료

- 상태/목적: **NOT TESTED / 미실행**. 최종 완료와 최종 저장의 차이 확인.
- 사전 조건: 다섯 동작 저장 완료, 긴 여섯 번째 동작.
- 순서: 여섯 번째 완료 직후 종료 / final 저장 중 종료 / 최종 저장 완료 후 종료를 각각 별도 세션으로 실행.
- 예상: final pointer 전에는 다섯 동작 checkpoint, 이후엔 여섯 동작+workspace final. 실패/계산 중에는 저장 완료 문구 없음.
- 실패 기준: checkpoint를 최종 홀드 배치 데이터로 사용, final 없는데 저장 완료 표시, 재실행 중복 계산/저장 폭증.
- 로그/지표: build 횟수·소요 시간, storageState, memory/footprint, pointer commit.
- 저장 파일: state.mode final 여부, 양팔 report/routes/workspace/assumedRegion 상태(정지 데이터에서 추정 영역 부재는 정상일 수 있음).

## V09 — 손상/누락 파일 복구와 사용자 오류 표시

- 상태/목적: **NOT TESTED / 미실행**. 목록 발견과 직접 로딩을 구분하고 불가능한 복구를 안내하는지 확인.
- 사전 조건: 복제해 둔 테스트 컨테이너와 최신/직전 유효 revision. 실환자 원본 파일 변경 금지.
- 순서: 앱 종료 → 별도 테스트 복제본에서 최신 raw 손상, pointer JSON 손상, pointer 삭제, 양쪽 revision 손상을 각각 준비 → 앱 재실행 및 목록/불러오기 확인. 컨테이너 재주입이 지원되지 않으면 이 시험은 미실행 유지.
- 예상: 최신 손상 시 직전본, pointer 손상/누락 시 남은 정상 후보 발견 및 커밋 확인 불가 라벨/최종 result 차단, 전부 손상 시 오류 및 측정 새 시작 가능.
- 실패 기준: pointer 누락으로 검증 가능한 기록이 목록에서 숨김(수정 후 Mac PASS, 기기 미실행), 손상 데이터 정상 사용, 복구 불가인데 saved 표시.
- 로그/지표: savedAttempts, loadSnapshot 예외, recoveredPrevious 및 사용자 문구.
- 저장 파일: 변경한 사본 전체, 선택된 revision/해시, 복구 후 새 저장의 previousRevision.

## V10 — 재실행 후 새 측정·과거 좌표 보존

- 상태/목적: **NOT TESTED / 미실행**. 미완료 재개가 제거되고 새 측정과 과거 기록이 분리되는지 확인.
- 사전 조건: 정상 checkpoint와 final 사본, 테스트 수행자, 기존 attempt/session/frame 메타데이터 기록.
- 순서: 왼팔 일부 측정/저장 → 앱 종료 → 머리 위치/방향·기기 재착용·의자 위치를 조건별로 바꿈 → 재실행 → 과거 기록 조회 → 새 측정 시작. Final 조회도 별도 확인.
- 예상: 이어서 측정/이전 자세 재등록 버튼 없음. 과거 raw/frame/품질 통계 그대로 조회. 새 측정은 새 session/attempt/epoch/frame, 왼팔 수평부터 시작하며 이전 raw가 섞이지 않음. 동일 live 세션의 양팔은 같은 고정 기준 사용.
- 실패 기준: old frameID로 새 측정 진행, 이전 완료 route/손 점 재사용, 조회만으로 과거 파일 수정, Final 조회 차단(정상 커밋본 기준).
- 로그/지표: 전후 IDs/frame/epoch, hand/route, raw count, 파일 hash, 이전 기록 조회 여부 및 화면 버튼.
- 저장 파일: 구/신 attempt의 공통 세트. 과거 raw/workspace/frame 전체 불변과 새 파일 분리 확인. 좌표 정합 알고리즘은 이번에 추가하지 않았고 이전 epoch를 새 물리 세계의 등록으로 취급하지 않음.

## V11 — 실제 저장 공간 부족/권한/보호 오류·재시도

- 상태/목적: **NOT TESTED / 미실행**. 실제 오류 전달과 이해 가능한 실패/재시도 UI 확인.
- 사전 조건: 안전한 테스트 전용 기기/컨테이너. 파일 시스템 전체를 임의로 채우지 않음. 사용 가능한 OS/개발 도구의 저장 공간 제한 방법이 없다면 물리 공간 부족 시험은 미실행 유지.
- 순서: 제어 가능한 쓰기 실패 조건 준비 → checkpoint 실패 → 오류 확인 → 원인 해소 → 저장 다시 시도. final 실패도 별도 반복. 실패한 채 처음으로/설정으로/창 닫기 시도.
- 예상: Result.failure/throws가 도달, 실패 데이터 메모리 유지, reset 방지, retry 후 실제 커밋 뒤 saved. final 실패인데 모든 결과 저장 완료 표시 없음.
- 실패 기준: 성공 거짓 표시, 실패 데이터 삭제, 무한 재시도/중복, 오류가 화면 밖에만 존재.
- 로그/지표: 실제 CocoaError 코드·localizedDescription, storageState, UI 문구, raw 수, save/build 횟수. 기술적 오류 문구만으로 원인/행동이 명확한지도 사용자 관찰.
- 저장 파일: 실패 전후 pointer/리비전, final retry 결과 및 해시. 디스크 부족으로 메모리까지 유실되면 미저장 데이터 복구 불가임을 구분.

## V12 — 취소·창 닫기·공간 닫기·팔 전환 경합

- 상태/목적: **NOT TESTED / 미실행**. SwiftUI/Unity/UIKit 실제 라이프사이클 확인.
- 사전 조건: 왼팔 마지막 동작 전, 오른팔 진행 중, final 저장 중 조건별 별도 세션.
- 순서: 왼팔 완료 즉시 시스템 공간 닫기 → 상태 확인. 일반 제어창만 닫았다 재열기. 저장 중 Task 취소에 대응하는 OS 동작/앱 종료도 구분.
- 예상: 일반 창 닫기는 설계대로 tracking loop 소유권 유지. 공간 종료 시 없는 공간에서 새 팔 측정에 갇히지 않음. save Task 취소는 현재 동기 store에서 쓰기 중단을 보장하지 않음.
- 실패 기준: checking 단계에 갇힘(수정 후 논리 테스트 PASS, UIKit 실제 경합 미실행), 유령 runner, 오래된 spaceReady로 잘못 계속, 미커밋 saved.
- 로그/지표: UIApplication scene 연결 상태, immersiveReady/age, spaceIsOpen, phase/hand, runner/task 수.
- 저장 파일: 종료 동작까지의 checkpoint, attempt 중복/누락 여부.

## V13 — 장시간 최종 계산·메모리·열·렌더링

- 상태/목적: **NOT TESTED / 미실행**. 가변 수행 시간에서 실제 기기 자원 한계 확인.
- 사전 조건: Instruments 연결, 충분한 테스트 시간/저장 공간, 실제 환자 대신 안전한 반복 입력 수행자.
- 순서: 먼저 동작당 1/5/10/20초 및 여섯 동작을 정상 조건으로 실행한다(1초는 수동 완료, 자동 최소 3초 유지). 이후 정지 5분, 단일 동작 11분, 여섯 동작 각 10분을 예외/스트레스 조건으로 별도 실행. 손 누락 반복 조건 추가. 저장/최종 계산 중 제어 UI 반응과 mixed 프레임을 확인.
- 예상: 샘플 규모는 유효 poll 빈도에 비례; 메모리 증가 자체를 0으로 기대하지 않음. 제품 담당자가 정한 기기 예산 안에서 완료/저장/재시도 가능.
- 실패 기준: OS 메모리 종료, 유의한 UI 정지/열 저하/추적 악화, 저장 backlog 지속 누적. 임의 상한을 통과 기준으로 만들지 않음.
- 로그/지표: 기기 footprint/peak, allocation, CPU/열, frame rate, actual Hz, raw/legacy samples/qualityFrames, snapshot/capture/encode/build/write 시간과 대기열.
- 저장 파일: 공통 세트와 파일 바이트 수, 6개 완료 request 수/실제 write 수(병합 허용), 최종 원본과 Reader 출력 비교.

## V14 — 실제 결과의 Unity 소비

- 상태/목적: **NOT TESTED / 미실행**. 파서 호환성을 넘어 전달 경로의 커밋/등록 상태 확인.
- 사전 조건: 정상 checkpoint/final과 손상된 별도 테스트 파일, 현재 Native/Unity bridge 빌드.
- 순서: checkpoint 로드 → 배치용 최종 결과로 쓰지 않는지 확인 → final 저장 후 동일 revision만 전달 → Unity 좌표의 표식과 실제 손 측정 비교. 손상본/서로 다른 revision을 전달하는 경로가 차단되는지도 확인.
- 예상: Native store 검증을 거친 커밋본만 전달. Reader 단독은 state 해시/리비전 쌍을 검증하지 않으므로 호출 경로에서 보장 필요. epoch 재등록 실패 시 월드 변환 거부.
- 실패 기준: checkpoint 사용 가능 영역으로 오인, 구/신 리비전 혼합, 좌표 반전/단위 오류/정합 실패.
- 로그/지표: 전달한 경로·attempt/revision/frame/epoch, workflowStatus, 상태 파일 hash 검증 결과, Unity world 좌표.
- 저장 파일: 전달한 정확한 raw/workspace/state/current 사본과 최종 기기 결과.

실행 후 각 항목에 담당자/시각/실제 빌드, 결과(PASS/FAIL/RISK/NOT TESTED), 증거 파일 경로를 추가한다. 실패 재현으로 확인한 코드 수정은 별도 승인된 작업에서 진행한다.
