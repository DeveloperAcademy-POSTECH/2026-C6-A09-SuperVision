# #18 생성 코스 게임 통합

## 파트 4·9 — 변경

타이틀의 직접 게임 진입(명령1)은 개인화 옵션과 관계없이 `PersonalizedCourse(Result, seed, GeneratedCourseSettings)`를 사용한다. 개인화 OFF는 기본 `wide` 합성 자료로 생성하며 저장된 개인화 자료/테스트 선택을 읽지 않는다. 개인화 ON은 기존 실측/명시적 더미 선택을 유지한다. #104 측정 결과에서 시작하는 명령9/10의 단일 손 측정 경로는 별도로 보존한다. 예전 `float endHeight` 생성자는 과거 회귀 검사에만 남아 있으며 게임에서 호출하거나 실패 대체로 사용하지 않는다. Maker UI/편집/저장 포맷은 포함하지 않는다.

Python 원형 `output/authored-course-generator/{generator.py,config.json}`의 중앙 선택지, 일반 깊이 random walk, 세 A→B 방향, 선택 홀드를 옮겼다. 동일 seed의 Python 좌표를 그대로 재생하는 포트는 아니다. 하 코스 길이에 맞춰 구간당 일반 4개와 대안 2개를 배치한다. 구간별 깊이를 29–57cm에서 4.5cm 이내로 움직이며, A/B 방향은 원형 `(0.49,0.59,-0.23)`, `(-0.46,0.49,0.18)`, `(-0.06,0.73,-0.15)`의 정규화 벡터를 사용한다. 손 교대·권장 손·A 접촉·A 전체 당김을 강제하지 않는다. 현재 B만 필수이며 조기 B 획득도 유효하다.

일반 플레이는 `GoalHeight=10.584m`의 긴 코스(6구간)만 사용한다. 새 게임 명령1에서 seed1/7/42/73/97 중 하나를 무작위로 한 번 선택하며 같은 패턴이 연속 선택될 수도 있다. 다시하기 명령6과 시작 좌표 준비 재시도는 이미 캡처한 seed·길이·입력 자료를 유지한다. 타이틀의 난이도·패턴 선택은 제거했고 과거 `.difficulty`/`.seed` 저장값은 읽지 않는다. 가동 범위 비율은 바꾸지 않는다. 타이머는 기존 180초다. 이 높이는 일반 motor 목표이며 정상 양손 당김과 자동 안착의 별도 이동량을 덮어쓰지 않는다.

## 개발용 짧은 코스·마커 복구

`Assets/Scripts/ExperimentalClimb/GeneratedCourse.cs`의 `GeneratedCourseDevelopment`에서 코드로 설정한다. 기본값은 `UseShortCourse=false`, `ShowHoldMarkers=false`, `FixedSeed=null`이다. 짧은 코스가 필요하면 `UseShortCourse=true`로 두어 5.292m/3구간을 사용하고, L/R·A/B·방향·EASY/LATER·PULL/END 글자와 방향선을 보려면 `ShowHoldMarkers=true`로 둔다. 재현할 패턴은 `FixedSeed=7`처럼 지정한다. 별도 게임 화면이나 저장 설정으로 노출하지 않는다. 변경은 새 코스 생성 시 적용한다.

일반 플레이에서는 디버그 TextMesh/LineRenderer와 전용 재질 자체를 만들지 않는다. 도전 홀드의 보라색/진행별 색 구분, 회복 잠금/해제, 잡기·초크 피드백, 계획/획득/실제 palm 상한 기록은 유지한다. `GeneratedCourseSettings.lowerGoal/upperGoal`과 짧은 생성 경로를 삭제하지 않았다. Editor 회귀 실행에서만 기존 `DYNO_GENERATED_UPPER=0/1`, `DYNO_GENERATED_SEED`를 명시적 재현 override로 허용하며, 환경값이 없으면 실제 앱과 같은 긴 랜덤 코스를 사용한다.

## 파트 4·8 — 고정 기준·지원 경계

시작에 확보한 눈높이/yaw를 고정하고 홀드 당김 기준은 local Y −0.40m다. 이전 `DYNO.Personalized.chestDrop` 저장값, 높이 슬라이더·선 맞추기·확인 버튼은 사용하지 않는다. 머리 움직임으로 기준을 갱신하지 않는다. 현재 시작 head/yaw로 저장 측정 기준을 다시 맞추는 계약이며, 과거 AR world나 어깨·몸통 자세를 자동으로 복원/검증하는 기능은 아니다.

A를 배치한 뒤 고정하고, 계획 당김 후 A 접점의 실제 위치에서 A→B 방향으로 손별 지원 경로를 질의한다. 중심 원점 반경을 A→B 길이로 복사하지 않는다. 지원 ray의 92%에서 1.5cm를 뺀 길이와 회복 공간 상한의 교집합을 사용한다. 5mm 지원 표본에서 처음 unknown이 나오면 그 뒤를 사용하지 않는다. 수직 획득/당김 열도 연속으로 지원되는 run만 사용한다. 1.5cm 여유·5mm 간격·회복 40cm 제한은 구현/검사용 값이며 임상 처방이나 실제 최대 ROM이 아니다. 표본 사이의 연속 공간/장애물/신체 충돌을 증명하지 않는다.

