# #18 생성 코스 검증 — 2026-11-05

## 2026-11-05 후속 — 긴 랜덤 코스·기본 마커 숨김

아래 이전 기록은 해당 소스/시점의 이력이다. 이번 변경은 새 게임에서 seed1/7/42/73/97 중 무작위 선택한 10.584m 긴 코스를 사용하고, 난이도/패턴 선택 UI와 기본 홀드 글자·방향선을 숨긴다. 다시하기는 같은 코스를 유지한다. 5.292m 짧은 코스와 마커·고정 seed는 코드 개발 설정으로 보존한다.

- 실제 Unity JSON/planner 검사 **195,755개 통과**. 세 유효 더미 × 양길이 × 여섯 seed 회귀와 긴 기본값/5개 선택 후보를 확인했다.
- `check_generated_native.py`의 실제 C#↔Swift 검사 **32,603 + 32,623개 통과**. 옛 짧은 난이도·고정 seed 저장값 무시 검사도 통과했다.
- 기본 설정 긴 코스와 코드로 켠 짧은 코스+마커를 각각 실제 Unity Play에서 완료했다. 완료 높이는 각각10.584m/5.292m다. unknown/outside palm 거절 → 모든 B → 양손 정상/안착 → 결과 → 다시하기 → 휴식/재개 → 타이틀 정리 → 새 게임을 검사했다. 재도전 전 다음 seed를 바꿔도 기존 최종 접점을 유지하고, 새 게임은 새 seed를 캡처하는 것을 확인했다.
- 기본 실행에서는 홀드 TextMesh/방향 LineRenderer가0개이고, 개발 설정을 켠 실행에서는 홀드 수/도전 pair 수만큼 다시 생성됨을 검사했다. 손 입력은 public 모의 입력이며 실제 손 검증과 구분한다. 짧은 검사 종료 로그의 `upper=True`는 플래그 초기화 뒤 출력한 표기 오류였고 실제5.292m 완료/길이 assertion은 통과했다. 종료 메시지를 초기화 전에 출력하도록 정정했다.
- 일반 non-Development Simulator export 및 후처리 반복 검사를 통과했다. Xcode27.1 / visionOS Simulator27.0 **Debug·Release BUILD SUCCEEDED**. 실제 export의 변경 Swift 원본과 소스가 동일함을 확인했다. 기존 최소OS/SDK 링크 및 script output 경고는 남아 있다.
- 일반 Debug 앱을 전용 visionOS Simulator에서 실행하고 시작 화면을 직접 확인했다. 난이도·패턴 선택이 없고 `게임 시작`, 더미 토글, 측정/잡기 방식 선택이 표시된다. 시작 화면 영상 `.local-work/pr-ready-20261105/title-ui.mp4`를 남겼다. Simulator에서 손 등반/완등을 수동 수행하지 않았다.
- 사용자가 별도로 제공한64초 Vision Pro 플레이 영상은 **이 변경 전 설치본**이다. 플레이/완등 화면과 남아 있는 디버그 글자·방향선을 확인했다. PR 첨부용 전체 영상은 H.264/AAC·960×540·약7MB이며 전체 디코딩 검사 통과, 원본은 보존했다. 영상은 새 랜덤/마커 숨김 변경의 실기기 검증 증거가 아니다. 이번 변경본의 기기 재설치는 수행하지 않았다.

로그·앱·영상은 `.local-work/pr-ready-20261105/`에 보존하고 Git에서는 제외한다. 후속 증거는 `Tests/GeneratedCourse/pr-ready-evidence.json`을 따른다. 알려진 Editor SearchDatabase 인덱싱 예외/기존 convex hull 경고는 게임 검사 통과와 구분한다.

## 2026-11-05 후속 — Vision Pro용 빌드·설치 완료

