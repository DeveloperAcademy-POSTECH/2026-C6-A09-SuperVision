# #171 빌드 아이콘 검증 — 2026-11-11

기준: develop `387cfb7`, Unity 6000.3.27f1, Xcode xros 27.0 SDK, 서명 없는 generic visionOS 기기 빌드.

- 일반 측정/타이틀 원본을 새 Device export로 내보내기: `TitleEntryBuildVerification.Run` 통과. Development Build 비활성, 반복 후처리 및 기존 타이틀 진입 선언 확인.
- `DynoBuildIconsChecks.Run`: 실험 옵션 DYNO_PERSONALIZED=1을 켠 상태에서 모든 구성의 아이콘 선택, 반복 Apply의 pbxproj 동일성 통과.
- 프로젝트 및 4개 타깃의 5개 configuration list에서 Release→Experiment 복제 확인. 아이콘 선택 외 buildSettings 및 baseConfigurationReference 동일.
- 공용 DYNO Development scheme의 모든 action=Debug, DYNO Experiment scheme의 모든 action=Experiment 확인. 기존 Unity scheme 유지.
- Debug 기기 빌드 통과, 완성 앱의 CFBundleIcons.CFBundlePrimaryIcon=DYNODevelopmentIcon 및 Assets.car 생성 확인.
- Experiment 기기 빌드 통과, CFBundlePrimaryIcon=DYNOExperimentIcon 및 Assets.car 확인. IL2CPP 컴파일의 -O3 / -DNDEBUG 확인.

- Release 기기 빌드 통과, CFBundlePrimaryIcon=DYNOAppIcon 및 Assets.car 생성 확인. 실험 옵션이 켜진 출력에서도 정식 3D 로고 카탈로그를 선택한다.

실패 시도와 수정: 다른 게임 버전의 기존 IL2CPP 출력을 재사용했을 때 네이티브 심볼 불일치가 발생하여 현재 develop 원본으로 새 출력했다. DEV 전경의 SVG는 Xcode AssetCatalogAgent의 SDF assertion을 유발하여 투명 PNG로 교체했다. PNG는 저장소의 Swift/CoreGraphics 도구로 재생성 가능하며 팀원의 일반 빌드에는 도구 실행이 필요 없다.

범위 제한: 기기 설치/홈 화면의 시차·실물 크기 확인, Simulator 화면 실행 및 착용 검증은 수행하지 않았다. 이전 정상 접근 수정 #170의 실기기 성공과 구분한다.
