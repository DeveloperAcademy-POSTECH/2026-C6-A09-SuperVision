# #107 고정 홀드 지형 검증 — 2026-11-05

## 파트 5·9 — 구현 범위

`feat/#107-hold-driven-rock`, 기반 `f66eef7`. 코어 `8615fcf`, 실제 footprint 전달 `db1f774`. 코스·Controller·motor·SwiftUI·셰이더·지면 생성기는 수정하지 않았다. 메이커와 원본 개인화 체크아웃도 수정하지 않았다. 상세 알고리즘·시험값·예외는 [문서](../Docs/HOLD-DRIVEN-ROCK-KO.md)를 따른다.

## 파트 12–13 — 수행한 검사

| 환경 | 범위 | 결과 |
|---|---|---|
| Unity6000.3.27f1, 독립 최소 프로젝트, batchmode/nographics | 실제 Mesh/Quaternion/JsonUtility, 37코스 | exit0, **552,624 assertions**, 최대17,010삼각형 |
| Unity 번들 Mono/Roslyn host | 같은 생성 소스, 배열 Mesh 대체, seed pose rotation만 identity | exit0, 552,607 assertions, 최대16,998삼각형 |
| 통합 중인 게임 Assembly-CSharp에 대한 adapter 컴파일 | 실제 runtime API와 새 코어/ClimbBackdropView | exit0; 이중 참조되는 NaturalCliffMesh 경고와 Editor에서 미사용 field 경고 |
| 실제 Unity 메시 오프라인 렌더 | 정면/사선·기존32홀드·맞춤29/58홀드 | 이미지 직접 확인, Simulator 화면 아님 |

동시 실행은 공유 `build.lock` 디렉터리의 원자적 생성으로 제한했다. 게임 담당의 잠금을 기다린 뒤 본인 토큰으로만 해제했다. 최소 프로젝트 캐시는 약4MB로 다른 작업 캐시의 삭제·공유 symlink·타 프로세스 종료가 없었다.

검사 내용:

- 모든 홀드의 위치·quaternion 입력 불변, 정확한 footprint 안9지점의 실제 삼각형 부착·법선과 전면 관통/가림 검사.
- 홀드마다 정면·위·좌우 위쪽의4개 접근 선분 검사. 실제 v2는 최종 front contact를 목적점으로 사용하고, 보수적 v1/합성은 backing 앞8cm를 시험 목적점으로 사용한다.
- 모든 메시 모서리의2면 공유와 반대 winding, NaN/Infinity·퇴화·빈 구역·구성원 중복 검사.
- 구역별2–4개/필요시 단독 배정, 최종 전체 평면 편차·대표/구성원 법선, 실제 삼각형 연결성으로 구한 넓은 공면 구역 면적(시험 하한0.06m²).
- 중앙 정상60cm·테두리1.30m·마지막 평면 깊이·높이 하한과 최대 깊이/하단 지면 연결 유지.
- 충돌하는 XY 장착 평면은 명시적으로 거부하며 임의 홀드 이동 없음.

37코스 구성은 기본32홀드11시드, 서로 다른 깊이/경사의 비대칭54홀드11시드, seeded8/62/202홀드, 비대칭106홀드, 60cm 폭 장착 시험, runtime-host short/long·좁음·넓음·비대칭8개, **실제 Unity 모델 fitted short/long2개**다. 입력 schema·상태·SHA256은 [evidence.json](HoldDrivenRock/evidence.json), 실제 fitted 입력은 [fixtures](Fixtures/HoldDrivenRock/README.md)에 보존했다. 전체 앱에서 새 지형을 사용한 플레이 검증과 입력 좌표를 받아 하는 이 지형 검증을 구분한다.

## 실제 Unity 측정

| 입력 | 홀드 | 삼각형 | 생성 시간 | 그룹 면 최소 면적 |
|---|---:|---:|---:|---:|
| seed20261031 | 32 | 3,212 | 96.2ms | 0.1937m² |
| 실제 fitted short | 29 | 3,492 | 73.4ms | 0.4147m² |
| 실제 fitted long | 58 | 6,834 | 216.9ms | 0.4065m² |
| 60cm footprint | 12 | 1,672 | 23.9ms | 0.6068m² |
| seeded 최대설정 스트레스 | 202 | 17,010 | 1,558.0ms | 0.1031m² |

