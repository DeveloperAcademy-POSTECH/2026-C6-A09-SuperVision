# #49 가슴 높이 진입 — 2026-11-02 로컬 검사

- `python3 Tests/check_summit_chest.py` 통과. 시작 엣지 -0.1/0.1/0.4m의 세 경우에 필요한 당김량이 달라지고, 15cm만으로 진입하지 않으며 가슴 기준 -0.3m에 도달해야 자동 이동한다. 한 손/한 손 정지, 자동 이동 중 해제/안착, 접근 중 좌표 갱신과 고정 가슴 기준을 실제 코어/잡기 제공자 및 관리형 Unity 수학으로 검사했다(반복 경계 assertion 포함 449개).
- 기존 Unity/패키지 참조를 사용한 C# UNITY_VISIONOS Debug/Release 독립 컴파일 통과. 전체 Unity export/Xcode 앱 빌드가 아니다.
- 정상 높이 하한은 실제 접촉 경계 모서리와 획득 여유 +30cm에서 산출하며 메시 생성에 전달한다. Play 회귀 검사에 이 하한을 추가했으나 이번에 Unity Play/화면/실제 손/실기기 검증은 수행하지 않았다.
- 모의 입력 성공은 개인의 마지막 홀드→턱 도달 가능성을 보장하지 않는다. 새 앱 빌드·설치·실기기 비교는 남아 있다. 아래 #36 기록은 변경 전 이력이다.

# 정상 진입 검증 (#36)

2026-11-01~02, 기능 구현 커밋 `2ef1f13`과 후속 초크 표현 수정. Unity 6000.3.27f1, Xcode 27.1(27A9275), visionOS Simulator 27.0에서 확인했습니다. 실제 Vision Pro 손 입력 검증은 미실시입니다.

## 자동 검사

Unity batch의 `DevelopmentCourseChecks.Run`을 실행했습니다. 이 진입점에서 `SummitTopOutChecks.Verify`도 실행하며 정상 기능 검사와 기존 앱 흐름 검사를 함께 수행합니다.

- 중앙 가로 60cm 밖의 접촉 거부, 두 고정점 외 임의의 여러 위치에서 접촉 허용
- 한 손만 잡았을 때 진행 없음, 양손 공통 하강량만 누적하며 두 손 값을 합산하지 않음
- 한 손 해제 시 진행 보존, 재획득 위치 점프와 추적 유실을 상승량에 포함하지 않음
- 당김 문턱 도달은 자동 이동의 시작이며 완료가 아님
- 상승 후 전진 순서, 자동 이동 이후 미추적 상태에서도 안착 완료
- 최종 안착 위치 고정 및 반복 완료 방지
- 실제 컨트롤러를 통한 자동 이동 중 일시정지: 이동 오프셋/자동 시간/세션 시간 동결, 재개 후 완료
- 32개 코스에서 31개 홀드를 당겨 일반 목표 높이 5.292m에 도달한 뒤 정상 단계를 거쳐 완료
- 안착 전 성공 결과 금지, 완료/결과/재시작/타이틀 정리, 기존 추적 유실 자동 휴식 금지와 시간 종료 흐름 유지
- 기존 미니맵·글로브 검사, 배치 시드 100개, 절벽 메시 시드 10개 검사 유지

최종 로그 `.local-work/summit-checks-final.log`, exit 0. `SUMMIT_TOPOUT_CHECKS_PASSED`, `SUMMIT_PAUSE_RESUME_CHECK_PASSED`, `DEVELOPMENT_COURSE_CHECKS_PASSED`, `CLIMB_UI_INTEGRATION_CHECKS_PASSED`, `CLIFF_GEOMETRY_CHECKS_PASSED`를 확인했습니다. Unity QuickSearch의 기존 `SearchDatabase.EnumerateAll` 인덱싱 예외는 별도로 출력됐으며 제품 검사 실패가 아닙니다.

## 빌드

- 새 일반 Unity 출력 `.local-work/summit-final-normal-export`: `DEVELOPMENT_LAUNCHER_EXPORT_PASSED`, exit 0
- 일반 Simulator Xcode Debug / Release: 모두 `BUILD SUCCEEDED`
- 녹화용 별도 출력 `.local-work/summit-final-video-export`: Unity export와 Xcode Debug 성공
- 일반 앱에는 자동 시작/모의 손 재생 클래스가 없습니다. 녹화 입력과 카메라 구도 조정은 `.local-work`의 임시 녹화 소스/생성 출력에만 적용하고 원본에서 제거했습니다.