사용자 요청으로 최종 통합 소스 `ad7fe9a`(게임 코드 `dfe3402`, #107 산 포함)를 새 Device 출력으로 빌드했다. Unity 6000.3.27f1 / BuildOptions.None / DYNO_PERSONALIZED=1이며 자동 시작·모의 손 driver를 넣지 않았다. 생성 검사195,653개·타이틀/리소스/후처리 반복 검사 통과, Xcode27.1 xros27.0 **Debug·Release BUILD SUCCEEDED** 및 개발 서명/중첩 framework 검증을 완료했다. 첫 Release의 GenerateTAPI 파일 출력 오류는 같은 소스의 증분 재시도에서 해소됐으며 첫 실패 로그도 보존했다. 기존 최소OS2.0/SDK27.0 링크 경고는 남아 있다.

**DYNO Generated 18 / com.dyno.personalized18 / build20261105.1801**을 POS Vision Pro에 설치했다(devicectl exit0/success). 첫 후속 앱 조회는 연결 끊김4000으로 실패했으나 재조회에서 이름·번들·버전 일치를 확인했다. 기존 A-B18 앱을 업데이트했으며, **DYNO Hold Maker / com.dyno.holdmaker18 / build20261105.5의 버전과 설치 URL이 전후 동일**하다. Maker 삭제·재설치·저장 맵 수정은 하지 않았다.

빌드 중 Unity가 삭제한 기존 orphan M_Forest_8k.mat.meta와 알려진 ProjectSettings 참조 정리는 정확한 사전 바이트로 복원했다. Native/Assets/Packages의 사전 해시와 최종 소스 일치를 확인했다. 공간 확보는 재생성 가능한 이전 Xcode 중간 캐시에 한정했고 메이커/통합본의 보존 앱과 소스·맵·검증 로그/영상은 유지했다.

증거는 `.local-work/device-20261105/`의 export.log, Debug.log, Release-attempt1.log, Release.log, ready.json, source-hashes.json, install.json, target-apps-before.json, apps-after2.json이다. 서명된 설치 앱은 같은 폴더의 `Debug-DYNO-Generated.app`이다. 새 원격 push/PR/병합·앱 자동 실행·착용 화면/실제 손·완등/기기 성능 검증은 하지 않았다. 이전 Simulator/Editor 검증과 이번 Device 빌드·설치 확인을 구분한다.

## 완료한 자동 검증

- Unity 6000.3.27f1의 실제 JSON reader와 planner: 넓음/좁음/비대칭 × 하/상 × seeds 1/7/42/73/97/20261031, **195,653 assertions 통과**. 중앙 선택지·A→B 방향·회복1–2개·각 경로의 지원 표본·B 순서·정확한 일반 GoalHeight 및 자료 부족 거절.
- `Tests/check_generated_native.py`: 같은 C# planner를 실제 Unity managed Vector3/Mathf로 컴파일하고 Swift production amplifier를 dylib/C ABI로 직접 연결. seeds7/20261031, 세 유효 더미·양난이도·기본/대안·증폭 OFF/ON, 최신 revision/비합성 분리·frame 불일치 모델 거절·옛 chestDrop 무시를 확인했다. source hand 복제와 미측정 방향 확장은 없다. 좁은 입력은 한 번의 고정 pull-cap 교정으로 같은 좌표에서 경로를 다시 찾았다. 교정 뒤 접점 불변 검사 포함. 최종 검사는 **32,603 + 32,623 assertions**이며 수치·시간은 `.local-work/native-real-palm-final.log`를 따른다. SwiftCore-only dylib로 별도 컴파일해 SwiftUI 모듈의 내부 모델에 의존하지 않음도 확인했다.
- 기존 Swift 증폭 공식·경계/unknown·입력 연속성·해제·store/C ABI 회귀 통과. 기존 정상 가슴 기준 검사 **449개 통과**.
- Unity 실제 모델 fitting/접촉 및 public 모의 손 입력: 하 넓음(기본), 상 넓음(대안), 하 좁음(기본)에서 **실제 motor → 모든 B → 일반 GoalHeight → 양손 정상 턱 → 자동 안착 → 결과 → 다시하기 → 휴식/재개 → 타이틀 정리 acknowledgment 통과**. 높이/완료/성공 값을 직접 쓰지 않았다. 상도 기존180초 안에서 성공 결과에 도달했다. 각 홀드에서 검사용 pause/reacquisition을 수행한다. 하 좁음 전체 Play는 실제 palm guard 추가 전이며, 최종 guard가 포함된 전체 Play는 아래 하/상 넓음 검사다.
- 최종 `short-fitted.json`, `long-fitted.json`은 보이는 실제 모델의 8개 bounds corners·최종 접점·장착 plane·정상 edge/landing을 Unity에서 추출했다. host의 보수적 footprint와 구분한다.

이는 Editor/host 모의 검증이다. 화면을 본 검증·실제 손·실기기·임상 검증이 아니다. Editor 시작 때 Unity SearchDatabase 인덱싱 예외와 기존 숲 바위 convex hull 경고를 관찰했으며 게임 검사의 통과와 별개로 보존했다.

## 실패와 보완 근거

초기 생성기의 중앙 option footprint 겹침, 구간 재시도 후 pair 목록 잔존 및 B 뒤 회복 간격을 수정했다. 최초 증폭 audit의 직선 1:1 경로 가정과 단순 접촉 오차 문턱은 필터/증폭 상태에서 적절하지 않아, 실제 virtual error를 따라가는 지원 영역 내부의 작은 실제 단계와 production holding/release 상태로 교체했다. 좁은 더미의 실제 pull 경계 초과를 확인하고 고정 cap 교정·경로 재계산을 추가했다. 실패 로그는 `.local-work/mapping-*.log`, 최종은 `native-real-palm-final.log`로 구분한다.

## 최종 실제 palm 입력 검사

동일 XR Dynamic 표본의 Wrist–MiddleProximal 중점을 새 `measurementPalm/measurementPalmKnown`으로 전달한다. 실제 wrist/증폭 finger contact와 구분하며, 원점/yaw 변환은 기존 입력과 같다. unknown이나 지원 밖인 실제 palm을 유효한 가상 접점·다른 손으로 대체하지 않는다. 획득 전 unknown/outside palm은 새 그립을 차단하고, 획득 뒤에는 실제 palm 경로의 상한을 줄인다. 재잡기로 상한이 늘지 않는다. palm이 관측되지 않으면 입력 이력도 정상적인 추적 유실처럼 정리한다.

- 최종 하/상 실제 Unity Play 검사 모두 **unknown/outside real palm + valid virtual contact가 잡기/상승을 만들지 못함**을24프레임 검사했다.
- 이후 유효 palm을 명시한 같은 public 모의 입력으로 하5.292m·상10.584m, 모든 B, 양손 정상·안착, 결과·재시작·휴식·타이틀 acknowledgment까지 통과했다. `.local-work/final-real-palm-{play,long-play}.log`.
- host 검사는 virtual contact가 안에 있어도 실제 palm이 밖이면 cap=현재 높이로 정지하고, 이후 재잡기로 갱신되지 않음을 확인했다.
- 실제 입력의 cap 변경은 palm 좌표/known/합성 여부와 별도 이벤트로 기록한다. 생성 전 palm 목표와 finger 접점의 근사는 남아 있으며, 실제 손에서 B 도달과 편안함은 검증하지 않았다.

## 앱·화면 검사와 미수행

- 최종 코드 `dfe3402`로 일반(non-Development Build) Unity Simulator export 성공. 실제 JSON/planner195,653 검사 및 일반 타이틀의 scene/리소스/반복 후처리 검사 통과. Xcode27.1 / visionOS Simulator27.0 SDK의 전체 앱 Debug·Release 모두 **BUILD SUCCEEDED**. `.local-work/final-{debug,release}.log`. 기기 SDK export/서명 빌드는 수행하지 않았다.
- 전용 Simulator에서 일반 앱의 패턴1–5/난이도/더미 설정 화면을 직접 확인했다. 이전 동일 UI의 패턴2→4 클릭과 저장 seed73을 확인했다. 더미 전환·모든 버튼의 수동 동작을 완료했다고 주장하지 않는다. 화면용 사본은 별도 bundle이며 SwiftUI의 명시적 더미/자동 시작만 추가했다. C# 게임 C++469개 및 global metadata는 일반 최종 export와 동일하다. 손 모의 입력·높이·완료값 직접 대입은 화면용 사본에 없다. 시작/카운트다운/생성 홀드·지형·180초 HUD를 직접 확인하고 짧은 영상으로 남겼다. 영상은 외관 확인이며 실제 손 완등 영상이 아니다. C6 `output/dyno-integration-20261105/game-title.mp4`, `game-preview.mp4`, `title-ui.png`, `generated-scene.png`를 따른다.
- Vision Pro 설치·실제 손/양안/착용·체감·환자 검증: 미수행.
- 원격 push/PR/병합/새 이슈: 수행하지 않음.

최종 로그별 SHA-256과 검증 범위는 `Tests/GeneratedCourse/evidence.json`에 기록한다. 원본 로그/앱은 로컬 `.local-work`에만 보존한다.

## 로컬 재현

- `python3 Tests/check_generated_course.py`: C# 후보/고정 endpoint/support/선택 경로.
- `python3 Tests/check_generated_native.py`: C#↔Swift 실제 계산·교정·store 계약. Unity가 필요 없는 host 검사이나 설치된6000.3.27f1 managed libraries를 사용한다.
- Unity `GeneratedCourseChecks.Run`: 실제 Unity JSON/planner 검사.
- Unity `GeneratedCoursePlayChecks.Run`, `DYNO_PERSONALIZED=1 DYNO_PERSONALIZED_EXAMPLE=1`, 선택적으로 `DYNO_GENERATED_UPPER=1`, `DYNO_PERSONALIZED_ALT=1`, `DYNO_GENERATED_FIXTURE=narrow`: 실제 prefab/provider/motor/정상/Controller 흐름.
- `DYNO_GENERATED_FITTED=/absolute/path.json`: 최종 fitted 지형 계약 출력.

무거운 Unity/Xcode 실행은 C6 output의 `build.lock` 소유 후 한 번에 하나만 실행한다. 캐시는 원본을 수정하지 않고 APFS clone으로 독립 복사했다.
