# #18 개인화 실험 검증 — 2026-11-03

## 2026-11-05 카운트다운 중 기기 종료 조사·메시 정리 개선

- build20261105.19의 기기 종료 기록 두 건(05:33:41, 05:34:09)을 확보했다. 둘 다 `SIGKILL`, 주 스레드 `NaturalCliffMesh.RemoveSlivers → Build → ClimbBackdropView.BuildWhenReady` 계산 중이다. 정확한 시스템 종료 정책은 보고서 namespace 값만으로 확정하지 않는다. 이전에 의심한 타이틀의 1초 상태 표시 fallback과 구분한다.
- 점마다 전체 누적 점을 비교하던 이차 시간 용접 검색을 공간 셀과 인접27셀 검색으로 교체했다. 기존 거리 판정·가장 먼저 추가된 점 우선·장착 면 보호를 보존하고, 보호점으로 좌표를 교체할 때 셀 색인도 갱신한다.
- 일반11+개인화11의 지형22검사 통과, 최대5976삼각형. Unity export의 planner/motor16620검사와 일반 앱 통합 검사가 통과했다. 실제 기기 카운트다운 통과 여부는 설치 후 재현 확인 대상이다.
- xros Debug/Release 빌드·서명·EXP 아이콘 확인 후 Vision Pro에 **DYNO A-B 18 / 20261105.20 설치 완료**, 기기 앱 목록의 빌드 번호로 확인했다. 실제 착용 카운트다운 재검증은 아직 하지 않았다.
- 별도 더미 문제: 기기 명치42cm에서 오른손 UpForward 후보 부재를 재현했고40cm에서는54홀드 생성 성공. 이번 메시 성능 수정은 해당 후보 정책을 변경하지 않는다.
- 로컬 근거: `.local-work/device-reported-failure-20261105/`의 종료/설정 기록, `.local-work/countdown-fix-20261105/`의 geometry/export/build 기록. 녹화 및 원격 푸시 없음.

## 2026-11-05 선택 경로·측정 경계 끝점

- 파트4·9: 사용자 승인으로 명치를 최대 상한으로 유지하면서 측정 지원 경계 직전에 먼저 멈추는 고정 끝점을 추가했다. 일반 후보35–75%·깊이 선호·최근 같은 손 XZ 반복 억제, 부분 당김으로 다음 선택 지점 연결, 두 선택지와 긴 당김 우회 경로를 구현했다. 기존 전체 명치 경로 필터/고정8홀드 템플릿은 교체하고 중복된 구식 당김 검사 함수를 제거했다.
- 54홀드·12선택 지점·B4개·회복12개. 기본 경로42개와 대안 경로를 별도 저장하며 순서는 강제하지 않는다. B 필수·A 선택·부분 A 후 현재 B·권장 손 자유·회복 미리보기·증폭 정책·3분 타이머는 유지한다. 단일 환측 schema2를 양손으로 복제하지 않는다.
- host 검사 **16,286개 통과**, Unity 실제 JSON reader 검사 **16,620개 통과**: 같은 seed 재현/다른3seed, 양손의15cm 이상 깊이 변화·25cm 안쪽 선택지, 허용 당김 전 경로, 대안/생략 경로, 모든 B 경유, 기존 과당김·재잡기·pause·양손 지지·불연속 입력 회귀. host 기본 높이는7.458325m, 실제 Unity 기본 높이는7.487861m로 생성됐다. host와Unity의 후보 차이를 관찰했으며 원인별 분리 검증은 하지 않았다. 각각 다른 실행/JSON 경로의 결과로 구분하고, 각 환경 안에서 동일 입력·seed 재현을 확인했다.
- Unity Editor에서 최종 모델/접점/색상/회복 미리보기 및 **기본42홀드·대안38홀드 전체 모의 완등 통과**. 대안은 일반4단계를 추가 생략하고 모든 B를 실제로 잡는다. 네 A를 끝점1cm 전에 놓고 B를 획득하며 pause/reacquire·회복12개를 포함한다. Height/성공/완료 플래그를 직접 변경하지 않았다. 대안 첫 실행은 마지막1µm 수준에서 검사 입력이 최소 당김 속도보다 작아져 멈췄다. 고정 끝점에서는 정상 속도로 계속 당겨 motor가 제한하도록 검사 입력만 보완한 재실행이 통과했다. 게임 완료/속도 조건은 바꾸지 않았다.
- 늘어난 배치에서 지형6078삼각형으로 기존6000제한을 넘었고, seed7의 정상 외곽 옆면 누락·장착 면0.215mm 편차를 재현했다. 홀드 뒤 평면의 삼각형/사각형 조각은 불필요한 중심 fan을 제거하고, 역방향 중복 면 상쇄 전 홀수 외곽 접속에도 옆면을 생성하며, 미세 면 정리에서 장착 면 꼭짓점을 보존했다. **일반11+개인화11=22코스**의 폐쇄/퇴화/장착 법선/가림/깊이 검사 통과, 최대**5976삼각형**, 거절된 seed0개. 검사 허용오차·예산을 완화하지 않았으며 넓은 암반 외형 재설계와 구분한다.
- 사용자 요청에 따라 **녹화·Simulator 화면 작업은 하지 않았다**. 자동 검증은 모의 손 입력/합성 측정이며 실제 손·착용 재미/피로·증폭 ON 체감 검증을 대신하지 않는다. 기존 SearchDatabase 시작 인덱싱 예외와 숲 바위 convex hull 경고는 별도로 기록했다.
- 일반 Unity Device export(`BuildOptions.None`)·타이틀 통합 멱등 검사와 xros **Debug/Release 빌드 성공**. 최종 원본/출력 SwiftUI 일치, 게임 소스15개 해시 일치, 촬영 자동 입력 미포함, Debug 개발 서명 deep/strict 및 EXP 아이콘11 record를 확인했다. POS Vision Pro에 **DYNO A-B 18 / com.dyno.personalized18 / build20261105.19**를 무선 설치했고 기기 앱 목록의 이름·빌드 번호로 재확인했다. 실제 손/착용 체감 검증은 하지 않았다. Unity가 자동 삭제/변경한 orphan meta·누락 VolumeProfile 참조는 근거를 보존하고 복원했으며, 기존 미추적 개인 meta는 유지했다.
- 근거: `.local-work/choice-course-20261105/`의 host.log, primary-play.log, alternate-play.log, alternate-play-stalled.log, geometry.log 및 실패 원본, export/Debug/Release 로그, built-source-hashes.json, ready.json, icon-check.json, install.json, apps-after.json. 서명·산출물은 로컬 전용이며 원격 푸시/PR 작업은 하지 않는다.