전체 최소 그룹 면적0.07498m², 최종 대표 평면 최대 편차0.179934m, 법선 내적 최소0.90164. 각 코스 시간은 메시 생성만 측정하며 검사·덤프·그림 생성은 제외한다. 첫 JIT/시스템 부하·런타임 차이에 따라 달라지며 성능 평균이나 기기 수치로 사용하지 않는다. host와 Unity는 삼각형 수가 조금 달랐으므로 실제 Unity 수치를 기준으로 보고했다. 초기6,000삼각형/1,500ms 목표의 초과를 숨기지 않고 길이에 따른 검사 허용량과 스트레스 한계를 기록했다.

## 수정·실패 이력

- 작은 수치 절단 조각이 면3개를 공유하거나 틈을 만들었다. XY 오차를 높이 스케일에 맞추고 절단 계산의 정밀도를 높였으며, 공간 셀 기반 접합과 기존 RemoveSlivers 성능 수정을 보존했다. 최종37코스 닫힘 검사 통과.
- 깊이가 다른 고정 홀드 위쪽으로 접근하는 선분이 암반을 통과했다. 위쪽 연결을8→22cm로 늘리고 아래쪽8cm는 유지했다. 최종 접근 검사 통과.
- 마지막 단독 홀드를 피하려고4+1을3+2로 재배정한 후보는 다른 fixture의 연결 평면 면적이0.0512m²로 줄어 제외했다. 최종 short의28번 홀드는 넓은 단독 면으로 남고 예외를 보고한다.
- 초기 최소 Unity 실행에서 v1 시험 JSON에 없는 선택적 장착 객체가 JsonUtility에서 기본 객체로 만들어져 시험 어댑터가 z=0 평면을 읽었다. 시험 입력 parser를 schema별 필수 필드로 분리한 뒤 재실행 통과했다. 지형 코어나 실제 runtime footprint 경로의 결함으로 기록하지 않는다.
- `.local-work` 이름 경고, 종료 시 thread/debugger/usbmuxd 경고가 로그에 남았지만 최종 검사와 종료 코드는0이었다.

## 재현

전체 앱 Editor에서는 `HoldDrivenRockChecks.Run`을 실행한다. 전체 앱과 분리해 실제 Unity 메시를 검사하려면 저장소 루트에서 `python3 Tests/HoldDrivenRock/run_unity_geometry.py`를 실행한다. 공유 잠금이 사용 중이면 exit75로 끝나며 다른 작업을 종료하지 않는다. Unity 설치 위치는 `UNITY_EDITOR_CONTENTS`로 지정할 수 있다.

빠른 소스 계산 검사는 `python3 Tests/HoldDrivenRock/run_host.py`다. 두 runner의 기본은 커밋된 실제 fitted2개와 합성27개로 총29코스다. 이번37개 전체를 재현하려면 `DYNO_TERRAIN_FIXTURES`를 공유 game-fixtures 경로로 지정한다. 이 폴더에는 커밋되지 않은 보수적 v1 추가8개가 있다. host의 Mesh/회전 대체를 실제 Unity 검증으로 부르지 않는다.

[Unity 결과](HoldDrivenRock/unity-results.json) · [host 결과](HoldDrivenRock/host-results.json) · [실제 Unity 메시 시안](Artifacts/HoldDrivenRock/terrain-preview.png) · [같은 fitted 입력 전후 비교](Artifacts/HoldDrivenRock/terrain-comparison.png). 전후 비교는 host 배열 렌더로 before3,774/after3,488삼각형이며 위 실제 Unity 수치와 구분한다.

## 미수행

전체 앱 Debug/Release·Simulator 실행/화면/녹화·실제 손·기기 양안/체감/성능은 지형 담당이 수행하지 않았다. 시작 지면·로컬 질감·표시량·자원 정리는 소스 보존과 BaseRim/mesh 계약 검사 범위이며 새 전체 앱 회귀 완료의 주장이 아니다. 게임 담당의 최종 통합 결과가 필요하다. 원격 발행·push·PR·병합 없음.