Xcode Release는 Unity Development IL2CPP 출력의 네이티브 Release 구성 검사이며 Unity 비개발 Player 검증과 구분합니다. 일반 앱 Bundle ID는 검증 출력에서만 `dev.supervision.summit36`을 사용합니다.

## Simulator 화면 확인과 녹화

- 전용 `DYNO Summit Verification`(visionOS 27.0)에서 모의 손으로 31개 홀드를 당겨 5.292m까지 이동하고, 흰 중앙 엣지에서 한 손 대기 → 양손 당김 → 자동 상승 → 전진 안착 → 100%/완등 결과 → 타이틀 복귀를 확인했습니다.
- 최종 로그 `.local-work/summit-final-runtime.log`: Waiting 98.123초 → Pulling 101.946초 → Automatic 102.625초 → Landed 105.138초, 공통 당김 0.150m, 자동 이동 누적 2.500초, 최종 오프셋 `(0, -1.02, -1.10)`, 완료 이유 3입니다. 자동 이동/완료 값은 직접 주입하지 않고 손 입력으로 발생시켰습니다.
- 초기 녹화 `.local-work/summit-runtime.log`에서도 자동 이동 중 2초 휴식/재개 명령 후 안착을 확인했습니다. 최종 영상은 연속 동작을 보여주며, 초크 표현을 부드러운 가루 자국으로 다듬은 `876bdbe` 버전입니다.
- 원본 `.local-work/summit-final-raw.mp4`는 약 132초입니다. 공유용 핵심 영상은 C6의 `output/summit-36/summit-topout.mp4`, 25초/1배속이며 시뮬레이터 모의 손·시선·자동 UI라는 자막을 포함합니다. 전체 프레임 디코딩을 확인했습니다. 영상 파일은 Git에 포함하지 않습니다.
- 녹화는 이전에 확인한 뒤쪽/아래쪽 구도를 사용하고, 안착 바닥이 보이도록 자동 이동 시 시선을 아래로 18도 돌렸습니다. 이는 녹화 전용 카메라 조정이며 일반 앱의 HMD를 강제로 돌리는 코드가 아닙니다.
- 최신 일반 앱 `DYNO Summit 36`을 전용 Simulator에 다시 설치·실행했습니다. 자동 재생 앱은 제거했습니다.

실제 버튼을 손으로 눌러 조작한 검증, Vision Pro의 실제 양손 그립·접촉·추적 회복, 60cm 영역/자동 이동의 사용감과 멀미 여부는 미검증입니다. 개인별 측정·증폭 입력 연결도 이번 범위에 포함하지 않습니다. 이슈 종료는 병합 이후 처리합니다.

## PR 전 최신 develop 통합 검토 (2026-11-02)

- `develop`의 `65467f3`을 병합했습니다. 일반 홀드 초크 #35와 일반 visionOS 진입 #38을 포함합니다.
- #38이 일반 visionOS에도 게임을 포함하므로 새 `SummitTopOut`과 `SummitEdgeView`의 조건부 컴파일에 `UNITY_VISIONOS`를 추가했습니다. 두 파일을 제외한 팀원 원본은 이번 수정에서 변경하지 않았습니다.
- 병합 후 `DevelopmentCourseChecks.Run` exit 0. 정상 양손/안착·자동 이동 일시정지·전체 게임 흐름·초크·미니맵·장갑·코스/절벽 검사가 모두 통과했습니다 (`pr-review-play.log`).
- `TitleEntryBuildVerification.Run`의 **BuildOptions.None** Simulator 출력도 exit 0 / `TITLE_ENTRY_ORDINARY_EXPORT_PASSED`입니다. 개발 모드를 끈 원본 측정 Scene에 타이틀/게임 의존성이 포함되며 후처리 중복 실행을 통과했습니다 (`pr-review-ordinary.log`).
- 위 25초 영상은 develop 병합 전 `876bdbe`의 정상 기능 검증 영상입니다. 병합 후 새 화면 녹화나 실기기 검증으로 설명하지 않습니다.
- 위 비개발 Unity 출력으로 Xcode Simulator Debug와 Release를 각각 빌드해 모두 `BUILD SUCCEEDED` / exit 0을 확인했습니다 (`pr-review-Debug.log`, `pr-review-Release.log`). 최종 소스는 `bd2883c`이며 네이티브 빌드까지 확인한 상태입니다.