## 2026-11-05 최신 develop 통합·기기 빌드·설치

- 사용자 요청으로 최신 `origin/develop`의 `e3a6abb`를 `feat/#18-directional-challenges`에 로컬 병합했다(`47ce06a`). 기존 공통 명치 끝점/자유로운 현재 B 획득 `8b9c283`을 유지한다. 원격 develop SHA를 재확인했으며 푸시/원격 PR 병합은 하지 않았다.
- 유일한 충돌인 `PlaceholderCourseView`는 개인화 `ChallengePresentation` 연결과 develop의 forest additive scene 로딩/검사를 함께 유지하고 구식 MountainBackdrop prefab 경로를 제거했다. 최신 숲·미니맵·카운트다운 둘러보기·정리 변경을 포함한다.
- 병합 후 Unity 실제 JSON/planner/motor **1826개 및 34홀드 전체 모의 등반 통과**. 네 A를 끝점1cm 전에 놓고 네 B를 획득하며12회복·pause/reacquire를 확인했다. 기존 Swift 증폭 검사 및 launcher cleanup8개도 통과했다. SearchDatabase 인덱싱 예외와 숲 바위 convex hull 경고는 로그에 별도 보존했다.
- 일반 Unity Device export(`BuildOptions.None`)와 타이틀 통합 검사, Xcode xros **Debug/Release 빌드 성공**. 새 숲 terrain shader 최초 컴파일로 출력 시간이 길어졌다. Debug 개발 서명 deep/strict·EXP 아이콘11개 record·빌드 소스17개 해시 및 원본/출력 SwiftUI 일치를 확인했다. 자동 시작/촬영 입력은 포함하지 않는다.
- 설치 대상은 **DYNO A-B 18 / com.dyno.personalized18 / build20261105.18**. 설치 시 Vision Pro가 unavailable로 바뀌어 CoreDevice4016으로 실패했다. 사용자 연결 복구 후 재시도하여 **설치 성공**했고 기기 앱 목록에서 이름·식별자·빌드 번호를 확인했다. 이전 설치본20261104.19를 갱신했다.
- 사용자 요청대로 Simulator 실행/녹화는 하지 않았다. 실제 착용/손 동작도 미검증이다. Unity가 자동 변경한 upstream orphan meta 및 누락 VolumeProfile 참조의 로컬 변경은 근거를 보존하고 복원했다. 기존 미추적 개인 meta는 유지했다.
- 근거: `.local-work/develop-integration-20261105/`의 check-play/play/amplification/cleanup/export/Debug/Release 로그, integration.json, built-source-hashes.json, ready.json, icon-check.json, install-attempt1.json 및 install-retry.log. 설치 상태는 ready.json과 기기 앱 목록 확인 결과를 따른다.


## 2026-11-04 공통 명치 끝점·자유로운 현재 B 획득

- 일반/준비/A/B/회복 전부 대표 전면 접점의 명치 높이를 고정 끝점으로 사용한다. 현재 B는 A 미사용/부분 당김·손 선택과 무관하게 실제 새 그립으로 통과한다. 이후 구간은 선행 B 전에는 잡을 수 없고 회복 미리보기는 유지한다. AReady/APullProgress/AStart·A 전용 상승 예약/Owner·조기 B 거절·AFTER A·ExitPull/고정 회복12cm 로직과 이에 의존한 검사를 제거했다.
- host 배치/motor **1826개 통과**: 동일 seed·별도3seed, 양손×위/위앞4세트·34홀드, 전체 명치 당김/방향/연결·조기 B 이후 명치 경로, A 없이/부분 당김 B 인정, 후속 구간 잠금, 과당김·재잡기·pause·입력 불연속·양손 지지 전환 무보상 및 일반 코스 정책 유지. 기본 seed20261031·명치−0.4m 목표높이 **5.936863m**. 합성 자료의 지원 경로 검사이며 임상 범위/편안함을 뜻하지 않는다.
- Unity 실제 JSON reader·모델 접점/색상/refresh·미리보기·34홀드 실제 motor 모의 완등 **통과(exit0)**. 네 A를 각 끝점1cm 전에 놓고 다음 B를 실제로 잡아 통과함을 검사했다. 네 B·12회복·매 홀드 pause/regrab을 포함하며 Height/성공/완료 값을 직접 덮어쓰지 않았다. 초기 실행의 구식 ‘A/B 강조색이 달라야 함’ 검사는 최신 동일 보라색 요구와 맞지 않아 제거한 뒤 통과했다. Unity SearchDatabase 시작 인덱싱 예외는 별도로 로그에 보존한다.
- 새 근접 배치에서 기존 지형 클리핑 이음의 수치 틈을 재현했다. XY 용접50µm와 T-junction 결합 변위100µm 허용으로 보완한 뒤 일반11+개인화11 **22코스 검사 통과**, 최대3554삼각형. 실패 메시/로그도 보존한다. 산 외형 재설계가 아니다.
- 기존 Swift 증폭 공식/경계/지원 근거/연속성/해제/workspace·C ABI 검사 **통과**, 기존 양손 정상/가슴 기준 **449개 통과**. 증폭 ON 실손 난도나 기기 손 추적을 자동 검사로 대체하지 않는다.
- 사용자 최신 요청에 따라 Simulator 앱 빌드·화면 검사·녹화를 생략했다. Unity Device/BuildOptions.None export와1826검사·타이틀 통합 멱등 검사, Xcode xros **Debug/Release 모두 성공**. Debug 개발 서명 deep/strict 및 EXP11개 compiled icon record를 확인하고 POS Vision Pro에 **DYNO A-B 18 / com.dyno.personalized18 / build20261104.19** 설치를 완료했다. 기기 앱 목록에서도 이름/버전을 재확인했다. 실제 착용 화면·손 추적·체감 검증은 사용자 확인 대기다. 이번 녹화는 없으며 이전 영상은 변경 전 코드다. 관련 근거 폴더 `.local-work/chest-endpoint-20261104/`의 host/play/geometry/amplification/summit/export/Debug/Release 로그, install.json, apps-after.json, ready.json, icon-check.json 및 built-source-hashes.json. 빌드 소스17개 해시 일치·원본/생성 SwiftUI 일치·촬영 입력 미포함을 확인했다. 이전 녹화/실패 자료는 근거로 보존하며 제품에 삽입하지 않았다. 다른 대화 코드 병합·원격 푸시 없음.


