# 일반 홀드 4종 교체 검증 (#90)

## 변경 범위

2026-11-05 원격 develop `5d99fcf`에서 분리한 `chore/#90-hold-models-current`입니다. 이전 로컬 작업 `11b0403`에서 일반 Hold01–04.fbx만 가져왔습니다. 네 파일은 이전 교체본과 SHA-256이 같고, 기존 경로·`.meta`·GUID를 유지합니다. Holds05 긴 홀드, 이동·측정·개인화·상호작용 원본은 변경하지 않습니다.

게임의 기존 상태별 재질과 색상, 초크 표현을 유지합니다. 전달받은 FBX 원본의 본체/볼트 색상을 그대로 표시하는 변경은 아닙니다.

## 에셋·접촉 검사

Unity 6000.3.27f1에서 `HoldModelRefreshChecks.Run`을 실행해 종료 코드 0으로 통과했습니다.

- 실제 팀 `Hold_Base`와 `ExperimentalClimbRun`으로 32개 홀드를 생성하고 일반 모델 4종 모두 사용되는지 확인했습니다.
- 런타임의 최대 축 12cm 맞춤, 비어 있지 않은 회전 접촉 영역, 모델 중심의 접촉 및 바깥 점의 비접촉을 확인했습니다.
- 각 홀드의 실제 접촉 영역을 사용해 터치/주먹 모드의 잡기 및 당김 상승을 검사했습니다. 모의 입력이며 실제 손 추적 검사가 아닙니다.
- 기존 피드백 호출과 `ChalkFeedbackChecks`의 초크 자국, 이동/회전 추종, 가루 이동·낙하, 초기화·재활성화를 확인했습니다.

실행 예: Unity 명령줄에서 `-batchmode -nographics -projectPath "DYNO unity" -executeMethod HoldModelRefreshChecks.Run -logFile <로그 경로>`를 사용합니다. 빈 임시 씬을 사용하는 검사이므로 저장하지 않은 Editor 작업이 없는 별도 실행 환경을 권장합니다.

## 최신 develop의 전체 진입 실패 — 에셋 교체와 구분

`PersonalizedPlayChecks.Run`은 코스 준비 단계에서 `Fitted hold contact missing`을 기록한 뒤 환경 준비 실패로 종료했습니다. **기존 Hold01–04를 develop 원본으로 복원한 대조 실행에서도 같은 오류가 발생했습니다.** 교체 전·후 모두 실패하므로 이 PR의 에셋 회귀 통과를 전체 게임 진입 성공으로 해석하면 안 됩니다.

현재 `ClimbBackdropView.BuildWhenReady`가 접촉 영역 생성 전에 이를 읽습니다. `ExperimentalClimbRun.Start`는 홀드 활성화를 기다리며, 진입 흐름은 절벽 완성 뒤 홀드를 활성화하는 순서도 함께 확인해야 합니다. 이 PR에서는 해당 공통 흐름을 수정하지 않습니다.

기존 `DevelopmentCourseChecks.Run`은 일반 코스 준비에서 `Incomplete JSON`으로 멈춰 중단했습니다. 전체 플로우 통과로 기록하지 않습니다. Editor SearchDatabase 인덱싱 예외도 별도로 관찰됐습니다.

## 검증 한계

실기기·실제 손·양안 표현·성능 및 최신 앱 전체 진입은 미검증입니다. 위 에셋 검사는 타이틀/측정/환경 준비를 분리한 검사입니다. 기존 11월 4일의 등반 성공 기록은 이번 develop의 검증 근거로 재사용하지 않았습니다.

별도 로컬 모델 미리보기로 Simulator 화면 확인을 시도했으나, Device Hub 연결 시간 초과가 발생했고 Unity export도 IL2CPP 코드 변환 단계에서 중단됐습니다. 이번 기준의 새 Simulator 설치·화면 확인·녹화 및 Xcode Debug/Release 빌드는 완료하지 못했습니다. 미리보기 전용 코드·셰이더 설정은 PR에 포함하지 않고 로컬 자료로 보존했습니다.
