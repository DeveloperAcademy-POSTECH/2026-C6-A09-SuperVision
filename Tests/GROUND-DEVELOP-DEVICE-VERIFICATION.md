# #62 최신 develop 통합 및 실기기 빌드

최신 PR 준비 검증은 아래 **2026-11-04 최종 코드 검토** 절을 따른다. 이전 빌드·설치·원격 작업 상태는 각 시점의 이력이다.

2026-11-03. 사용자 요청으로 `feat/#62-ground-develop-device`에서 기존 암벽·바닥 `eb09cb6`과 조회 시점의 `origin/develop=713744e`를 통합했다. 로컬 merge commit은 `dd2dccb`다. 원래 `feat/#62-climbing-ground` 브랜치는 보존했다.

## 파트 5·6·9 — 통합 범위

- 자연 암벽·시작 지면·파쇄석 및 물체 로컬 좌표 질감 고정을 유지했다. develop의 #54 질감 자산과 셰이더 기능을 포함하며 월드 좌표 투영으로 되돌리지 않았다.
- develop의 시작 pose 안정화/공통 미니맵 기준, 가슴 높이 정상 진입과 `MinimumSummitHeight` 하한, 측정 UI/안내 영상·손 증폭·현실/샘플 손 표시·홀드 오디오 변경을 반영했다.
- 내용 충돌은 `CliffSurface.shader`, `ClimbBackdropView.cs` 두 곳이었다. 생성기에는 최신 정상 하한을 전달하고 `NaturalCliffMesh`·`ClimbGroundView` 연결을 유지했다.
- develop의 `GloveVisibilityChecks`가 기존 인자 없는 `Prepare()`를 호출하여 Editor 컴파일이 실패했다. 실제 장면의 유효한 `CourseHeadSample.pose`를 명시적으로 전달하도록 검사 fixture만 수정했다. 런타임에 이전 fallback 경로를 추가하지 않았다. 전체 흐름 검사에 실제 암벽의 정상 하한 유지 assertion을 추가했다.

## 파트 12–13 — 확인 결과

- Unity 전체 모의 흐름 통과: 지면11시드, 배치100시드, 글로브/초크, 31획득·5.292m 정상 완료, 휴식/재개/재시작/타이틀·자원 정리, 실제 암벽10시드와 정상 높이 하한.
- 정상 가슴 기준 코어449 assertion 통과. Swift 손 증폭 계산·경계 모델·측정 저장/로더·C ABI 검사 통과. 이는 실제 손 추적 검증이 아니다.
- 실제 측정 장면의 양손 장갑·중복 샘플 숨김·세 번 방문·휴식·추적 회복·복귀 복원 검사 통과.
- 기존 SearchDatabase 인덱싱 예외는 별도 환경 로그이며 성공 표식과 종료0을 구분했다.
- 첫 진입 배치12조건 통과: 지연된 머리/부모 좌표·아래보기·추적 지연/유실·시간초과·취소·플레이 중 머리 이동을 확인했다.
- Unity 6000.3.27f1의 일반 `BuildOptions.None`/Device SDK export 통과. 원본 측정 장면으로 타이틀·게임 구성을 만들었으며 녹화용 자동 시작/모의 손 코드는 포함하지 않았다. 반복 후처리·full/mixed 손 표시 정책 및 실제 export22항목 검사를 통과했다. 원본 빌드 설정/장면은 복원했다.
- Xcode27.1·xros SDK27.0의 Debug/Release 전체 빌드 통과. 대상 기기 등록/유효기간을 확인한 기존 개발 프로필로 Debug 앱을 서명하고 `codesign --verify --deep --strict`를 통과했다. 일반 기기 앱 이름은 **DYNO Ground 62**, bundle `dev.supervision.ground62`, build `20261103.62`다. 설치/실행 결과는 아래에 별도로 기록한다.
- 링커에 SDK27.0으로 빌드된 일부 오브젝트와 최소 타깃2.0의 차이 경고가 있다. 이번 대상은 visionOS27.2이며 이전 OS 호환성을 검증한 것은 아니다.
- 연결된 POS Vision Pro는 visionOS27.2다. 최초 개발 서비스 준비가 `CoreDeviceError 12040/12052`(Cryptex DDI 설치 충돌)로 실패했고 Apple 도구가 기기 재시작을 권고했다. 사용자 재시작 완료 후에도 개발 서비스 조회가30초, 앱 설치가60초, CoreDevice 식별자를 직접 지정한 설치 재시도가30초 시간 초과했다. **설치/실행은 미완료**다. 재시작 후 시간 초과의 단일 원인을 확정하지 않는다.
- 기기 화면·실제 손/양안·물리 바닥 높이·체감은 검증하지 않았다. 기존 앱 삭제, 기기 강제 재시작, 개발 보호 설정 변경은 하지 않았다.