## 2026-11-04 EXP 아이콘·Vision Pro 설치

- A 필수 당김/회복 미리보기 `e3e9510`의 게임 코드를 유지하고, `DYNO_PERSONALIZED=1` export에 기존 DYNO EXP 3-layer 카탈로그를 연결했다. 앱 이름 **DYNO A-B 18**, 식별자 `com.dyno.personalized18`, 빌드 `20261104.18`이다. 일반 export는 기존 DYNO 아이콘을 사용한다. 개인화 실험 플래그와 Unity Development Build 옵션은 별개다.
- Unity Device/BuildOptions.None 새 출력 성공. 실제 Unity JSON 경로의 배치/순서 검사 **1211개** 및 타이틀 통합 멱등 검사 통과. 촬영용 자동 시작/모의 손 어댑터는 포함하지 않으며 출력 SwiftUI와 제품 원본이 일치한다. 게임/후처리19개 파일의 빌드 전후 해시가 동일하다.
- Xcode xros **Debug·Release 빌드 모두 성공**, 설치용 Debug 개발 서명 deep/strict 검증 성공. 최종 Assets.car에서 EXP 아이콘11 record와3개 레이어 이름을 확인했다.
- 연결된 POS Vision Pro(visionOS27.2)에 유선으로 설치 성공(exit0), 기기의 앱 목록에서 이름·식별자·빌드 번호가 일치함을 재확인했다. 기존 일반 DYNO/XZ 앱과 별도 설치다. 설치한 것은 Debug 앱이며 실제 착용 화면·손 추적·등반 체감/증폭 ON은 이번에 검증하지 않았다.
- 동일 예제 코스는 시작 화면의 **더미 데이터로 테스트**를 켜서 사용한다. 증폭은 기존 기본 ON이며 이전 Simulator 영상과1:1 비교하려면 일시정지에서 OFF로 전환한다. 현재 환측 전용 측정만으로 양손 코스 조건을 충족한 것으로 처리하지 않는다.
- 근거는 `.local-work/ab-device-20261104/`의 export/Debug/Release 로그, source-hashes.json, icon-check.json, install.json, apps-after.json, ready.json이다. 서명 자료와 설치 산출물은 로컬에만 보관한다. 다른 대화 변경 병합·원격 푸시 없음.

## 2026-11-04 A 필수 당김·단계 강조·회복 미리보기 (Simulator 검증 완료)