B 뒤 회복은 남은 구간 길이에 따라 1–2개로 나눈다. 손의 B 당김 후 위치부터 회복 후보까지 지원 경로와 간격을 검사한다. 불가능하면 해당 구간을 최대 90회 재시도하고 한국어 이유와 함께 시작을 보류한다. 경계 확장, unknown 채우기, 다른 손 복제, 실측 실패의 더미 대체는 없다.

## 파트 4·7·12 — 실제 증폭 경로

`GeneratedCourseMappingAudit.swift`는 기존 `ReachBoundaryAmplifier` 자체를 별도 인스턴스로 실행한다. 동일 frameID/선택 workspace, 실제 환측 모델, 현재 열린 홀드의 최종 접점, 손별 직전 실제 위치를 사용한다. 필터·의도 가중치·ramp·속도 제한·holding offset·release fade를 유지하며 live amplifier의 상태는 바꾸지 않는다. 가상 접점 오차를 따라 실제 손을 작은 단계로 움직여 inverse 경로를 찾는다. 손별 측정 지원 영역에서 획득과 실제 당김을 검사한다. 생성 전 계획에서 손바닥 목표와 손가락 접점의 근사 차이는 남아 있다. 실제 입력에서는 별도 측정 손바닥 필드로 다시 검증하므로 그 차이를 허용량 확대에 사용하지 않는다.

증폭 OFF/ON과 기본/대안 경로를 모두 확인한다. 실제 손 지원이 먼저 끝나면 해당 홀드의 **고정 당김 상한만 낮추고** 같은 좌표의 선택 경로를 다시 찾는다. A/B 좌표·방향·GoalHeight는 움직이지 않는다. 연결이 안 되면 명확히 거절한다. 완료까지 경계를 넓히거나 높이를 강제하지 않는다. native 교정은 최대 24회다.

플레이 중에는 같은 XR 입력의 실제 Wrist–MiddleProximal 중점(`measurementPalm`)을 고정 게임 frame으로 변환해 상한을 추가 제한한다. 증폭된 손가락 접점을 측정 손바닥으로 대체하지 않는다. 손바닥이 unknown이거나 지원 밖이면 새 획득을 막고, 잡은 뒤에는 실제 손바닥의 남은 수직 경로에서 상한을 낮춘다. 재잡기나 증폭 전환으로 허용량이 늘어나지 않는다. `ReachAmplificationLink`는 잡을 수 있는 홀드의 최종 접점을 대상으로 동기화한다. 예전 holder transform 원점이나 잠긴 회복 미리보기를 목표로 보내지 않는다. 재질·모델의 실제 접촉면은 장착 후 다시 확인한다. 실제 palm 상한 변경은 합성 여부·손·몸 높이·고정 상한·실제 palm 좌표를 별도 이벤트로 저장한다.

## 파트 8·9 — 입력/UI

개인화 옵션을 켠 타이틀에는 명시적인 더미 토글과 넓음/좁음/비대칭/자료 부족 선택을 제공한다. 패턴·난이도 선택은 없으며 게임 시작 시 긴 코스의 패턴을 무작위로 고른다. 개인화 ON의 기본은 실측이며 최신 비합성 revision 하나만 사용한다. 일반 타이틀의 ‘바로 게임하러 가기’는 측정 없이 기본 합성 자료로 긴 코스를 시작하며 길이·패턴 선택 UI를 표시하지 않는다. 최신 미완료를 이전 완료 자료로 대체하지 않는다.

현재 새 측정 schema 2 `affected-three-plane-v1`은 환측 한쪽만 기록한다. 이 양손 코스와 자동 연결할 수 없다고 안내하며 건측을 복제하지 않는다. 완료된 기존 양손 schema 1만 실측으로 지원한다. 더미는 `Resources/GeneratedWorkspaces`의 명시적 합성 타원체를 기존 radial-patch/boundary schema로 인코딩한 것이다. bin의 `observed`는 fixture schema의 상태명이며 사람에게서 관측한 자료가 아니다. 실측·환자 기록으로 저장하지 않는다.

## 파트 5·12 — 지형·정상 계약

`IClimbLayout`, 최종 fitted contact, orientation, 뒷면 장착 plane과 실제 8개 bounds 꼭짓점을 지형 입력으로 사용한다. 지형은 홀드를 움직일 수 없다. 공유 산출물은 C6 `output/dyno-integration-20261105/game-contract.json` 및 `game-fixtures/*-fitted.json`이다.

기존 `MinimumSummitHeight`(실제 일반 접촉 bounds + contact padding +30cm), 60cm 양손 연속 턱, 정상 전용 시작 눈 아래30cm 기준, `SummitTopOut`의 당김/2.5초 자동 이동/안착 완료 계약을 유지한다. 마지막 일반 홀드와 motor 완료만으로 앱 성공을 게시하지 않는다.

## 파트 12·13 — 검증 경계

실행 결과는 `Tests/GENERATED-COURSE-VERIFICATION.md`를 따른다. Editor/host 모의 입력, Simulator 화면, 실기기 손/착용/편안함/임상 검증은 각각 별개다. 실제 손 자세·가동 범위·재미·피로 및 시간 설정의 적합성은 자동 검사로 확정하지 않는다.
