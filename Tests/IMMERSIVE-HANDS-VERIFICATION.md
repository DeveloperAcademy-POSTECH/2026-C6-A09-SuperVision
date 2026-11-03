# #50 full 현실 손 숨김

2026-11-02, `fix/#50-immersive-hands`, 기반 develop `9877e8b`.

## 변경 동작

타이틀/측정 프로필의 CompositorSpace는 측정 mixed에서 기존 `VisionOSUpperLimbVisibility` 값을 유지하고, 게임 full에서는 `.hidden`을 요청한다. 전역 VisionOS 설정은 Visible 그대로다. 손 추적·장갑 좌표·#44 움직임 증폭·등반 규칙은 변경하지 않았다. 기존 Fade/Scroll/Sphere 프로필에는 손 숨김 정책을 추가하지 않는다.

`SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode`는 새 출력과 기존 mixed/full 출력에 같은 정책을 적용한다. 기존 변환 마커만 보고 재적용을 건너뛰던 경로를 제거했다. 예상한 상지 표시 선언이 없으면 예외를 내어 패키지 변경을 검토하게 한다.

## 검증

- Unity 6000.3.27f1의 `ImmersiveHandsVerification.Run`: exit 0. 실제 설치 패키지 템플릿에 대해 기존 프로필 보존, 새 출력의 full/mixed 정책, 이전 출력 마이그레이션, 반복 적용 안정성, 예상 밖 표시 선언 거부 및 실제 출력 사본에 두 번 적용하는 검사를 통과했다.
- 출력의 전역 값은 `.visible`로 유지되고, Scene에는 `.upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : .hidden)`이 적용된 것을 확인했다.
- 수정한 실제 출력 사본의 Xcode xros Debug·Release 전체 빌드: 모두 exit 0 / `BUILD SUCCEEDED`. Xcode 27.1, xros SDK 27.0, 코드 서명은 비활성화했다. 로그는 `.local-work/hands50-device-Debug.log`, `.local-work/hands50-device-Release.log`이다.
- 첫 검사 도구 컴파일에서 동명 `PackageInfo` 참조가 모호해 실패했다. 완전한 타입 이름으로 수정한 뒤 최종 Unity 실행이 통과했다.

Unity 검사 로그: `.local-work/hands50-unity-final.log`.

기존 Summit 36 #42 Device 출력의 별도 사본에 현재 원본 후처리를 적용했다. 해당 출력 소스 기준 `a8cee17`과 develop `9877e8b`의 차이는 검증 문서 4줄이며 앱 소스는 같다. 이번 변경은 Editor 후처리의 Swift 출력 정책이므로 Unity 런타임 콘텐츠를 다시 내보내지 않았다. 다른 작업 폴더의 원본 출력과 설치 앱은 변경하지 않았다.

## 남은 확인

실제 Vision Pro에서 full 진입 후 현실 손이 숨겨지고 가상 장갑이 표시되는지, 측정 mixed 왕복과 열기 취소·재진입 시 기존 손 표시로 복귀하는지, 양손 관절 추적이 계속되는지 확인해야 한다. `.hidden`은 시스템에 대한 표시 선호 요청이며 실제 양안 결과를 빌드 성공으로 대신하지 않는다.

Simulator 화면 실행·새 녹화·기기 설치·실손 검증·원격 발행은 하지 않았다. 장갑 하단 오프셋의 추가 계측·보정은 사용자 요청에 따라 보류다.

## 2026-11-03 오른손 가상 장갑 중복 수정

`ReachMeasurement_Preview`에는 XR Hands 샘플 오른손이 있고 게임 진입 시 별도 양손 장갑이 생성된다. `VirtualGlovePresenter`는 게임 방문 동안 같은 Scene의 샘플 손 Renderer만 `forceRenderingOff`로 숨기고, 비활성화/종료 시 원래 값을 복원한다. 게임용 `VirtualGloveRig`는 제외한다. XR 추적 컴포넌트·샘플의 `Renderer.enabled`는 계속 동작하므로 추적 유실/복구에도 중복 모델이 나타나지 않으며 측정 복귀 때 최신 추적 가시성을 유지한다. 기존 숨김 상태·비활성 오브젝트를 보존하고 Scene/Prefab 원본은 수정하지 않는다. 장갑 좌표·매핑·증폭·그립 규칙은 변경하지 않는다.

### 검사 방법과 확인 범위

- `GloveVisibilityChecks.Run`: 실제 측정 Scene에 타이틀 구성을 추가한 Editor Play 검사. 수정 전에는 `Game must suppress the scene's duplicate sample hand`에서 실패(exit 1), 수정 후에는 통과(exit 0).
- 양손 모의 관절 입력과 기존 장갑 매핑/원본 좌표 보존/추적 유실·복구 검사, 게임 방문 3회, 일시정지, 샘플 렌더러 재활성화, 비활성화와 Clear 정리 시 원상 복원을 확인했다. 미리 숨긴 비활성 샘플과 일반 Scene 물체도 보존된다.
- 로그: `.local-work/glove-visibility-before.log`, `.local-work/glove-visibility-after.log`. 수정 후 검사 도중 Unity Editor SearchDatabase 초기 인덱싱에서 `ArgumentOutOfRangeException`이 별도로 기록됐지만 검사는 끝까지 실행돼 성공 마커와 exit 0을 남겼다. 실제 앱 코드 예외로 분류하지 않는다.
- 이번 수정은 런타임 C#이므로 **Unity 새 export와 앱 재빌드/재설치가 필요하다.** 기존 출력에 Swift 후처리만 다시 적용해서는 중복 장갑 수정이 반영되지 않는다.

### 새 앱 출력·빌드

- Unity 6000.3.27f1 `TitleEntryBuildVerification.Run`: 일반 타이틀/측정 Scene, `BuildOptions.None`, Device SDK로 새 export 성공(exit 0). 원본 후처리 두 번 재적용의 동일성도 통과했다.
- 새 IL2CPP 출력에서 `VirtualGlovePresenter.HideSceneHands`와 렌더링 숨김/복원 코드 포함을 확인했다.
- Xcode 27.1 / xros SDK 27.0, generic visionOS, 서명 비활성화의 **새 출력 Debug·Release 전체 빌드 모두 성공(exit 0)**.
- `DevelopmentCourseChecks.Run` 전체 Editor 모의 회귀 exit 0: 32홀드/31획득/5.292m 완등, 정상 일시정지/재개, 재시작·중도 종료·시간 초과·결과·지연 정리 후 타이틀 복귀, 절벽 10시드 검사 통과. 로그 `.local-work/glove50-course-regression.log`에도 같은 Editor SearchDatabase 인덱싱 예외가 별도로 기록됐다.
- 로그: `.local-work/glove50-export.log`, `.local-work/glove50-device-Debug.log`, `.local-work/glove50-device-Release.log`.

실제 Vision Pro 양안의 자글거림 해소·손 추적·측정 왕복은 별도 확인 대상이다. Editor 모의 검사는 실제 손/화면 검증을 대신하지 않는다.