- 사용자 승인으로 B 선획득 통과를 변경했다. 일반/준비/B 홀드의 당김은 A 시작 높이에서 멈추며 A의 실제 유효 상승만 전용 구간에 누적한다. A 끝점 이후 새로운 B 그립이 있어야 통과한다. 손의 좌우는 강제하지 않는다. 일시정지·재잡기는 진행량을 보존하고 무효/불연속 입력은 진행량을 주지 않는다.
- 현재 A에 `1 · A`/당김 진행량, 대기 B에 `2 · B`/`AFTER A`, A 완료 후 B에 강조/방향선을 표시한다. 준비 일반 홀드의 READY 강조를 없앴다. A/B는 같은 보라색 계열에서 단계별 채도를 달리한다.
- 회복12개는 처음부터 낮은 대비로 표시하되 잡기는 차단한다. B 후 해당3개가 약0.65초 동안 원래 색으로 전환한다. 투명도 조절이 아닌 색상 보간으로 장면 reveal 효과를 보존한다. 배치 개수·좌표·지형은 이전 버전과 같다.
- host planner/motor 검사 **1211개 통과**. 일반 홀드 우회 차단, 부분 A 당김, 다른 홀드 무기여, 불연속 입력 무보상, pause/regrab 보존, 선행 B 불인정, 계속 잡은 B의 자동 통과 방지와 새 그립 인정 포함. 높은 준비/B 홀드를 다른 손으로 유지한 상태에서도 낮은 A의 당김이 우선됨을 실제 motor 입력으로 검사했다. host 검사는 Newtonsoft로 동일 fixture를 읽으며 Unity JSON 경로는 export 때 별도로 실행한다.
- Unity Play 재검사 통과: 실제 모델/회복 미리보기 geometry·잠금 접촉·단계 색상·4개 A 끝점·4B·12회복·전체 motor 완등. 첫 시도는 모의 입력 불연속 후 검사 도구가 재잡지 않아 중단했다. 검사 도구에 pause/reacquire를 추가하고 A 끝점 판정 허용 오차를 좁힌 재시험은 exit0. Unity SearchDatabase의 시작 인덱싱 예외는 게임 판정과 별도이며 로그에 보존했다.
- 촬영 앱이 코스 계산 중 두 번 SIGKILL로 종료됐다(원본 runtime/ips/실패 영상 보존). 두 종료 스택은 경계 질의의 변 인덱스 문자열 생성/할당을 포함한다. 정확한 OS 종료 정책은 단정하지 않는다. 코스 입력별 변 연결 정보를 한 번 준비해 재사용하고 문자열 키를 숫자 쌍으로 바꿨다. 반경·경계·지원 근거 계산식은 그대로다. 이전 HEAD 계산과 **13,715개 정확 일치 검사**(양손/수축 유무/방향/반경/근거 ID 및34홀드 배치) 통과. 동일 host 비교는 기존17,619ms→준비 질의1,452ms였으며 실기기 성능 측정은 아니다. Swift/C#40개 fixture 질의와 준비/일반 질의 일치도 통과했다.
- 최적화 반영 일반 Unity export·Xcode Simulator Debug/Release 및 별도 촬영 앱 export/Debug 모두 성공 (`sequence-recording-20261104/orchestration.log`: `ALL_BUILDS_SUCCEEDED`). 최종 소스9개 해시가 빌드 전후 동일하고 일반 export의 SwiftUI가 원본과 일치한다.
- 촬영 앱을 새로 설치한 최적화 후 첫 실행에서 정상 게임 진입·4개 A 끝점·4B·12회복을 완료했다. 일반 홀드 추가 당김은 높이0.480000m에서 정지하고 AReady=false였다. 다른 손으로 준비 홀드3을 계속 잡은 상태에서 A2의 유효 당김15.324cm가 반영됐다. 네 A 상한은0.633242/1.997312/3.262008/4.618291m이며 초과 당김에도 동일했다. B는 모두 AReady=true·권장 손/방향 일치·유효 준비 출발점으로 기록됐다. 실제 B 상승은32.165/26.082/38.217/26.067cm, 회복 손 이동12.99–22.25cm다. `verify_recording.py`의 획득·순서·상한·양손 지원 검사 통과 (`verified-recording.json`).
- 실제 Simulator 스크린샷과 영상의 A 진행/B 강조/획득/회복 주요 프레임을 직접 확인했다. B 획득 전부터 회복 모델이 있으며 획득 뒤 약0.6초에 걸쳐 회색→원래 색으로 변한다. 일부 홀드 라벨과 이웃 홀드·미니맵/타이머가 겹치는 기존 가독성 한계는 남는다.
- 영상은 `.local-work/personalized-ab-sequence-20261104.mp4`, **76.933초 / 1600×1030 / 30fps / 2308프레임 / 45,690,090바이트**다. 전체 디코딩 exit0와 최종 자막/주요 프레임 확인을 마쳤다. 원본134.64초에서 일반 당김·A 우회 차단·네 A/B/회복 세트를1배속으로 발췌했다. 더미 측정·공개 SetSimulatedHands 모의 손·증폭 OFF/1:1을 영상에 표시했다. 시작 일반 홀드0과 세트 연결 홀드24의 모의 입력 불연속/재획득2회는 원본 로그에 보존했고 편집본에서 해당 대기 구간을 생략했다. 높이·성공·완료 플래그를 직접 변경하지 않았다. 촬영 시점만65cm 뒤로 이동했으며 정상 완등 영상·실제 손/착용·증폭 ON 난도 검증은 아니다.
- 임시 촬영 입력은 제품 Assets에서 제거했고 촬영 앱도 제거했다. 최적화 반영 최종 일반 Debug 앱을 전용 `DYNO Personalized 18`에 설치·재실행해 타이틀을 직접 확인했다 (`ordinary-restored.png`). 근거 폴더는 `.local-work/sequence-recording-20261104/`다. 다른 대화의 변경 병합·원격 푸시는 하지 않았다.


기준: develop `e5cfec4`, 로컬 `feat/#18-personalized-course`. 원격 푸시·PR 없음.

## 상승 도전 + 회복 홀드 (2026-11-04 최신)

- 사용자 후속 요구로 순수 앞(Z+) 도전을 제거했다. 양손 × 위/위앞의4세트,34홀드다. 준비 끝점 대비 B의 Y 차이18cm 이상, 지원되는 B 당김24–48cm, 각 B 뒤 회복3개를 생성한다. 회복의 계획 손별 직전 끝점→다음 접점26cm 이내와12cm 당김/연결 경로를 검사한다. 수치는 실험값이며 임상 ROM·피로·편안함을 검증한 값이 아니다.
- B를 잡기 전 회복 홀드를 숨기고 잡기도 차단한다. B 획득 시 해당3개만 활성화된다. `EASY · L/R`, B의 `PULL` 진행량을 표시한다. B 조기/어느 손 인정은 유지하고 긴 당김을 강제하거나 높이를 자동 보상하지 않는다.
- planner1197개 검사 통과, 기본 seed20261031 목표높이5.478291m. 실제 모델의 접점/색상/잠금·4B·12회복·pause/regrab·전체 motor 모의 완등 Editor 검사 통과 (`play.log`). 최초 컴파일 실패는 Array.Contains 호출을 Array.IndexOf로 고친 뒤 재실행했다.
- 새 근접 배치에서 지형 seed2 검사 실패를 재현했다. 내부 수치 클리핑 경계에 불필요한 측면이 붙는 원인을 확인하고, 실제 외곽에만 측면을 생성하도록 수정했다. 수정 후 일반11+개인화11=22코스와 기존 낮은 relief 검사 통과, 최대3698삼각형 (`geometry-fixed.log`). 실패 로그/메시는 보존했다.
- 일반 Unity export의1197검사 및 Xcode Simulator Debug/Release 성공. 같은 게임 코드에 별도 입력 어댑터만 붙인 촬영 앱 export/Debug도 성공 (`build-orchestration.log`: ALL_BUILDS_SUCCEEDED). 일반 앱은 전용 `DYNO Personalized 18`에 설치·실행하고 타이틀을 직접 확인했다.
- 첫 촬영 실행은 게임 준비 중 texture upload를 기다리는 스택에서 SIGKILL로 종료됐다. 종료 원인은 확정하지 않았으며 `attempt1-exit/`에 영상/로그/진단을 보존했다. 코드 변경 없이 재실행한 두 번째 촬영은4B·12회복을 모두 통과했다.
- seed20261031, 더미 측정·공개 SetSimulatedHands 모의 손·증폭 OFF/1:1이다. 네 A의 추가 당김 뒤 높이가 cap과 일치했다. 네 B 획득은 권장 손·방향 일치·유효 준비 출발점으로 기록됐고 실제 B 당김 상승은31.991/26.033/38.005/26.089cm다. 회복12개는 B 획득 후에만 잡혔고 실제 모의 손 이동12.86–22.26cm였다. 계획 지원 영역/거리와 별개로 실제 손·편안함·최대 ROM·증폭 ON 난도는 미검증이다.
- `personalized-ab-recovery-20261104.mp4`: **76.1초 / 1600×1030 / 30fps / 2283프레임 / 44,768,880바이트**. 원본127.843초에서 일반 당김과4개 READY/A 상한/B 획득/긴 당김/회복3개를1배속으로 발췌했다. 연결 일반 홀드24에서 한 번 발생한 입력 불연속/재잡기는 원본 로그에 남고 편집본의 세트 사이 생략 구간에 있다. 높이/성공/완료 플래그 직접 변경은 없다. 정상 완등 영상은 아니다.
- 실제 Simulator 화면 및 네 상한/B 당김 끝점/회복 끝점12개 주요 프레임, 최종 자막 프레임을 직접 확인했고 전체 MP4 디코딩 exit0. 촬영 시점만65cm 뒤로 이동했다. 일부 EASY/OK 라벨과 미니맵/타이머의 화면상 겹침은 남아 있다.
- 촬영 입력을 제품 Assets에서 제거하고 빌드 설정 원복·일반 생성 SwiftUI와 원본 일치를 확인했다. 촬영 앱을 제거한 뒤 최종 일반 Debug 앱을 다시 실행했다. 일반 export/build 경로는 앞선 방향 실험과 동일하다. 다른 대화 변경 병합·원격 푸시 없음. 산출물/근거 폴더 `.local-work/recovery-recording-20261104/`, 원본·편집 스크립트·검증 JSON·해시 포함.

