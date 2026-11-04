# 초기 진입·카운트다운 둘러보기 (#77)

기준: develop `e5cfec4`. 최초 배치 시 0.5초 정지/3cm/5도 유지 조건을 제거하고, 배치 후 위치 이동과 수직 시선을 추적 유실과 분리했다. Camera/부모 ID·부모 행렬 변경 및 추적 무효에 대한 재준비는 유지한다.

## 자동 검증 — 2026-11-04

Unity 6000.3.27f1 Editor batch의 `PlacementCausalityChecks.Run`: **16조건 통과, exit 0**.

- 안정 좌표, 페이드 중 머리 Y±0.6m/Z+0.3m 이동: 기존 코스 객체·위치·회전·미니맵 유지.
- 배치 전 아래보기 60도/87도: 수평 방향을 정할 수 있을 때 배치. 87도에서 정면으로 돌아오면 진행.
- 움직이며 진입: 입력을 읽을 때마다 위치 4cm·방향 10도 변경해도 첫 유효 읽기로 배치. 정지 구간 요구 없음.
- 카운트다운 둘러보기: 좌우 회전, 수직 위/아래 보기, 좌우 위치 이동을 계속 주입해도 코스 재생성 없이 Playing 도달. 배치·미니맵 고정.
- 준비/카운트다운 중 추적 유실 및 부모 공간 변경: 정리 후 유효 기준점 재확보.
- 추적 지연, 20초 시간초과, 준비 취소, 플레이 중 이동·휴식/재개, 다시하기 확인.

근거는 로컬 `look-around-check.log`, `placement-look-around-results.json`이다. 기존 Editor SearchDatabase 인덱싱 예외는 제품 검사와 별도로 남았다.

`DevelopmentCourseChecks.Run` 최종 재검사 **exit 0**: 완등·정상 휴식/재개·다시하기·종료·시간초과·결과·타이틀 및 절벽 10 seed 검사 통과 (`look-around-full-flow-final.log`). 앞선 수정본 실행은 재시작 초기 상태 검사 실패, 재실행은 stage 7/hold 31 시간초과였다. 비교용 수정 전 develop 실행은 exit 0 (`look-around-baseline.log`). 수정본 최종 재실행은 통과했으나 앞선 실패의 정확한 원인은 미확정이며 이력으로 남긴다. 초기 상태 검사 실패 메시지에 실제 시간·높이·사용 홀드·모의 입력 값을 추가했다.

기기 export는 셰이더 컴파일 지연(수백 초 동안 640개 중 약 20개 변형 처리)으로 중단했다 (`look-around-device-export.log`, exit 143). 이번 수정본의 xros Debug/Release 빌드·서명 성공은 확인하지 못했다. 중단 과정의 생성 설정·임시 에셋 변경은 원복했다.

## 검증 한계

입력은 합성 Transform/추적 상태이며 실제 기기 재현이 아니다. Simulator 화면을 관찰하거나 녹화한 검사가 아니며 수정본의 실기기 설치·착용 검증은 미수행이다. 이전 실기기 재시작의 정확한 분기는 로그로 확인하지 않았다.

원시 추적 입력의 갱신 시각 검사는 별도 후속이다. 같은 위치 유지나 반복 조회 횟수를 새 추적 표본으로 간주하지 않으며, 이번 수정이 오래된 입력 탐지까지 보장하지 않는다. 시스템이 머리 좌표만 보정하는 경우와 실제 사용자 움직임은 이 검사만으로 구분할 수 없다.

## Simulator 실행 — 2026-11-04

수정 커밋 `204b001`의 DevelopmentLauncherExport(Simulator)와 Xcode xrsimulator Debug 빌드 통과. 전용 `DYNO Placement 77` / visionOS 27.0 시뮬레이터에 `com.SuperVision.DYNO`를 설치·실행하고 DYNO 시작 화면을 직접 확인했다. 이 확인은 카운트다운 중 둘러보기/실제 손 조작 검증을 뜻하지 않는다. 기기용 Debug/Release 미확인 상태도 유지한다.

로컬 근거: `look-around-simulator-export.log`, `look-around-simulator-Debug.log`, `look-around-simulator-start.png`, `look-around-simulator-start-12s.mp4`.
