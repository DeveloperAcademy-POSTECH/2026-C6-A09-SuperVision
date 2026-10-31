# 개발용 공통 진입점

`DevelopmentTitleView`는 **측정하러 가기**와 **바로 게임하러 가기**를 제공한다.
측정은 기존 `ReachUnityRootView`로 이동한다. 기존 측정 절차·결과 계산·저장은 변경하지 않는다.
측정 공간이 닫혀 있을 때만 타이틀 복귀 버튼이 표시된다.

바로 게임은 K의 합성 bilateral 결과를 읽어 검증한 뒤 임시 코스를 준비하고 3초 후 시작한다.
개인화 코스 계산은 아직 연결되지 않았고, 임시 좌표에 팀 홀드 상호작용을 실험적으로 연결한다. 시작하면 기본적으로 창을 닫고,
SwiftUI 일시정지 패널만 별도로 표시한다. 게임 공간을 열지 못하면 재시도 안내를 표시한다.

## 책임

- `Native/AppUI/DevelopmentTitleView.swift`: 타이틀, 화면 분기, 몰입 공간 진입, 개발용 SwiftUI 일시정지 패널.
- `DevelopmentCourseController.cs`: 입력 검증, 준비 상태, 카운트다운, 초기화.
- `PlaceholderCourseView.cs`: 임시 벽과 고정 좌표를 생성하고 팀의 HoldRuntimeSpawner로 홀드를 등록하는 실험 어댑터. 측정 기반 코스 계산은 없다.
- `SpatialGameControls.cs`: 개발용 공간 카운트다운. 카메라 초기 위치에 고정된다.
- `DevelopmentLauncherPlugin.swift`: 전용 개발 빌드의 저빈도 명령·상태 전달.
- `DevelopmentLauncherExport.Run`: 기존 측정 장면을 임시 장면에 복사해 개발 진입점을 추가.
  원본 장면과 측정 리소스 통합을 재사용하고 SDK·프로필·장면 목록을 복원한다.

## 실행과 검증

Unity 6000.3.27f1에서 `-batchmode -buildTarget VisionOS -executeMethod DevelopmentLauncherExport.Run`.
`DYNO_LAUNCHER_EXPORT`는 새 출력 폴더. 기본 SDK는 Simulator이며 `DYNO_LAUNCHER_SDK=device`로 실기기용을 생성한다.
전용 출력에만 Info.plist `DevelopmentLauncher=true`를 넣는다. 일반 팀 빌드의 측정·POC 진입은 유지된다.
합성 데이터는 `Docs/ReachWorkspaceExamples/bilateral/workspace.json`을 참조하며 중복된 공유 사본은 두지 않는다.

`DevelopmentCourseChecks.Run`은 Play 모드에서 누락 입력 오류, 중복 시작 차단,
카운트다운 도중 취소, 다시 시작, 실제 시간 카운트다운과 표현 정리를 확인한다.
공유 코드에는 녹화용 자동 화면 진행 인자가 없다. 개인 녹화·보고서·빌드는 `.local-work`에 보관한다.

## 제거한 이전 미리보기

`CourseStartPreviewView`, `MockCourseStart`, `MockHold`, 별도 Editor 미리보기 메뉴와
기존 자동 진행·테스트 홀드 완료 경로를 제거했다. 이들은 공통 타이틀과 역할이 겹치거나
실제 홀드 상호작용으로 오인할 여지가 있었다. 과거 커밋은 이력으로 보존한다.

검증(2026-10-30): Unity 6000.3.27f1 Play 검사 통과(카운트다운 3.00초), visionOS 27 Simulator Debug/Release Xcode 빌드 성공. 로컬 녹화 자동 경로로 타이틀 → 측정 첫 화면 → 타이틀 → 게임 준비·카운트다운 → 창 닫힘 확인. 공유 코드에 녹화 자동 조작은 포함하지 않는다. 당시 전체 측정 종료 후 재진입은 미확인 상태였다. 아래 후속 검증을 참고한다.

후속 검증(2026-10-30): 몰입 공간 재개를 센서 준비 신호만으로 생략하던 경로를 제거했다. 새 공간의 새 프레임 확인 → 검은 화면에서 게임 페이드인(0.8초) → 3초 카운트다운을 수행한다. Unity Play 검사에서 표현 완전 표시 후 카운트다운, 배경 복구, 취소·재시작을 확인했다. Simulator 자동 회귀에서 K의 양팔 모의 측정 완료 → 타이틀 → 게임 → 타이틀 → 게임 재진입을 확인했고, 마지막 창 닫힘도 녹화했다. Xcode Debug/Release 빌드 통과. 실제 손 입력과 실기기는 검증하지 않았다.

공간 시작 흐름: 몰입 공간에서 표현을 페이드인한 뒤 3·2·1을 표시하고 기존 창을 닫는다. 시작 후 SwiftUI 시스템 패널의 일시정지 아이콘으로 일시정지 창을 열며, 계속하기 또는 창을 닫으면 재개하고 타이틀로 돌아갈 수 있다. 실험용 팀 홀드의 판정은 카운트다운과 일시정지 중 중단한다. 손 입력과 버튼의 실제 위치는 실기기 검증이 필요하다.

검증(2026-10-30): Unity Play 검사에서 3초 카운트다운 및 일시정지/재개/타이틀 상태 전환을 확인했고 visionOS 27 Simulator Debug 빌드가 성공했다. 시뮬레이터 화면은 로컬 자동 시작으로 공간 자막·버튼을 확인했다. 별도 로컬 모의 일시정지 신호로 SwiftUI 메뉴가 열리는 것을 확인했으나 사용자 입력으로 공간 버튼을 눌러 메뉴를 여는 경로와 실제 손·실기기는 미검증이다. 녹화용 모의 코드는 공유하지 않는다.

후속 변경: Unity의 일시정지 사각형과 입력 판정을 제거하고 SwiftUI `development-pause` 패널로 교체했다. 같은 패널이 일시정지 메뉴로 바뀌며, 일반 팀 출력에는 추가하지 않는다. Simulator에서 로컬 자동 명령으로 패널·메뉴 표시를 확인했다. 실제 클릭·손 입력과 실기기는 미검증이다.

#17 실험: 팀의 `Hold_Base`와 `HoldRuntimeSpawner.SpawnAndRegister`를 사용해 고정 좌표 5개를 오른손·왼손 교대로 등록한다. 측정 미리보기 장면에는 게임 손 추적기가 없어 실험 객체에 별도 `HandPoseFollower`를 추가한다. 팀 홀드 소스와 측정 원본 장면은 변경하지 않는다. Unity Play 검사는 ID·양손 지정·모델 생성·손 추적기 연결·일시정지 상태를 확인했으며 실제 손의 추적·잡기 성공이나 개인화 코스 생성은 검증하지 않았다.

#23에서 위 5개 고정 배치를 32개 시드 기반 3D 코스로 대체했습니다. 접촉/상승은 교체 가능한 임시 코어를 사용하고 손 교대는 강제하지 않습니다. 코스 좌표·팀 홀드 인스턴스·개발용 평면 배경을 분리했습니다. 현재 설정과 검증 범위는 [개발용 등반 연결](../../../../Docs/EXPERIMENTAL-CLIMB-KO.md)을 참고하세요.