## 방향별 6세트 실험 (2026-11-04 후속)

- 사용자 선택: 양손 × 위(Y+)·위앞(Y+Z+)·앞(Z+)을 한 코스에서 각각 한 번 비교한다. `feat/#18-directional-challenges`는 통합 기준 `3223271`에서 분리했으며, PR #71/#74/#76 이후 다른 대화의 변경을 병합하거나 원격에 푸시하지 않았다.
- 일반/A 반경 후보는55%, B는92%. B 손의 READY 준비 홀드와 실제 준비 끝점→B 방향·추가 거리·연결 경로를 함께 생성한다. 실제 홀드 피팅 후 접촉면 여유도 검사한다. B 필수·반대 손 권장·조기/어느 손 B 인정·A 전역 상한은 유지한다. 방향은 권장/기록 속성이며 통과 강제 조건이 아니다.
- 실제 planner 호스트 검사784개 통과(동일 seed·6조합 균형·다른3개 seed·지원 경로·겹침·기존 gate·0변위 방향 불일치 포함). Unity `PersonalizedPlayChecks`의 실제 모델 접촉면·색상/refresh·6B·pause/regrab·모의 전체 완등 통과. `NaturalCliffChecks` 일반11+개인화11=22코스 통과, 최대3,162삼각형. 호스트/Editor 검사는 실제 손 검증이 아니다.
- 일반 앱 Unity export와 Xcode Simulator Debug/Release 통과. 촬영 중 후속 검토에서 0변위가 방향 일치로 기록되지 않도록 보완했고, 호스트 검사를784개로 늘렸다. 이 보완을 포함한 최종 일반 앱 재빌드 결과는 아래 최종 산출물 절에 기록한다. 녹화된 여섯 B는 모두23.1–33.1cm의 0이 아닌 실제 모의 손목 변위여서 보완 전후 판정이 같다. 배치·접촉·상승·표시는 같은 구현이다.
- 새 Simulator 녹화는 seed20261031, 더미 측정, 공개 `SetSimulatedHands`의 모의 손목/접점, 증폭 OFF/1:1이다. 실제 잡기·motor·B gate를 사용하고 높이/성공/완료 플래그를 직접 설정하지 않았다. A 상한6개 모두 추가 당김 중 cap과 동일, B6개 모두 권장 손·계획 방향 일치·유효 준비 출발점으로 기록됐다. 실제 표면까지의 추가 거리16.4–26.9cm는 이 더미/seed의 계산값이며 일반인 ROM이나 환자의 체감 난도가 아니다.
- 로그상 A13/A28에서 표본 불연속으로 실제 그립이 해제됐다. 촬영 입력이14cm 물러난 뒤 재접근해 실제 재잡기로 이어갔으며 게임 판정을 완화하지 않았다. 최종 영상은 이 재잡기 구간을 포함한다. 초기 preflight의 재획득 정지와 첫 촬영의 위쪽 B 화면 잘림을 확인해 입력 재접근과 촬영 시점만 조정했다.
- 화면 확인: 여섯 A 끝점/B 표면·안내선·B 강조/초록 OK 확인. 고정 촬영 시점을 뒤로55cm, 아래로5도 조정했다. 일부 위쪽 B 글자 잘림과 오른쪽 타이머/미니맵 겹침은 남는다. 전후(Z) 깊이는 단안 영상에서 체감이 약하며 실제 양안/실손/착용 난도는 미검증이다. 영상은 마지막 B 획득까지이며 정상 완등 영상은 아니다.
- 촬영 산출물·원본·입력/편집 스크립트·plan/events·주요 프레임은 `.local-work/directional-recording-20261104/`에 보관한다. 촬영용 C# 입력은 제품 Assets에서 제거했고 자동 UI 명령은 별도 촬영 export/bundle에만 적용했다. 다른 Simulator/앱은 종료하거나 초기화하지 않았다.

