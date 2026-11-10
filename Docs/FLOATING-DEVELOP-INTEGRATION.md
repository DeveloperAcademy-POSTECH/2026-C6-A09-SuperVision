# 부유섬 데모 → develop 통합 준비

2026-11-09 기준: 로컬 `local/diorama-entry-demo`, 비교 대상 `origin/develop=84fe130`.
팀 시연과 이동 방향은 사용자 승인 완료. 충돌 해결은 사용자가 진행한다. 이번 준비는 병합·푸시·앱 설치가 아니다.

## 먼저 분리한 작은 변경 (파트 9·12)

- 일반 export의 앱 이름/ID는 develop과 같은 `DYNO` / `com.SuperVision.DYNO`를 사용한다. Unity가 출력한 빌드 번호를 보존한다.
- 별도 설치용 데모는 **Unity export 시 `DYNO_FLOATING_DEMO=1`**을 명시해야 한다. 그러면 기존 `DYNO Floating Demo` / `dev.supervision.floatingdemo` / 빌드23 설정을 사용한다. 이 플래그는 설치 정체성만 선택하며 게임 진입·개인화 구현을 바꾸지 않는다. `DYNO_PERSONALIZED=1`은 기존 개인화 실험 정체성을 우선한다.
- `RC_DevelopmentPublishSession`을 develop과 같은 5인자 C ABI로 되돌렸다. 휴식 상태·전체 시간·체크포인트 표시는 새 `RC_DevelopmentPublishSessionV2` 8인자 함수로 전체 상태와 함께 전한다. 한 번에 게시하여 매 프레임 기본값으로 되돌렸다 덮어쓰는 중간 상태를 만들지 않는다. 이전 코스 호출만 있는 경우 남은 HUD 상태를 초기화한다. Unity 쪽 선언과 호출, Swift 구현은 함께 반영해야 한다.
- 이번에는 hansan의 권한 확인, 진입/복귀 코루틴, 바닥 탐지, 측정 데이터 연결을 변경하지 않았다.

## hansan과 겹치는 부분

