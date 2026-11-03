# #18 개인화 A/B 실험

## 실행

Unity 6000.3.27f1, 최신 develop e5cfec4 기반. `DYNO_PERSONALIZED=1`을 설정하고 `TitleEntryBuildVerification.Run`으로 Export한다. `DYNO_TITLE_EXPORT`는 새 출력 경로, `DYNO_TITLE_SDK=device`는 기기용이며 생략하면 Simulator다. 실험 Info.plist 플래그가 없으면 기존 랜덤 코스를 유지한다.

1. 실험 앱에서 양손을 측정한 뒤 게임 시작. 최신 실측 revision 하나를 읽는다. 미완료·부족 자료는 오류 안내로 돌려보내며 이전 자료나 합성으로 자동 대체하지 않는다.
2. 준비 화면에서 정면을 본 채 파란 높이선을 명치에 맞추고 측정 당시 앉은 자세/방향을 확인한다. 이는 사용자 확인에 의한 head/yaw 상대 기준 재설정이다. 명치 추적이나 기존 AR world의 정확한 자동 재등록을 뜻하지 않는다.
3. A/B 도전 두 세트(왼손 B·오른손 B 각 하나)와 일반 홀드 12개를 생성한다. L/R은 권장 손이다. 다른 손도 정상 잡기 가능하며 벌점이 없다.
4. A의 최종 잡기 접점이 기준 높이에 오는 진행량을 상한으로 둔다. 아직 잡지 않은 B의 상한은 A 재획득·일반 홀드·일시정지로 늘어나지 않는다. B를 미리 잡아도 인정한다. 상한에서 B 표시를 강조한다. 모든 B 전에는 정상 진입을 막는다.
5. 일시정지에서 움직임 증폭을 끄면 장갑·잡기 접점 모두 1:1. 켜면 기존 환측 증폭/건측 1:1. 전환은 그립/이동 이력과 증폭 오프셋을 정리하고 맵·높이·완료 상태를 보존한다. 앱 재실행 기본은 켜기, 같은 실행 내 다시하기는 설정을 유지한다.
6. 다시하기는 동일 입력·seed·기준 높이로 재생성한다. 타이틀에서 새로 시작하면 최신 입력과 기준 높이를 다시 확인한다.

Simulator에만 별도의 **합성 예제로 구조 확인** 선택지가 있다. 예제는 기존 assumed-region 합성 형상에 완료 워크플로 상태와 기존 Swift 계산으로 만든 경계 모델을 넣은 테스트 fixture다. 실측이나 실제 완료 기록으로 취급하지 않는다. 기기에서 자동 선택되지 않는다. 별도 Bundle ID로 설치하면 기존 팀 앱의 측정 저장소를 공유하지 않는다.

## 배치와 제한

1차 배치는 증폭 없는 1:1을 기준으로 한다. 기존 `LimitedAngularRadialPatches`의 지원되는 삼각형 방향만 사용하며 일반/A 후보는 수축 경계 반경의 65%, B 후보는 92%다. 이는 기획 실험값이며 실제 최대 가동범위 비율·안전·편안함·치료효과 수치가 아니다. 기본 일반 당김 간격은 12cm이며 A는 기준선까지의 전체 수직 당김 경로를 2cm 간격으로 같은 영역에 질의한다. unknown을 채우거나 좌우를 복제하지 않는다.

최종 홀드 모델 크기와 앞 접촉면을 맞춘 뒤 후보 위치에 실제 접점을 정렬하고, 뒷면에 맞춰 절벽 면을 생성한다. 홀드 접점의 거리를 다시 확인한다. 개인화 코스의 각 홀드는 별도 평면을 사용하며 기존 랜덤 코스의 그룹 면·seed 계산은 보존한다.

측정은 손바닥 중심, 실제 획득은 손가락 접점이라는 차이가 남아 있다. 1차 후보는 측정 손바닥 위치를 목표 접점의 근사로 사용하므로 실손의 관절 오프셋·손 방향·피로·최대 신전 보장이 아니다. 증폭을 켠 상태의 실제 난도 최적화, 느린 뻗기의 기존 5초 종료 정책, XYZ 이동 통합은 후속 검토다. B를 움직이거나 배율을 올려 자동 해결하지 않는다.

앱 저장소 `PersonalizedCourses`에 입력 session/attempt/frame/generatedAt, seed, 기준 높이, 접점/권장 손/예상 진행량을 저장한다. B 획득은 실제 사용 손, 실제 손목·가상 접점, 당시 높이, 증폭 요청·실제 적용 상태/배율, 합성 여부로 별도 기록한다. 이 기록은 임상 ROM 결과가 아니다.

## 코드와 검증

- `PersonalizedCourse`: 입력·후보·경로·최종 접점과 공통 layout 계약.
- `ChallengeGate` / `VerticalClimbMotor`: 필수 B와 상한, 새 이동 표본만 보상.
- `PersonalizedExperiment`: 준비선·권장 손/A/B 표시·실험 설정·게임 기록.
- `PersonalizedCourseBridge.swift`: 최신 실측 한 revision, 동일 JSON의 환측 증폭 모델. frame 불일치 모델은 거절.
- `PersonalizedCourseChecks.VerifyBatch`: 실제 Unity JSON reader로 배치·자료 부족·상한 검사.
- `PersonalizedPlayChecks.Run`: 최종 모델/벽/접점·모의 입력 등반 검사.
- `Tests/PersonalizedWorkspaceChecks.swift`: 최신 revision, 합성 분리, 미완료의 과거 자료 대체 금지.

현재 구현·빌드/검증 결과는 `Tests/PERSONALIZED-COURSE-VERIFICATION.md`에 기록한다. Simulator와 Editor의 모의 입력은 실제 손 검증이 아니다.

로컬 실험 산출물은 `.local-work/Builds/Simulator/DYNO-AB-18.app`과 `.local-work/Builds/Device/DYNO-AB-18.app`에 있다. 실제 기기는 `.local-work/device-export/Unity-VisionOS.xcodeproj`의 `Unity-VisionOS` scheme에서 개발 팀과 기기 서명을 설정해 설치한다. 이 별도 실험 앱에서 양손 측정을 먼저 저장한 뒤 게임을 시작한다.