### 최종 산출물

- 영상 `.local-work/personalized-ab-directions-20261104.mp4`: **74.933초 / 1600×1030 / 30fps / 2,248프레임 / 약50MB**. 일반 당김+6세트의1배속 발췌이며 준비·A 당김/상한·B 획득을 유지했다. 전체 디코딩 exit0, 일반 구간 및6개 OK 최종 프레임/한글 조건 자막 직접 확인. 원본은129.563초이며 촬영 완료 뒤 대기/시작 화면을 편집했다.
- 0변위 방향 판정 보완을 포함한 최종 Unity 일반 export·784검사, Xcode Simulator **Debug/Release 모두 성공**. 로그 `ordinary-final-export.log`, `ordinary-final-debug.log`, `ordinary-final-release.log`.
- 일반 프로젝트 `.local-work/directional-ordinary-export-20261104/Unity-VisionOS.xcodeproj`, 앱 `.local-work/directional-ordinary-build-20261104/Build/Products/{Debug,Release}-xrsimulator/DYNOtest.app`.
- 촬영 앱 `com.dyno.personalized18.directionalrecording`을 제거하고, 전용 `DYNO Personalized 18`에 최종 일반 Debug 앱 `com.dyno.personalized18`을 설치·실행했다. 더미 선택 인자만 사용하고 자동 게임 진입/모의 손은 남기지 않았다. 일반 생성 SwiftUI는 제품 원본과 동일하며 제품 Assets에 촬영 드라이버가 없다. 소스·영상 해시를 `final-hashes.json`에 보관한다. 실기기 설치·원격 발행 없음.

## PR 통합판 A/B 등반 촬영 (2026-11-04 후속)

- 선행 두 대화가 작업 완료 상태임을 확인한 뒤, 통합 코드 `ab6590e` / 문서 HEAD `d56d27f`를 별도 촬영 export로 다시 빌드했다. 이후 다른 대화의 PR #83/#84 변경은 병합하지 않았다. Unity 배치154개 검사·Simulator export·촬영 앱 Xcode Debug 빌드 성공.
- 영상: `.local-work/personalized-ab-integrated-20261104.mp4`, **55초 / 1600×1030 / 30fps / 1,650프레임**. 실제 Simulator의 일반 홀드 당김 → 오른손 A/왼손 B → 일반 홀드 → 왼손 A/오른손 B 흐름을 담았다. 두 B의 강조와 초록색 OK를 주요 프레임에서 직접 확인했고 전체 영상 디코딩 검사를 통과했다. 시작 화면 영상이나 PR 통합 전 영상의 재사용이 아니다.
- 더미 측정(seed20261031)·공개 `SetSimulatedHands` 모의 접점을 사용하며 증폭 OFF/1:1이다. 조건과 파란 접점=왼손·주황 접점=오른손을 영상에 표시했다. 실제 손 추적·실기기 착용·최대 가동범위 검증이나 전체 코스 완등 영상은 아니다.
- 실제 잡기·motor·게이트 판정을 사용했다. 추가 당김 입력 이후에도 첫 A의 높이는 `0.6466846m`, 둘째 A는 `1.3793126m`로 각 cap과 일치했다. 획득 JSON은 B5/왼손, B11/오른손 모두 `syntheticInput=true`, `amplificationRequested=false`, `amplificationEffective=false`, gain1이며 실제/가상 접점이 일치한다. 높이·성공 플래그를 직접 설정하지 않았다.
- **시야 제한:** A 당김 시작은 보이나 끝점에서는 A 표면이 화면 아래로 벗어난다. 카메라 조절을 시도했으나 해결하지 못했다. 상한 구간은 정지한 벽/B 강조와 로그를 대조했으며 A 끝점 자체의 화면 내 위치 검증을 완료한 것으로 보지 않는다. 영상 자막에도 표시했다.
- 촬영용 입력은 제품 Assets에서 제거했고 생성 자동 UI 명령은 전용 export에만 남겼다. 제품 소스와 일반 export에 촬영 훅이 없고 코드/입력 해시가 촬영 당시와 일치함을 확인했다. 전용 촬영 앱을 제거하고 일반 `com.dyno.personalized18` 앱을 재실행했다. 산출물·로그·입력 원본은 `.local-work/integrated-recording-20261104/`에 보관한다. 원격 푸시·병합 없음.

## PR #71·#74·#76 로컬 통합 (2026-11-04)

