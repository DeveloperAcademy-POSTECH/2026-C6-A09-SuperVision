# 첫 시작 위치: 입력·카메라 적용 진단

2026-11-05. 작업 `fix/#101-pose-readiness`(초기 진단 브랜치 `fix/#47-pose-readiness`), 기반 `58bb47e`(#96 손 전환 포함, develop `e3a6abb`). PR #98의 런타임/브랜치는 수정하지 않는다.

## 상태

사용자는 진단 로그→원인 확인→수정→Vision Pro 설치를 승인했다. 최종 **DYNO Pose47 / build20261105.4706**의 설치·앱 목록 버전을 확인했고, 사용자가 **플레이 진입·고개를 돌려도 산 고정·맵 아래에서 첫 시작 모두 정상**이라고 확인했다. 이는 사용자의 핵심 실기기 성공 피드백이며 재시작·추적 유실·모든 입력 조건을 전수 확인한 결과는 아니다.

## 첫 진단판의 회귀와 복원

- `afee13f`의 초기 접근은 패키지 TrackedPoseDriver를 파생 컴포넌트로 교체하고 실제 적용 지점을 기록하는 것이었다.
- DYNO Pose 47 / `dev.supervision.pose47` / build `20261105.4703`: 일반 Device/BuildOptions.None export, xros Debug/Release, 개발 서명 검증 통과 후 설치/기기 앱 목록 버전 확인.
- 사용자가 **전체 풀 화면이 고개 회전을 따라오는 심각한 회귀**를 보고했다. 이 빌드는 비교용 정상 기준이나 첫 시작 문제 해결판으로 사용할 수 없다.
- 수집된 첫 실행 로그에서는 raw device head pose는 갱신되나 Camera Transform은0이었다. legacy trackingState 조회는 미제공이고 isTracked는 true였으며, action position은 HMD/HandheldAR 사이에서 선택됐고 rotation/tracking action은 HMD였다. 이 관측은 회귀 진단판의 데이터이며 원래 앱에서도 동일했다고 확대하지 않는다.
- 파생 추적기 교체를 철회했다. 원본 `58bb47e` Scene의 기존 TrackedPoseDriver 타입·모든 필드를 그대로 복원하고 별도 **읽기 전용** CoursePoseReadiness를 추가했다. 관찰자는 Camera Transform/입력 action을 변경하지 않는다.
- 복원 진단판 **build `20261105.4704`**: `DYNO_PLACEMENT_DIAGNOSTICS` + `DYNO_POSE_OBSERVE_ONLY`, 일반 Device export·xros Debug/Release·서명·기기 설치/버전 목록 확인 통과. **사용자가 이 판도 화면이 따라온다고 확인했다.** 따라서 추적기 타입 복원만으로 해결됐다고 판단하지 않는다. 같은 시점 기존 DYNO Hands96은 정상 고정된다는 사용자 확인을 받았다.

## 갱신 차단 기전과 4705 수정

4704의 별도 실행 로그는 단일 파일 복사 성공으로 확보했다. raw 머리 위치/회전은 바뀌지만 Camera Transform은 원점/identity에 남았다. legacy SDK의 trackingState feature는 미제공이었다. Input System의 HMD trackingState 바인딩은 default0으로 해석되며 패키지 TrackedPoseDriver가 이를 읽으면 Position/Rotation 양쪽 적용이 차단되는 경로를 소스와 실제 입력 이벤트 검사로 확인했다. 원래 정상 실행이 어떤 초기화 순서를 거쳤는지는 아직 직접 기록하지 않았으므로 이를 모두 같은 원인이라고 단정하지 않는다.

- 패키지 TrackedPoseDriver 원본 유지. 제공되지 않는 trackingState action의 바인딩을 비워 패키지의 공식 무바인딩 fallback을 사용한다. ignoreTrackingState=true로 모든 상태를 무시하지 않는다.
- 위치/방향을 하나의 HMD 입력으로 통일해 관측된 HMD/HandheldAR 선택 혼합을 제거한다.
- 배치 허용은 동일 HMD의 **isTracked + 현재 방문/원점 이후 새 위치/회전 + 이벤트 시각/수신 시각 + 실제 Camera Transform 일치**를 확인한다. 미니맵도 같은 확정 Pose를 사용한다.
- 관찰자는 입력·카메라를 쓰지 않는다. Input System callback 등록 순서가 바뀌어도 배치 조회 시 실제 Camera 일치를 재확인한다. Quaternion의 동일성은 Angle(q,q)의 float 오차 대신 부호 동치/성분 오차로 비교한다.
- 일반 머리 이동/회전은 맵을 움직이거나 카운트다운을 다시 시작시키지 않는다. 원점/추적/방문 변경만 새 기준을 요구한다.

**4705:** 일반 Device 새 export(BuildOptions.None, 진단 define만 포함)·xros Debug/Release·개발 서명 검증 통과. `dev.supervision.pose47` / DYNO Pose47 / build20261105.4705의 설치와 기기 앱 목록 버전을 확인했고 해당 앱만 terminate-existing으로 새로 실행했다. 이후 아래 재준비 오류를 확인했으므로 정상 확인본으로 사용하지 않는다.

## 4705의 로딩 지연 재준비와 4706 최종 수정

4705 기기 로그에서는 Camera가 raw pose를 따라 갱신되고 배치 직후 headInCourse=0, motorHeight=0이었다. 그러나 지형 로딩 중 입력 처리가 약0.35초 이상 늦어진 뒤 준비가24회 반복됐다. 그24회 모두 legacy isTracked=true, 원점 세대 동일이며 readiness 실패 이유만 pose-event-too-old였다. 배치 이후 감시에도 새 표본의0.25초 신선도를 요구한 구현 오류였다. 사용자 영상에서도 준비 오류·플레이 미진입 및 밑동이 떠 보이는 모습을 확인했다. 이 영상은 정상 Playing의 지형 정합 검증으로 사용하지 않는다.

4706은 `CourseHeadSample.valid`(실제 추적/공간 유효)와 `freshPose`(새 배치를 위한 신선도)를 분리한다. `CoursePlacementGate`는 둘 다 요구하되 배치 이후 `StillUsable`은 추적/원점 연속성만 검사한다. 머리 정지·위치 변화량·고정 추가 대기는 사용하지 않는다. 로딩 때문에 확정 코스를 반복 파괴하지 않는다.

기기용 새 export·Debug/Release·개발 서명 검증 통과. **4706 설치/정확한 버전 목록 확인 성공**. 자동 새 실행은30초 응답 시간 초과였으므로 실행 성공으로 기록하지 않고 사용자가 직접 열어 확인했다. 사용자 결과는 위 상태 절과 같다. 정상 플레이 시 밑동/지형 정합과 모든 재진입 조건을 에이전트가 별도 영상으로 관찰한 것은 아니다.

사용자 확인 후 수집한4706 로그 snapshot에서도 **한 방문에 배치1회 → Countdown → Starting → Playing → Paused**를 확인했다. 배치 시 fresh pose=true, headInCourse=0, motorHeight=0이었다. 실행 중 복사한 마지막423번째 행은 쓰기 도중의 부분 행이어서 제외했고 완전한422행을 분석했다(`fixed4706-device.jsonl`, `fixed4706-summary.json`). 이전24회 준비 반복과 구분한다.

진단 로그는 앱 Documents/PlacementDiagnostics에만 저장한다. 첫 디렉터리 복사는 네트워크 오류로 끝났으므로 부분 수집으로 취급한다. 완전한 JSONL 행의 관측과 파일 전체 전송 성공을 구분한다. 첫 시도에는 command0까지 사건으로 기록돼 로그가 불필요하게 커졌으며 복원판은 실제 명령만 기록하도록 수정했다. 원시 로그는 Git에 포함하지 않는다.

## 입력 경로 검사

`PoseReadinessChecks.Run`은 합성 XRHMD 장치에 실제 Input System State/Delta 이벤트를 넣고, 패키지 TrackedPoseDriver와 실제 Camera/Controller를 거친다. 플랫폼 공간/원점 가용성만 Editor 주입으로 대체한다.

- 최초 기존 조건이 새 pose 이벤트 없이 캐시된 tracked Camera pose를 받아들이는 경로를 재현.
- 실제 장치 position/rotation valid 상태와 Camera 캐시 일치 확인.
- tracking-only/position-only 이벤트는 새 양쪽 pose를 대체하지 못함.
- 같은 값의 새 이벤트와 정상0좌표는 허용.
- 재시작/공간 재열기/부모 offset 변경 후 이전 pose를 재사용하지 않음.
- 추적 유실·원점 미준비, 과거 시각의 이벤트가 지금 도착한 경우 차단.
- 위치/회전 입력 출처 불일치 차단 및 정상 출처 복구.
- 실제 Controller의 첫 준비·움직이며 카운트다운·코스 고정/상승0·재시작 후 최신 pose 정렬 확인.
- raw pose가 갱신돼도 trackingState0 바인딩으로 Camera가 멈추는 현상 재현. 무바인딩 fallback 후 위치/회전 복원, isTracked=false 차단 및 재획득 확인.

초기 파생형에서17조건, 후보 준비 조건 추가 후25조건/Controller 검사 통과. 복원한 원본 추적기+관찰자에서도25조건/Controller 검사 exit0(`pose-observer-checks.log`). 최종 입력 검사 **32조건 + 실제 Controller, exit0**(`pose-tracking-state-fix-verified.log`, `UNSUPPORTED_TRACKING_STATE_REPRODUCED_AND_FIXED`, `POSE_READINESS_CONTROLLER_PASSED`). 입력 주입은 약90Hz, 정상 이동은 제한된 범위로 수행한다. 반복 assertion 수는 별개 조건 수로 세지 않는다.

최종 분리 후32조건/Controller 재검사와 **0.45초 pose 샘플 공백 동안 추적 신호는 유지**하는 재현도 exit0(`pose-capture-gap-final.log`). 새 배치는 차단하면서 기존 코스·카운트다운은 유지하고 Playing/재시작까지 도달함을 확인했다(`POSE_CAPTURE_GAP_MONITOR_PASSED`).

첫 검사 시도는 batch Editor의 입력 focus 때문에 게임 입력이 처리되지 않았고, 검사 전용 IgnoreFocus/AllDeviceInput 및 종료 시 복원으로 보완했다. 별도 첫 Controller fixture의 Forest 누락도 실제 Forest 로드를 사용하도록 수정했다. 이 실패들은 제품 원인 확인으로 사용하지 않는다. 기존 SearchDatabase 초기 인덱싱 예외는 검사 성공과 별도 기록했다.

최종 분리 후 기존16조건 `PlacementCausalityChecks`와 전체 등반/손/정상/휴식/재시작/타이틀·절벽10시드 검사 exit0(`pose-gap-final-look-around.log`, `pose-gap-final-course.log`). 32홀드/31획득/5.292m 완등, 메뉴 손 전환도 통과했다. 카메라 설정 변경 후 측정 Play 회귀도 exit0(`pose-final-measurement.log`); 이후 수정은 코스 배치 감시의 신선도 분리다. 기존 배치 fixture에 AudioListener만 추가해 대량의 무관한 오디오 경고를 줄였다. 화면을 직접 관찰한 Simulator 검사가 아니며 녹화/실제 손 검증을 대체하지 않는다.

## 현재 준비 조건

일반 기기 빌드는 현재 공간 방문/원점의 새 입력과 일치하는 Camera pose를 배치에 사용한다. 기존 정지·큰 머리 이동 재시작은 재도입하지 않는다. 4704 비교판만 이 조건을 비활성화했다. 기기 사용자의 핵심 성공 확인과 자동/빌드 검사 및 미확인 조건을 구분한다.

## 로컬 근거

`.local-work/pose-input-baseline4.log`, `pose-readiness-fixed2.log`, `pose-observer-checks.log`, `pose-look-around-regression.log`, `pose-course-regression.log`, `diagnostic-source-snapshot.json`, `observer-source-snapshot.json`, `pose-diagnostic-export.log`, `pose-observer-export.log`, `pose-diagnostic-build-sign.log`, `pose-observer-build-sign.log`, 각 설치/앱 목록 JSON. 생성 Xcode·개인 서명·기기 로그는 로컬 전용이다.

최종 근거는 `pose-capture-gap-final.log`, `pose-gap-final-look-around.log`, `pose-gap-final-course.log`, `pose-final-measurement.log`, `pose-gap-fixed-export.log`, `pose-gap-fixed-build-sign.log`, `pose-gap-fixed-install.json`, `pose-gap-fixed-installed-app.json` 및 `gap-fixed-source-snapshot.json`이다. 정리 전 `b2183ea`의 런타임·후처리·Scene과 설치판의 SHA256 일치를 확인했다. 이후 PR 정리본의 검사 범위는 아래 절과 구분한다. 사용자 영상·원시 추적 로그·프로비저닝은 발행하지 않는다.


## PR 전 코드 정리 (#101)

- 더 이상 쓰지 않는 `DYNO_POSE_OBSERVE_ONLY` 비교 우회를 제거했다. 일반/진단 기기 빌드는 같은 준비 조건을 쓴다.
- 관찰자에서 입력 action을 바꾸는 공개 proxy 세 개와 공개 driver 접근을 제거했다. Editor 검사는 패키지 driver를 직접 구성한다. 사용하지 않는 virtual 확장도 제거해 관찰자를 sealed로 제한했다.
- 진단 exporter의 오래된 성공 버전 표시를 실제 v5 기록과 일치시켰다. 조건부 기록·분석 도구와 재발 방지 검사는 유지한다. 진단 define 없는 일반 앱에는 파일 기록기가 포함되지 않는다.
- 정리 후 `PoseReadinessChecks.Run` 재실행 exit0: 입력32조건·0.45초 pose 공백·실제 Controller Playing/재시작 통과(`pose-pr-cleanup-checks.log`). 기존 SearchDatabase 초기 인덱싱 예외는 별도이며 검사 실패로 숨기지 않는다.
- 새 기기 export exit0(`pose-pr-clean-export.log`), xros Debug/Release 모두 BUILD SUCCEEDED 및 exit0(`pose-pr-clean-Debug.log`, `pose-pr-clean-Release.log`). 정리본 원본 SHA256은 `pose-pr-clean-source-snapshot.json`에 저장하고 일치를 확인했다.
- 정리본은 새로 기기에 설치하거나 착용 검사하지 않았다. 사용자 기기 검증은4706 핵심 세 동작의 범위다. PR은 손 전환 #98 브랜치를 대상으로 해 그 변경을 중복 표시하지 않는다. #98 병합 후 develop 대상 변경과 #101 자동 종료 조건 재확인이 필요하다.
