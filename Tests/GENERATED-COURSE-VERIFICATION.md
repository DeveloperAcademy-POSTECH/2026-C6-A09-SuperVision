# #18 생성 코스 검증 — 2026-11-05

## 완료한 자동 검증

- Unity 6000.3.27f1의 실제 JSON reader와 planner: 넓음/좁음/비대칭 × 하/상 × seeds 1/7/42/73/97/20261031, **195,653 assertions 통과**. 중앙 선택지·A→B 방향·회복1–2개·각 경로의 지원 표본·B 순서·정확한 일반 GoalHeight 및 자료 부족 거절.
- `Tests/check_generated_native.py`: 같은 C# planner를 실제 Unity managed Vector3/Mathf로 컴파일하고 Swift production amplifier를 dylib/C ABI로 직접 연결. seeds7/20261031, 세 유효 더미·양난이도·기본/대안·증폭 OFF/ON, 최신 revision/비합성 분리·frame 불일치 모델 거절·옛 chestDrop 무시를 확인했다. source hand 복제와 미측정 방향 확장은 없다. 좁은 입력은 한 번의 고정 pull-cap 교정으로 같은 좌표에서 경로를 다시 찾았다. 교정 뒤 접점 불변 검사 포함. 최종 수치·시간은 로컬 `.local-work/native-final.log`를 따른다.
- 기존 Swift 증폭 공식·경계/unknown·입력 연속성·해제·store/C ABI 회귀 통과. 기존 정상 가슴 기준 검사 **449개 통과**.
- Unity 실제 모델 fitting/접촉 및 public 모의 손 입력: 하 넓음(기본), 상 넓음(대안), 하 좁음(기본)에서 **실제 motor → 모든 B → 일반 GoalHeight → 양손 정상 턱 → 자동 안착 → 결과 → 다시하기 → 휴식/재개 → 타이틀 정리 acknowledgment 통과**. 높이/완료/성공 값을 직접 쓰지 않았다. 상도 기존180초 안에서 성공 결과에 도달했다. 각 홀드에서 검사용 pause/reacquisition을 수행한다.
- 최종 `short-fitted.json`, `long-fitted.json`은 보이는 실제 모델의 8개 bounds corners·최종 접점·장착 plane·정상 edge/landing을 Unity에서 추출했다. host의 보수적 footprint와 구분한다.

이는 Editor/host 모의 검증이다. 화면을 본 검증·실제 손·실기기·임상 검증이 아니다. Editor 시작 때 Unity SearchDatabase 인덱싱 예외와 기존 숲 바위 convex hull 경고를 관찰했으며 게임 검사의 통과와 별개로 보존했다.

## 실패와 보완 근거

초기 생성기의 중앙 option footprint 겹침, 구간 재시도 후 pair 목록 잔존 및 B 뒤 회복 간격을 수정했다. 최초 증폭 audit의 직선 1:1 경로 가정과 단순 접촉 오차 문턱은 필터/증폭 상태에서 적절하지 않아, 실제 virtual error를 따라가는 지원 영역 내부의 작은 실제 단계와 production holding/release 상태로 교체했다. 좁은 더미의 실제 pull 경계 초과를 확인하고 고정 cap 교정·경로 재계산을 추가했다. 실패 로그는 `.local-work/mapping-*.log`, 최종은 `native-final.log`로 구분한다.

## 진행/미수행

- 일반 Unity Simulator export와 Xcode Debug/Release: 진행 예정. 완료로 간주하지 않는다.
- Simulator 화면/짧은 녹화: 아직 미수행.
- Vision Pro 설치·실제 손/양안/착용·체감·환자 검증: 미수행.
- 원격 push/PR/병합/새 이슈: 수행하지 않음.

## 로컬 재현

- `python3 Tests/check_generated_course.py`: C# 후보/고정 endpoint/support/선택 경로.
- `python3 Tests/check_generated_native.py`: C#↔Swift 실제 계산·교정·store 계약. Unity가 필요 없는 host 검사이나 설치된6000.3.27f1 managed libraries를 사용한다.
- Unity `GeneratedCourseChecks.Run`: 실제 Unity JSON/planner 검사.
- Unity `GeneratedCoursePlayChecks.Run`, `DYNO_PERSONALIZED=1 DYNO_PERSONALIZED_EXAMPLE=1`, 선택적으로 `DYNO_GENERATED_UPPER=1`, `DYNO_PERSONALIZED_ALT=1`, `DYNO_GENERATED_FIXTURE=narrow`: 실제 prefab/provider/motor/정상/Controller 흐름.
- `DYNO_GENERATED_FITTED=/absolute/path.json`: 최종 fitted 지형 계약 출력.

무거운 Unity/Xcode 실행은 C6 output의 `build.lock` 소유 후 한 번에 하나만 실행한다. 캐시는 원본을 수정하지 않고 APFS clone으로 독립 복사했다.