서명된 앱은 로컬 `.local-work/ground62-device-derived/Build/Products/Debug-xros/DYNOtest.app`에 보존했다. 소스/설치 식별 정보는 `ground62-integrated-build.json`, 빌드 로그는 `ground62-integrated-device-{Debug,Release}.log`, 연결/설치 실패는 `ground62-ddi.json`, `ground62-ddi-after-restart.json`, `ground62-device-install.json`, `ground62-device-install-retry.json`에 있다(모두 `.local-work/`). 연결 복구 후 이 서명 앱으로 설치를 재개할 수 있으며 새 코드 변경이 없다면 재빌드는 필요하지 않다.

원격 푸시/PR/병합은 수행하지 않았다. 이전 57초 Simulator 영상은 develop 통합 전 결과이며 이번 실기기 빌드의 검증 영상으로 사용하지 않는다.

## 2026-11-03 후속 develop 핫픽스 — 파트 12–13

`origin/develop=e5cfec4`의 `[hotfix] 글로브 재배치시 파라미터 추가`를 현재 통합 브랜치에 병합했다. 기존 로컬 fixture 수정과 겹친 한 곳을 develop의 `Prepare(new Pose(view.transform.position, view.transform.rotation))`로 통일했다. 해당 검사 파일은 develop과 동일하다.

Unity `GloveVisibilityChecks.Run`을 다시 실행해 실제 측정 장면의 양손 표시·반복 방문·휴식·추적 회복·복귀 복원 검사를 통과했다(종료0, `.local-work/ground62-hotfix-gloves.log`). 기존 SearchDatabase 인덱싱 예외는 별도 환경 로그다. 변경은 Editor 검사에 한정되며 런타임/리소스/빌드 설정은 그대로여서 전체 앱 재빌드·설치 재시도는 하지 않았다. 위 서명된 기기 앱과 설치 미완료 상태는 유지한다. 원격 푸시는 하지 않았다.

## 2026-11-04 최종 코드 검토 — 파트 5·12–13

대상 코드 `b15bdef`, develop `e5cfec4`. 사용자가 팀의 산·지면 외형 검토 결과를 전달하고 코드 정리 후 PR 발행을 요청했다. 이는 실제 손/양안·성능을 자동 검증했다는 뜻이 아니다.

- 이전 곡면용 `edgeVariation`·`sideTurnDepth`, 빈 굴곡선 배열/호출과 중복 후보 JSON 출력을 제거했다. 지면 삼각형마다 만들던 임시 배열을 없애고 재질 소유/해제 코드를 정리했다. 난수 순서를 보존해 돌 배치와 색을 유지한다.
- 새 체크아웃에서 검사 출력 폴더가 없어 실패할 수 있는 경로를 수정했다. 시선 검사는 별도 numpy 설치 없이 Python 표준 라이브러리로 실행한다. 앞쪽 가림·목표 뒤·눈 뒤·평행 광선의 판별도 확인했다.
- `NaturalCliffChecks.Run` 종료0: 11시드, 부착면3,168지점, 법선/가림/닫힘/폭/최대 깊이, 최대2,356삼각형. `python3 Tests/check_natural_cliff_rays.py`: 대표 코스 시선288개, 가림0.
- `DevelopmentCourseChecks.Run` 종료0: 지면11시드(평탄부891·주변3,960지점·최대1,164삼각형), 배치100시드, 장갑/초크, 31획득·5.292m 정상, 휴식/재개/재시작/종료/시간초과/타이틀·지연 자원 정리, 실제 암벽10시드와 정상 높이 하한. 기존 SearchDatabase 인덱싱 예외는 별도 환경 로그다.
- 최종 소스의 일반 `BuildOptions.None`/Device 새 출력과 Xcode27.1·xros27.0 **Debug/Release 전체 빌드가 모두 성공**했다(서명 비활성). 출력은 `.local-work/pr-review-device-export`, 빌드 로그는 `pr-review-Debug.log`·`pr-review-Release.log`다. 이번에는 서명/설치/실행을 하지 않았으며 이전 서명 앱은 정리 전 소스의 산출물로 보존한다. 기존 최소 OS2.0/SDK27.0 링크 경고는 남고 이전 OS 호환성은 미검증이다.
- 정리 전후 대표 암벽·지면·연결부 JSON의 정점/삼각형 데이터가 동일했다. 새 Simulator 화면 검증/녹화는 하지 않았으며 기존 영상은 develop 통합 전 모의 입력 결과다.

재현: Unity 6000.3.27f1의 batch/VisionOS에서 위 `-executeMethod`를 각각 실행한다. 검사가 생성한 `.local-work/natural-mesh.json`을 저장소 루트에서 Python 시선 검사에 전달한다. 로컬 근거는 `.local-work/pr-review-{baseline,geometry,flow,export}.log`, `pr-review-evidence.json`이다.
