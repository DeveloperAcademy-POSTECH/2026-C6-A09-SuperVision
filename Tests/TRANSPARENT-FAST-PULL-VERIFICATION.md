# #113 절벽 투명 시작·빠른 당김 — 2026-11-05

기반 `origin/develop=5d99fcf`, 별도 `fix/#113-transparent-cliff-fast-pull`.

## 파트3·4 — 빠른 당김

`PrototypeGripProvider`, `VerticalClimbMotor`, `SummitTopOut`의 기존0.75m/s 해제/상승 제외를 제거했다. 터치·주먹 모두 유효한 하향 이동분을 상승에 반영하며, 빠른 당김을 이유로 재획득 차단도 생기지 않는다. 사용하지 않는 `fastPullSpeed` 설정을 제거했고 `ClimbRelease.FastPull`의 기존 enum 숫자는 호환성 때문에 보존했다. 정상 양손 조건·당김 끝점은 변경하지 않았다.

추적 유실/오래된 표본/불연속·프레임당15cm·불연속 속도2.5m/s 등의 기존 입력 검증은 유지했다. 모든 속도의 오류 입력을 보상하는 변경은 아니다.

## 파트5·9 — 투명 시작

- `PlaceholderCourseView`와 `ClimbBackdropView`의 초기 표시량0.
- SwiftUI 저장 기본값과 네이티브 getter의 값 없음 폴백도0.
- 실제 네이티브 시작/재시작 명령1·6·9·10을 소비할 때 저장된 표시량을0으로 초기화. 명령 처리 전에 바꾸므로 새 코스의 첫 메시가 불투명하게 나타나지 않는다.
- 메뉴에서 바꾼 값은 같은 코스의 일시정지/재개에서는 유지. 표시량0의 기존 얇은 윤곽선과 홀드는 유지.

## 파트12–13 — 검증

- `ExperimentalClimbChecks.Run`: Unity6000.3.27f1, exit0,43조건 및 배치100시드. 양 잡기 모드의 빠른 당김 유지/상승, 빠른 당김 후 휴식·동일 면 재획득, 정지 무보상, 실제 접촉 이탈/그립 이완·유실·표본 공백·재획득 무보상 포함.
- `SummitTopOutChecks.Verify`: 터치/주먹 각각 양손1m/s 당김40mm 상승, 양손 유지·공통 이동량·유실·정상 안착 기존 검사 통과. 위 core 검사에서 함께 실행.
- `TransparentCliffChecks.Run`: 실제 팀 홀드 모델을 먼저 맞춘 뒤 실제 절벽 메시 생성. 투명 첫 상태·홀드 유지·메뉴60% 변경·일시정지/재개 유지·새 메시0%·상승량 불변, exit0. 기존 전체 게임 준비를 성공 처리하거나 완등 값을 주입하지 않았다.
- `python3 Tests/check_cliff_start.py`: production Swift 네이티브 함수 본문과 실제 mailbox를 사용하고 환경 의존성만 분리한 Mac 검사. 저장값 없음·시작/재시작/좌우 측정 명령·메뉴 변경·정지/재개/타이틀 명령의 값 보존·clamp 통과. 전체 visionOS 실행을 대신하지 않는다.
- `python3 Tests/check_summit_chest.py`: 기존449조건 통과.
- `TitleEntryBuildVerification.Run`: 비 Development 일반 Simulator 새 출력, 실제 측정 scene/Forest·타이틀 구성·후처리2회 안정성, exit0.
- Xcode Simulator Debug/Release: 최종 빌드 결과는 아래 최종 상태 참조.

### 전체 진입 검사의 당시 제한 (`20792bf` 단독)

기반 develop `5d99fcf`의 `DevelopmentCourseChecks.Run`은 첫 유효 입력 진입을 `Begin()`으로 직접 호출해 Play 직렬화된 빈 개인화 JSON을 읽는 문제가 있었다. 실제 시작 명령1로 검사 진입만 바꿔 재시도하면, 당시 `ClimbBackdropView.BuildWhenReady`가 fitted contact가 준비되기 전에 읽어 `Fitted hold contact missing`으로 준비에 실패했다. 이 메서드의 순서/대기는 #113 변경 전후 동일하다. Controller는 지형이 완성된 뒤 홀드를 활성화/맞춤하는 순서여서 작은 정책 변경에 준비 파이프라인 수정을 섞지 않았다. 검사 진입 시험 변경은 되돌렸고 위 전용 실제 메시 검사는 이미 맞춘 모델을 입력으로 사용했다. **이 단독 커밋의 전체 게임 진입/완등 회귀는 미완료였다.** 후속 #115 통합 재검증은 아래와 구분한다.

초기 실패·두 번째 실패 로그는 `.local-work/113-play-initial-failed.log`, `.local-work/113-play.log`에 있다. 멈춘 검사는 본 작업의 Unity 프로세스만 종료했다. SearchDatabase 인덱싱 예외와 `.local-work` 이름·종료 경고도 로그에 별도로 남았다. 다른 작업의 프로세스/캐시는 종료·삭제하지 않았다. 캐시는 APFS 복제로 독립 재사용했으며 공유 symlink는 만들지 않았다. Unity가 import/export하면서 변경한 무관한 파일은 이 작업에서 생긴 변경만 원복했다.