- 사용자 지정 세 PR을 `feat/#18-pr-integration`에 병합했다. #71 `d2166d9`(사운드), #74 `25e3b25`(환측 전용 측정), #76 `21b3c70`(절벽·지면). 최종 빌드 전에 GitHub head가 동일한 것을 재확인했다. 원격 PR 병합/푸시는 하지 않았다.
- 사운드 재개·결과 재생과 기존 증폭 전환·합성 표시를 함께 보존했다. 새 측정 v2는 건측 자료가 없으므로 양손 실험을 거절하고 더미 테스트 안내를 표시한다. 반대 손 자료를 복제하거나 이전 revision으로 대체하지 않는다.
- 기존 합성 예제의 빈 `completionReasons`가 #74 Reader에서 거절됐다. 세 합성 경로의 표본 수·거리·모의 완료 메타데이터를 보충했다. 지원 영역·원래 좌표·65%/92% 비율은 변경하지 않았다.
- `NaturalCliffMesh`가 공통 layout을 받도록 연결했다. 개인화의 단일 장착 면을 13×10cm로 맞추고, 정면 장착 영역이 겹치는 후보도 배제한다. 근접 면 용접으로 생긴 정반대 방향 중복 삼각형 쌍은 제거한다.
- `NaturalCliffChecks`: 일반 11개 + 생성 가능한 개인화 10개, 총21개 코스의 폐쇄 메시·퇴화/비다양체 면·장착 면/법선·가림·깊이 검사 통과(최대2,356 삼각형). 개인화 1개 seed는 연결 후보 부족으로 정상 거절했다. 원래 일반 코스11개·낮은 relief 검사도 유지했다.
- `PersonalizedCourseChecks`:154개 통과. `PersonalizedPlayChecks`: 실제 모델 접점·A/B 색상·refresh 유지·두 B 획득·일시정지/재획득·전체 모의 등반 통과. 기존 SearchDatabase 예외는 별도이며 이 검사는 최종 통과했다.
- Swift 최신 workspace 선택/동일 frame 증폭 연결 검사 및 `check_reach_amplification.py` 통과.
- 최종 Unity 일반 Simulator export 성공, Xcode Debug/Release 빌드 모두 성공(서명 비활성). Release 앱은 `.local-work/integration-release-build/Build/Products/Release-xrsimulator/DYNOtest.app`이며 이번 화면 검증/실행 유지 대상은 Debug다. 프로젝트: `.local-work/integration-export/Unity-VisionOS.xcodeproj`. 설치 앱: `.local-work/integration-build/Build/Products/Debug-xrsimulator/DYNOtest.app` (`com.dyno.personalized18`). 생성 SwiftUI와 원본 일치, 촬영용 자동 명령 미포함을 확인했다.
- Xcode 27의 Device Hub에서 전용 `DYNO Personalized 18` Simulator를 별도 창으로 열고 일반 앱을 설치·실행했다. 자동 마우스/키 입력은 visionOS 내부 버튼에 전달되지 않았다. 앱 실행 인자 `-DYNO.Personalized.syntheticExample YES`로 더미 선택 상태를 켜고 타이틀 표시를 직접 확인했다. 게임 진입/새 절벽의 Simulator 수동 검증은 완료하지 못했으며, 위 Editor 모의 플레이 검사와 구분한다.
- 시작 화면 녹화: `.local-work/personalized-pr-integration-20261104.mp4`,18.43초/1600×900/30fps. 전체 디코딩과12초 프레임 확인 완료. 스크린샷 `.local-work/integration-simulator.png`. 이 영상은 시작 화면 확인용이며 A/B 플레이 영상이 아니다. 이전30초 A/B 영상은 PR 통합 전 버전이다. 앱과 Simulator를 실행 상태로 유지했다.

## Simulator 녹화 (2026-11-04)

- 사용자 요청으로 색상 반영 버전 `13e52b3`을 별도 촬영 앱 `com.dyno.personalized18.recording`으로 빌드하고 전용 Simulator에서 녹화했다. 일반 Unity Simulator export·배치153개 검사·Xcode Debug 빌드 성공.
- 영상: `.local-work/personalized-ab-demo-20261104.mp4`, **30초 / 1600×1000 / 30fps**. 일반 홀드 → 보라색 A 당김 → B 강조 → 왼손 B 획득/OK → 일시정지를 확인했다. 전체 디코딩 검사와 주요 프레임/자막 확인을 마쳤다.
- 실제 Simulator 화면이며, 더미 데이터와 `SetSimulatedHands`의 모의 손목/접점 입력을 사용한다. 증폭은 꺼진1:1이다. 실제 손·시선·핀치·착용 난도 검증이나 전체 두 세트 완등 영상은 아니다. 안내를 영상에 표시했다.
- A 정지 높이와 cap 모두 `0.6466846m`, B 획득 기록은 `hold=5 / hand=left / syntheticInput=true / amplificationRequested=false`였다. 높이/완료 플래그를 직접 쓰거나 제품의 잡기·이동·게이트 판정을 완화하지 않았다.
- 첫 촬영은 모의 입력이 그립 해제 뒤 재획득하지 못해 중단됐다. 촬영용 입력에 재획득/진단을 추가해 재촬영했다. 임시 C# 입력과 생성 Export의 입력 함수/SwiftUI 자동 명령에만 적용했으며 제품 원본에서 촬영 코드를 제거한 뒤 clean 상태를 확인했다. 촬영용 앱은 제거했고 전용 Simulator를 종료했다. 기존 기기용/일반 Simulator 산출물을 교체하지 않았다.

## 후속: 더미 기기 선택·도전 색상 (2026-11-03)

- 사용자 정정에 따라 **A/B 둘 다 일반 홀드와 다른 보라색**으로 표시한다. A와 B끼리 다른 색으로 나누지 않는다. 도전 표면은 기존 피드백 소유 컴포넌트의 인스턴스 색으로 적용해 모델 교체·초크·잡기 밝기를 유지한다. 일반 홀드의 공용 재질/프리팹은 바꾸지 않았다. A/B·L/R 글자는 초기 버전보다 키웠다.
- 실험 앱에서 기기/Simulator 공통으로 **더미 데이터로 테스트**를 직접 선택할 수 있다. 첫 설치의 초기값은 꺼짐이며 실측 부재 시 자동으로 켜지지 않는다. 더미의 형상은 기존 타원 궤적 그대로이며 일반인 평균 ROM 데이터가 아니다. 타이틀·일시정지·결과/기록에서 합성임을 구분한다.
- Unity `PersonalizedPlayChecks.Run` 통과: 실제 모델 교체/맞춤 뒤 일반 홀드와 도전 색 분리, A/B 동일 색, 잡기 밝기 반응, 모델 refresh 후 색 유지, 두 B 획득·모의 전체 등반. `.local-work/challenge-colors-preview.png`를 직접 확인했다. 이는 Unity Editor의 전체 코스 렌더이며 실제 HMD 시야나 새 Simulator 녹화가 아니다.
- 최신 Swift workspace 검사와 배치/상한153개 검사 통과. 일반 Device export 및 Xcode Device Debug/Release 빌드 **성공**(서명 전). 원본과 Export의 Swift 소스 일치·앱/Framework 식별자 분리·실험 플래그·촬영 자동 명령 미포함을 확인했다. 최신 Release 앱은 `.local-work/Builds/Device/DYNO-AB-18.app`, 프로젝트는 `.local-work/device-export/Unity-VisionOS.xcodeproj`다. 실제 기기 설치·실행은 하지 않았다. 아래 Simulator 영상/앱은 이 색상 변경 전 첫 버전의 검증 기록이다.

