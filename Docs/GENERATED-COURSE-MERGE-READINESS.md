# #18 로컬 통합·병합 준비 — 2026-11-05

## 파트 12·13 — 통합한 기준

`feat/#18-generated-course-integration` / 별도 `SuperVision-generated-game`에서 작업했다. 시작 `f66eef7`, 공통 조상 `e3a6abb`를 기준으로 `origin/develop=644c170`을 fetch하고 로컬 병합했다(`0d0ea8b`). 종료 전 fetch에서도 같은 SHA를 확인했다. feature-only 개인화 파일은 develop이 삭제한 파일로 해석하지 않았다.

충돌은 Controller의 재개와 브리지 문서 두 곳이었다. 재개 시 증폭 요청 적용·기존 오디오/시간/그립·최신 메뉴 손 표시 갱신을 모두 보존했다. 문서는 #18 계약과 develop #96 메뉴 손 계약을 함께 유지했다. Postprocessor의 최신 미니맵 통합과 EXP 아이콘을 보존했다.

#107의 독립 지형 작업 `8615fcf` → `db1f774` → `64fe5b1`을 같은 순서로 로컬 재생했다(이 브랜치에서는 `a0c1ebf`, `9308af9`, `6bbc8c7`). 지형 소유자가 수행한37개 실제 Unity 메시 검사/552,624 assertions와 최종 short/long fitted inputs를 포함한다. 게임 통합 뒤 실제 prefab/provider/motor/정상/결과/복귀를 다시 검증했다. 이 브랜치에 지형 변경이 이미 있으므로 별도로 중복 적용할 필요가 없다.

기기 설치·사용자 플레이 확인의 게임 코드 기준은 `dfe3402`다. 이후 긴 랜덤 코스·기본 마커 숨김 변경은 이 문서와 함께 준비한 후속 커밋을 따른다. 화면·빌드·추가 검증 기록은 후속 docs 커밋과 `Tests/GENERATED-COURSE-VERIFICATION.md`를 따른다. Maker 보존 브랜치 `69b7efc`와 원래 personalized-course의 미커밋 소스/저장 자료는 수정하지 않았다.

## 파트 8·12·13 — 미병합 작업과 의미 충돌

2026-11-05 GitHub read-only 조회 기준 다음 PR은 열려 있다. 전체 branch를 가져오거나 원격 병합하지 않았다.

| 작업 | 겹치는 핵심 영역 | 후속 통합 시 지킬 계약 |
|---|---|---|
| [#102](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/102) HMD 좌표 준비 | Controller, bridge 문서 | 입력 좌표 출처/카메라 적용/신선도 준비를 보존하면서 자동 −40cm 기준과 측정 frame 등록을 유지한다. 이번 모의 검사가 이 기기 이슈 해결 증거는 아니다. |
| [#103](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/103) 시스템 이탈/복귀·타이틀/HUD | TitleEntryBuildVerification, Postprocessor, LauncherPlugin, LaunchRecovery, Title/Gameplay UI | 내부 타이틀 정리 acknowledgment와 실제 시스템 이탈 복구를 구분한다. 기존 결과·재시작과 긴 랜덤 시작/명시적 더미 선택/코드 전용 짧은 코스·마커 설정을 함께 유지한다. |
| [#104](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/104) 새 측정·게임 연결 | Controller/CourseView, 입력/reader/증폭, Title/Gameplay UI, Postprocessor | 새 schema/환측·건측 모델의 출처/불확실성/frame 계약을 별도 adapter로 조정한다. 현재 게임은 완료된 양손v1만 실측으로 지원하며 환측 전용v2를 거절한다. 건측 후보를 실측으로 승격하거나 팔을 복제하면 안 된다. `measurementPalm`은 기존 raw wrist/contact와 같은 origin 변환을 써야 하며 native snapshot 좌표가 world로 바뀌면 이중 변환하지 않는다. |
| [#106](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/106) 환경 바닥·순차 전환 | Controller/CourseView/Backdrop/Run, Postprocessor, Title UI | 리소스 준비 → 최종 hold fitting → footprint 기반 지형 → ground/minimap의 순서를 유지한다. 바닥 보정 때문에 확정 홀드 좌표를 이동시키지 않는다. 정상 minimum/60cm edge/landing을 보존한다. |

`ClimbHandFrame.measurementPalm/measurementPalmKnown`은 C# 내부 필드다. 실제 XR Wrist–MiddleProximal 중점이며, 모의 입력에서도 명시해야 한다. 추적됨만으로 이 필드를 known으로 추정하거나 증폭 finger contact/다른 손으로 채우지 않는다. C ABI struct 변경과 혼동하지 않는다.

## 파트 12·13 — 실행·배포 경계

새 게임은 `DYNO_PERSONALIZED=1`의 일반(non-Development Build) export, 앱 `DYNO Generated 18` / `com.dyno.personalized18`에서 검증한다. 일반 팀 앱의 플래그 없는 시작을 자동 전환하지 않았다. 새로 시작할 때 5개 중 무작위 패턴/긴 길이/명시적 입력을 캡처하고 다시하기는 같은 설정을 유지한다. 과거 난이도·패턴 저장값은 무시한다.

원격 push/PR/병합/이슈 종료는 수행하지 않았다. 로컬 통합 준비가 원격 develop 병합 승인이나 실기기 배포 완료를 뜻하지 않는다. 이전 통합본의 기기 SDK Debug/Release·서명·설치는 완료했고 사용자가 실제 플레이 영상과 긴 코스 길이에 대한 긍정적인 피드백을 제공했다. 이번 마커 숨김·긴 랜덤 시작 변경본의 기기 재설치/재검증은 아직 하지 않았다. 새 측정 adapter, 위 열린 작업, 정량 성능·다양한 사용자/피로 검증은 남아 있다. 이번 후속 Debug/Release 검사는 Simulator SDK 기준이며 상세 결과는 검증 문서를 따른다.