| 기존 작업 | 겹치는 파일·동작 | 먼저 공유할 내용 / 통합 시 보존할 것 |
|---|---|---|
| [#125 / PR126](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/126), `feat/#125-climb-environment-transition` | `DevelopmentCourseController`, `PlaceholderCourseView`: 환경 준비·진입·복귀. 데모도 같은 준비 과정에서 디오라마와 지형 공개를 시작한다. | 환경 준비/정리는 유지하고, **준비가 끝난 뒤 디오라마 → 튜토리얼**로 이어야 한다. 양쪽 연출을 통째로 연속 재생하면 배경 이동·페이드가 중복될 수 있다. 복귀 시 디오라마 임시 물체도 정리해야 한다. |
| [#128 / PR129](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/129), `fix/#128-measurement-game-transition` + [#138 / PR139](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/139), `fix/#138-measured-game-transition-feedback` | `DevelopmentTitleView`, `DevelopmentCourseController`: 측정 저장, 권한/추적, 공간 열기, 준비 실패 안내·취소·재시도. 데모는 직접 시작 명령과 짧은/긴 리치 선택을 추가했다. | hansan의 안정화 경로를 보존한다. 최종 경로는 **측정 결과 → 부유섬 코스 준비 → 디오라마**, Debug는 기존 타이틀의 더미 결과로 같은 경로를 사용한다. 측정 손 선택과 코스 선택을 별개로 연결해야 하며, 시작 명령 숫자만 바꾸는 것으로 끝나지 않는다. |
| [#132 / PR135](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/135), `fix/#132-release-game-flow` | `SuperVisionVisionOSPostprocessor`, `DevelopmentLauncherPlugin`, `DevelopmentTitleView`, `GameplayViews`: 정식/Debug 구분 및 네이티브 상태 전달. | Release에서 더미 런처가 다시 노출되지 않도록 기존 컴파일 조건과 `measuredGameFlowEnabled` 가드를 보존한다. 새 V2 함수에도 통합 후 같은 정식 게임 가드를 적용해야 한다. 별도 데모 설치 ID는 명시적 export 옵션으로만 선택한다. |
| [#136 / PR137](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/137), `fix/#136-climb-floor-placement` | `DevelopmentCourseController.Prepare`: 바닥 탐지 지연 시 기본 높이, 공통 배치 원점. 데모도 이 위치로 책상 바위·튜토리얼·미니맵을 배치한다. | 바닥 fallback을 삭제하거나 디오라마 전용 원점을 별도로 만들지 않는다. 최종 확정된 하나의 배치 좌표를 사용한다. |
| [#141 / PR142](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/142), `feat/#141-pickup-items` (OPEN) | 새 `PickupPreview`·별/시계 프리팹·수집음. 현재 타이머/점수 게임 로직 연결 없음. | 현재 직접 충돌은 없다. 추후 `Collected` 이벤트로 보상을 연결할 때 300초 타이머의 상한/표시 규칙과 중복 수집 방지를 맞춘다. 이번에는 아이템을 추가 연결하지 않는다. |

첫 통합에서는 develop의 준비·복귀를 공통으로 사용하며, 선택한 코스에 따라 기존 연출 또는 부유섬 디오라마 진입을 실행한다. 위 표는 소스/PR 확인 결과이며 통합 실행 성공을 의미하지 않는다. 팀 메시지는 보내지 않았다.

## 별도로 남는 통합 작업

**2026-11-10 최신 사용자 확정.** 첫 통합은 세 경로를 제공한다. 측정 후 게임 시작과 Debug의 기존 바로 게임하기는 기존 코스, Debug의 새 부유섬 맵 테스트는 고정 부유섬 코스를 연다. 증폭 담당 팀원은 기존 맵에서 개발하고 사용자는 부유섬 배치 개인화를 진행한다. 두 기능의 부유섬 통합 검증 뒤 정식 경로를 전환한다. 부유섬의 당김은 현재 데모 기준이며 기존 코스의 증폭·당김 제한은 기존 경로에서 유지한다. 위 표의 최종 부유섬 단일 경로는 후속 전환 목표다.

- 원래 기획대로 측정 리치에 맞춰 **섬/돌 전체를 이동**하는 개인화는 아직 없다. 데모의 짧은/긴 리치 분기만으로 완료했다고 볼 수 없다. 내부 홀드 배치를 유지하고 밧줄·체크포인트·다음 지형 연결까지 함께 맞추는 작업이 필요하다.
- `ExperimentalClimbRun`의 develop 충돌은 hansan이 아니라 stewberry326의 #127 / PR133 계열이다. `RuntimePullLimitFor`와 데모 `ResetStageStart`를 모두 보존해야 한다.
- 자동 병합되는 파일도 동작 확인이 필요하다. 특히 `PrototypeGripProvider`의 컬러 손 제한, `ReachUnityPlatformBridge`의 준비/가드, `GameplayViews`의 300초·휴식·체크포인트와 실패 안내, `PlaceholderCourseView`의 바닥/환경 정렬.
- 현재 열린 다른 PR: #143 결과창(dongsun-kev), #144 Release 디버그 문구 제거(gaerom). hansan 작업과 구분하고 통합 직전 최신 상태를 다시 확인한다.

## 확인 방법

- `python3 Tests/SessionPublicationABIChecks.py`: 실제 C 호출자 → Swift의 5/8인자 함수, 레거시 호출 복귀 시 HUD 초기화, 비활성 가드. 임시 UserDefaults suite만 사용한다.
- `Tests/FloatingMergeIdentityChecks.cs`를 검증 사본의 `Assets/Editor`에 넣고 `FloatingMergeIdentityChecks.Run` 실행. `DYNO_IDENTITY_PBX_FIXTURE`로 기존 export의 `project.pbxproj` 경로를 전달한다. fixture는 읽기만 하고, Info.plist는 임시 폴더에서 검사한다. 일반/데모/개인화/옵션 중복 및 재적용을 확인한다.
- 두 검사는 화면 테스트나 Vision Pro 전체 앱 검증을 대신하지 않는다. 병합 후 실제 측정/더미 시작, 권한 실패 후 재시도, 바닥 지연, 디오라마 취소/복귀, 휴식 타이머, 시스템 이탈 복귀를 새 통합본으로 확인해야 한다.

2026-11-09 실행 결과: C→Swift ABI 검사 통과. Unity Editor identity 검사 4모드·재적용 통과(exit 0). 로그는 `.local-work/merge-prep/identity.log`. 첫 검사 시 빈 PBXProject 생성 때문에 검증 코드가 실패하여, 기존 PBX fixture를 읽기만 하는 방식으로 수정한 뒤 통과했다. 제품 코드 오류로 판정하지 않는다. 새 전체 기기 앱은 빌드/설치하지 않았다.