## 첫 빌드에서 확인한 것

- `PersonalizedCourseChecks.Run`: Unity 실제 JSON reader로 합성 예제를 읽어 **153개 통과**. 동일 seed 재현, 좌우 권장 분리, 명치 끝점의 A/B 좌표 관계, 홀드 겹침 배제, 한 손 미완료/영역 부족 거절, B 선획득/뒤 B 선획득, 재획득 상한, 초과 이동 버림, 해제 후 새 이동만 반영.
- `PersonalizedPlayChecks.Run`: **통과**. 팀 홀드 실제 모델의 크기 맞춤·접점 장착, 절벽 생성, 권장 표시 생성, 양쪽 B 획득, 매 홀드 사이 휴식/재획득, 약1.979m 코스의 실제 motor 완료. 모의 입력을 공개 입력 어댑터로 넣으며 높이/성공 플래그를 직접 쓰지 않는다. 화면 녹화/실제 손 검사가 아니다.
- `PersonalizedWorkspaceChecks.swift`: **통과**. 최신 비합성 revision 하나 선택, 미완료 최신 자료를 이전 완료본으로 대체하지 않음, 합성 파일 제외, 잘못된 버퍼 처리, 동일 JSON 증폭 모델 설치, frame 불일치 거절 및 이전 모델 제거.
- 기존 `check_reach_amplification.py`: **통과**. 경계/증폭 공식, 오프셋·해제, 저장 모델/브리지 회귀.
- 기존 `check_summit_chest.py`: **449개 통과**. 기존 양손 정상 진입/가슴 기준 규칙 회귀.
- Unity Simulator Export: `TITLE_ENTRY_ORDINARY_EXPORT_PASSED`, Development Build 꺼진 측정 Scene·타이틀 통합. 최종 출력은 실험 Info.plist 플래그가 켜져 있다.
- Xcode Simulator Debug 컴파일 성공. 처음에 명령행 Bundle ID가 Framework에도 적용되어 설치가 거절되어, 앱 타깃만 별도 Bundle ID로 설정하도록 Export 원본을 수정했다.
- Xcode Simulator Release: 저장 공간 부족으로 패키징 중 한 번 실패. 이번 작업의 오래된 Debug 산출물을 정리한 뒤 빌드/설치 성공. 촬영용 SwiftUI 자동 명령은 생성된 Export에만 임시 삽입했고 최종 일반 앱에서는 제거했다. 원본/Export의 TitleView 일치를 확인했다. 이후 준비 단계에서 기존 타이틀 창을 중복 open하던 부분도 원본에서 제거하고 최종 Release를 재빌드했다.
- Unity Device Export: 일반 빌드 및 개인화 153개 검사 통과. Xcode `Debug / generic visionOS / xros 27.0` **BUILD SUCCEEDED**, 서명 비활성화. 앱/Framework의 Bundle ID 분리, 실험 플래그, 원본/Export TitleView 일치, 촬영 자동 명령 미포함을 확인했다. 실제 기기 설치·실행은 하지 않았다. Release 검증은 위 Simulator 대상이며 Device Release를 실행한 것으로 간주하지 않는다.

## 첫 빌드의 Simulator 화면 확인

전용 `DYNO Personalized 18`에서 실험 앱 `com.dyno.personalized18`을 설치했다. 합성 예제·자동 UI 명령으로 게임 진입, 권장 손 표시, 일시정지, 증폭 OFF의 `AMP OFF · 1:1`/꺼진 스위치, ON 복원, 동일 홀드 위치와 재개를 화면/영상에서 확인했다. 촬영 후 앱을 지우고 자동 명령 없는 최종 일반 Release 앱을 다시 설치·실행했다.

핵심 영상: `.local-work/personalized-amplification-review.mp4` (19초). 실제 시선·핀치·손 움직임 검증은 아니다. 전체 촬영의 준비 화면에는 수정 전 중복 창이 포함되어 있어 검증용 핵심 영상은 증폭 비교 구간만 제공한다. 기준선 자체의 착용 시 가독성/몸 높이 정렬은 미검증이다.

최종 Simulator 앱: `.local-work/Builds/Simulator/DYNO-AB-18.app`.

기기용 프로젝트: `.local-work/device-export/Unity-VisionOS.xcodeproj` (`Unity-VisionOS` scheme). 기기용 서명 전 앱: `.local-work/Builds/Device/DYNO-AB-18.app`. 실제 Vision Pro 설치에는 Xcode에서 개발 팀/기기 서명을 설정한 빌드가 필요하다. 별도 앱 `DYNO A-B 18`이므로 기존 앱의 측정 저장소를 자동 공유하지 않는다.

## 검사 중 발견한 테스트 환경 문제

Editor 초기 전체 재생은 `EditorApplication.update`에서 프레임 delta를 반복 사용하여 모의 손의 이동/관측 시각이 어긋났다. 테스트를 프레임당 한 번·실제 표본 간 시간차로 수정하고 통과했다. 주변 홀드의 의도치 않은 선획득을 피하도록 테스트 손은 벽 앞에서 위치를 맞춘 다음 접근한다. 게임의 속도·추적 판정은 완화하지 않았다.

Editor 시작의 기존 Unity SearchDatabase 인덱싱 예외는 별도 로그에 남는다. 개인화 검사 예외와 구분한다.

## 실제 손에서 남은 확인

명치 기준선의 편안함, 초기 자세 재등록 오차, 손바닥 측정과 손가락 접점 차이, 실제 권장 손 사용, 증폭 on/off의 실제 난도, 느린 뻗기/5초 종료, 좌우 비대칭·피로·반복 사용, 안경 착용 가독성과 실제 시선/핀치. 측정의 지원 영역 포함을 안전·최대 신전·치료 효과 보장으로 해석하지 않는다.
