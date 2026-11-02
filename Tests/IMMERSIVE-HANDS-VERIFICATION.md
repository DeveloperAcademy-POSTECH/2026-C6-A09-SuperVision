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