Simulator 화면을 직접 확인하거나 녹화하지 않았고 실기기 설치/실제 손·착용 검증도 하지 않았다. 코드 push·PR·병합은 수행하지 않았다.

## 최종 빌드 상태

일반 Simulator 새 출력의 Xcode27.1 / xrsimulator27.0 **Debug·Release 모두 BUILD SUCCEEDED(exit0)**. 서명은 비활성화했고 설치/실행하지 않았다. 수정한 Swift UI/플러그인과 출력 사본의 SHA256 일치 및 기존 Created by 헤더 보존을 확인했다. 로그: `.local-work/113-core.log`, `113-visual.log`, `113-export.log`, `113-Debug.log`, `113-Release.log`.

## #115 / PR #116 통합 재검증 — 2026-11-05

사용자 요청으로 [PR #116](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/116)의 head `97256f8`(핵심 수정 `5b55851`)을 가져와 #113 브랜치에 로컬 병합했다. 병합 커밋은 `a5171dc`이며 원격 PR 병합·코드 push는 하지 않았다.

### 파트5·9 — 준비 순서 수정

PR의 일반/개인화 모드 시작 시점 고정, 일반 코스의 남은 개인화 JSON 제거, 빈 JSON의 seeded 처리, 홀드 활성화 및 fitted contact 준비 후 절벽 생성 대기를 반영했다. #113의 투명 기본값과 빠른 당김 처리는 보존했다.

### 파트12–13 — 통합 검사 결과

- `DevelopmentCourseChecks.Run`: 일반 32홀드·5.292m 완등, 정상 일시정지/재개, 재시작·종료·시간초과·결과·타이틀 확인 응답까지 exit0. 기존 준비 실패는 재현되지 않았다. 가상 장갑·초크·메뉴 전환 및 절벽10시드도 통과했다.
- 일반 코스에 부분 fixture와 잘못된 과거 개인화 JSON을 넣고 시작 직후 개인화 설정을 변경해도, 시작 때 고정한 seeded 코스로 준비/카운트다운에 진입한다. 실제 홀드 맞춤과 절벽 생성 완료, 새 게임/재시작 표시량0을 확인한다. 일반 코스에서 사용하지 않는 fixture의 양손 완성 여부를 검사하던 과거 기대는 #115 동작에 맞춰 갱신했다.
- 기존 절벽 검사의 고정 높이 ±4.5cm 표본은 짧은 실제 홀드3의 뒤쪽 범위를 약17.8mm 벗어나 실패했다. 제품 메시를 변경하지 않고 각 실제 fitted 뒤쪽 면의9개 점을 삼각형에 투영해 위치와 법선을 검사하도록 고쳤다. 닫힌 메시·비퇴화 삼각형·정상·윤곽 검사는 유지했다.
- 코어43조건·배치100시드·양 잡기 모드의 빠른 당김/정상 검사, 실제 메시의 투명 시작/메뉴/재개 검사, Swift 시작 명령 검사와 정상449조건을 다시 통과했다.
- `GeneratedCoursePlayChecks.Run`: `wide` fixture·seed20261031·긴 코스10.584m, exit0. 실제 motor에 모의 손 표본을 넣어 모든 B 경유·정상 양손 당김·안착·결과까지 진행했고 높이/완료 값을 주입하지 않았다. 실제 손바닥 정보 없음/범위 밖 접촉 거부, 일시정지/재개, 재시작의 시드/최종 접점 보존, 타이틀 확인 응답, 다음 새 게임의 새 시드 선택까지 통과했다. 실행은 `DYNO_PERSONALIZED=1`, `DYNO_PERSONALIZED_EXAMPLE=1`, `DYNO_GENERATED_UPPER=1`이며 fixture는 코드 기본값 `wide`를 사용했다.
- 일반 비 Development Simulator **새 export** 및 Xcode **Debug·Release BUILD SUCCEEDED**. 기존 자체 빌드 캐시를 재사용했고 새 출력 중 내용이 바이트 단위로 같은 소스2467개만 이전 수정 시각을 재사용했다. 변경 소스는 정상 빌드 대상으로 처리했다.

로그: `.local-work/113115-core.log`, `113115-play.log`, `113115-visual.log`, `113115-personalized.log`, `113115-export.log`, `113115-Debug.log`, `113115-Release.log`. 통합 초기의 고정 표본 검사 실패는 `113115-play-first-mount-failed.log`, `113115-play-legacy-probe-failed.log`에 남겼다. SearchDatabase 인덱싱 예외, `.local-work` 이름 및 종료 경고는 별도이며 최종 실행 검사는 exit0으로 끝났다.

위 등반은 Unity Editor 모의 손 입력 검증이다. Simulator 화면 실행/녹화·실기기 설치·실제 손 검증은 수행하지 않았다.
