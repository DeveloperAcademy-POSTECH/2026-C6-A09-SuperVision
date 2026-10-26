# ProbPose 실시간 추적 연결

## 실행 경로

실기기 visionOS 26 이상에서는 `LiveServiceFactory`가 `ProbPoseTrackingSource`를 주입한다. 시뮬레이터 Debug는 기존 더미를 사용하며 실제 카메라를 흉내 내지 않는다. 실제 환자와 결과는 `LocalClinicalRepository`의 Application Support/SuperVision-Clinical 파일에 저장된다. 합성 데이터 저장소와 경로를 공유하지 않으며 실제 저장소는 더미 세션과 환자 연결이 없는 세션을 거부한다.

`좌우 카메라 → 중앙 512 crop → ProbPose ROI + RAFT disparity → TargetLock / Depth Gate / jump guard → PoseFrame → 보정 기반 MeasurementRun → 저장·관절 재생`

카메라와 world tracking은 같은 ARKitSession에서 실행한다. 촬영 시점의 기기 자세가 없거나 현재 출력이 capture보다 0.5초 이상 늦으면 유효 측정으로 전달하지 않는다. 원본의 arrival-time 자세 fallback은 제거했다. 카메라 내부 행렬은 마지막 행의 구조로 전치 형식을 정규화한 뒤 simd의 열 기준으로 읽고, 중앙 crop 오프셋과 scale을 적용한다. 보정은 매 카메라 샘플의 행렬로 갱신한다. 원본 StereoCalibration의 extrinsics 방향/축 해석 휴리스틱은 유지되어 있어 실기기 정합 확인이 필요하다.

실제 크기 바닥 재생을 열면 실제 소스는 같은 세션에 수평 plane detection을 포함하고 현재 환자 위치와 바닥·장애물을 공급한다. 카메라 세션과 별도의 world 세션을 중복 시작하지 않는다. 카메라 소스가 없는 환경의 재생에는 기존 SpatialTrackingRuntime을 사용한다. 새 재생 추적은 검사 시계와 이전 관절 신선도 이력을 초기화하며 저장된 검사 기록은 바꾸지 않는다.

설정은 팀원 프로젝트의 기본값을 고정했다: 원본 전체 프레임 OFF, adaptive ROI ON, legacy sampler, Negative only, Depth Guard ON. 전체 프레임 실험·SpatialJoint 비교·RGB/Depth 프리뷰·CSV·HELD 표시·영상 녹화는 제품에 추가하지 않았다. 현재 검증된 원시 관절만 측정에 사용하며 표시용 평활화 값으로 지표를 계산하지 않는다. ProbPose는 단일 ROI 모델이며 환자 신원 확인 기능이 아니다.

## 실기기 준비

1. Apple에서 main camera access를 승인받은 개발팀과 프로비저닝 프로파일을 사용한다. 본 앱의 기본 Bundle ID는 `dev.supervision.LoFi`이다. 팀원 테스트 앱의 `com.c6.SuperVision`과 다르므로 실제 계정/프로파일에서 본 앱의 권한을 확인한다.
2. 팀원이 실제 Vision Pro에 사용한 유효한 `Enterprise.license`를 `Configuration/Enterprise.license`에 놓는다. 전달받은 테스트 폴더의 파일은 placeholder이므로 사용하지 않는다. 파일은 Git에서 제외되어 있다.
3. `Configuration/Signing.local.example.xcconfig`를 제외된 `Configuration/Signing.local.xcconfig`로 복사하고 `DEVELOPMENT_TEAM`을 설정한다. 승인된 App ID가 다르면 `SV_BUNDLE_IDENTIFIER`를 지정하고, 라이선스가 다른 위치에 있으면 `SV_ENTERPRISE_LICENSE_PATH`를 지정한다. 공유 프로젝트에는 개인 서명 정보를 기록하지 않는다.
4. 빌드 단계가 실제 기기 번들에만 라이선스를 복사한다. 파일이 없으면 빌드는 가능하지만 앱은 카메라 사용 불가를 표시한다. placeholder 파일은 빌드 오류로 거부한다. 런타임에서도 VisionEntitlementServices로 유효성과 mainCameraAccess 승인을 확인한다.
5. 앱에서 환자를 등록·선택하고 측정을 시작한다. 카메라/공간 권한을 허용하고 혼합 공간에서 환자의 전신을 중앙 가이드에 맞춘다.

Apple 안내: [Main camera](https://developer.apple.com/documentation/visionos/accessing-the-main-camera), [Enterprise APIs](https://developer.apple.com/documentation/visionos/building-spatial-experiences-for-business-apps-with-enterprise-apis).

## 보정과 검사

인식 후 ‘측정 준비’에서 앉은 자세를 등록하고 선 자세를 등록한다. 각 보정은 현재 유효한 양측 관절 3프레임을 요구한다. 다시 앉아 앉은 상태가 확정되고 기준 관절 10개 중 8개 이상이 현재 유효하면 시작이 활성화된다. 기준 관절은 머리·골반·양 어깨·양 고관절·양 무릎·양 발목이다. 신뢰도 0.5 이상과 유한한 현재 3D 좌표만 유효하다. 팔꿈치·손목·목·발끝은 80% 분모에 포함하지 않는다. 보정 동작은 검사 시간과 횟수에 포함되지 않는다.

팀원 v7.3의 개인별 knee angle + hip-knee 높이 보정 로직을 JointID 기반으로 이전했다. 실제 소스에는 기존 160도 고정 임계값 횟수 판정을 함께 실행하지 않는다. 5번째 유효 앉음→기립 이벤트에서 자동으로 검사 시계를 정지하고 기록 입력으로 전환한다. 기준 관절이 8개 미만이거나 0.5초 이상 새 입력이 없으면 검사를 일시정지하며 다시 앉아 상태를 확인한 뒤 재개한다. 8개 이상이어도 양쪽 다리 관절이 부족한 프레임에서는 보정·기립 횟수를 확정하지 않는다. 누락된 관절을 이전 좌표로 채우지 않는다. 추적 공간이 재시작되면 보정은 무효이며 ‘대상 다시 선택 · 검사 초기화’로 새 검사를 시작한다.

관절 오버레이와 가이드는 `AnchorEntity(world: identity)` 아래에 함께 연결하여 촬영 시점 ARKit world 좌표를 표시한다. 검색 프레임은 현재 기기 자세의 정면에 배치하며, 인식 후 프레임은 골반(없으면 목 또는 현재 유효 관절 중심)을 기준으로 좌우 대칭 폭과 상하 동일 여백을 사용한다. 한쪽 팔의 끝이나 몸 앞쪽 깊이를 프레임 중심으로 사용하지 않는다.

인식 중부터 현재 유효한 관절점은 개별 표시하고, 연결선은 양 끝이 있을 때만 표시한다. 표시에는 80% 기준을 적용하지 않아 부분 관절도 확인할 수 있으며, 추적 손실·오래된 프레임은 숨긴다. 환자 프레임도 현재 유효한 관절 범위를 사용한다.

기립 후 안정화의 별도 측정은 제공하지 않는다. 결과에는 ‘측정 미제공’을 표시하고 이전 세션과의 안정화 비교도 생략한다. 어깨가 없어 회차 전체에서 체간 기울기를 계산하지 못한 경우도 ‘측정 미제공’으로 표시하고 해당 비교·차트에서 제외한다. 체간 기울기·무릎 각속도 등 기존 계산은 현재 관절과 새 회차 경계를 사용하며 임상적으로 검증된 지표를 뜻하지 않는다.

관절 매핑은 nose→head 표시 기준, 양 어깨 중점→neck, 양 hip 중점→pelvis이다. 중점은 양쪽 현재 관측이 모두 유효할 때 생성하고 낮은 confidence를 따른다. 발끝은 모델에 없어 만들지 않는다. 해부학적 좌우 어깨와 Y-up으로 몸 정면 방향을 구한다.

촬영 uptime은 깊이·회복 검사에, PoseFrame.timestamp는 일시정지를 제외한 검사 시계에 사용한다. 시작/정지 경계의 이전 추론 결과는 버린다. continuityID가 다른 기록 구간 사이에는 관절 재생 보간을 하지 않는다. 엔진 버전·보정 상태·개인별 보정 수치는 세션에 저장하며 새 필드는 모두 선택적이어서 기존 기록을 읽을 수 있다.

## 코드와 자산 출처

팀원이 전달한 `VisionPro_JointMapping_ProbPose_FullFrameAB_v7_4`의 ProbPose 프로젝트를 기준으로 모델 자산과 ProbPoseEstimator, StereoGeometry, JointDisparitySampler, JointDepthConsistencyGate, TargetLock 로직을 이전했다. 관련 소스 고지와 Apple/University of Pittsburgh 라이선스는 Resources/Licenses에 보존한다. 모델 가중치의 상위 프로젝트 출처·배포 조건은 이 샘플 소스 라이선스와 구분하여 관리한다.

모델은 재학습·양자화하지 않았다. 두 추론 worker actor가 각 모델의 동시 접근을 직렬화하고 모델 간 추론은 병렬 실행한다. 카메라 읽기 전용 버퍼는 유효 범위 내에서 복사하며, 추론에는 소유권을 가진 읽기 전용 버퍼만 넘긴다. 작업 취소 후 도착한 결과는 세대 토큰으로 거부한다.

## 검증

`bash check-ui-flow.sh`는 실제 카메라 없이 좌표 매핑, 시간 경계, 160도 미만 보정 기립, 추적 손실/재개, 5회 종료, 저장·재조회·재생, 기존 기록 호환, 대상 고정과 가림 회복을 검사한다. Core에는 ARKit/CoreML/RealityKit 런타임 의존성을 추가하지 않는다. 순수한 런타임 보호 로직만 스크립트 입력에 명시적으로 포함한다.

UI 검사 `testCalibratedLiveContractFlow`는 `SV_UI_TESTS=1`과 `SV_CALIBRATION_TEST=1`이 동시에 설정된 Debug에서만 합성 관절 소스와 임시 실제 형식 저장소를 주입한다. 이는 UI/계약 검사이며 실제 카메라나 모델 정확도 검사가 아니다. `testPartialPoseCalibratedFlow`는 추가 `SV_PARTIAL_POSE_TEST=1`로 머리·한쪽 어깨·목이 누락된 입력(8/10)을 사용해 보정→시작→5회→저장→재생을 검사한다. 일반 Debug·Release는 해당 fixture를 선택하지 않는다.

실기기 확인 항목은 유효 라이선스·권한, 실제 좌표축/거리와 머리 움직임 정합, 손 가림·배경 사람·발목 잘림, 5회 동작과 수동 시간 비교, capture→출력 지연, 장시간 메모리·발열, 창/공간 닫기와 백그라운드 전환이다. 라이선스 파일과 실기기 검증 전에는 이슈의 전체 완료를 선언하지 않는다.


좌표 참고: [ARKit world scene 좌표](https://developer.apple.com/documentation/realitykit/realitycoordinatespace/scene), [world anchor](https://developer.apple.com/documentation/realitykit/anchoringcomponent/target-swift.enum/world(transform:)), [카메라 파라미터](https://developer.apple.com/documentation/arkit/cameraframe/sample/parameters-swift.struct). 실제 좌표 확인 시 중앙·좌우 위치의 사람, 고개 회전/이동, 공간 재열기 및 Crown 재중앙화를 함께 시험한다. 자동 계산 검사만으로 실제 카메라 행렬과 착용자의 시야 정합이 검증되었다고 판단하지 않는다.


## 디버그 프레임 재정렬과 수동 종료

Debug 창의 ‘현재 시야 중앙으로 프레임 재정렬’은 현재 기기 방향과 환자까지의 깊이를 기준으로 표시 프레임을 중앙에 놓는다. ‘환자 기준 프레임으로 복원’으로 되돌린다. 표시 프레임의 보정만 저장하며 원시 관절·인식 범위·검사 계산·관절 기록은 바꾸지 않는다. 유효한 기기 자세가 없으면 재정렬할 수 없고, 공간 추적 손실·새 검사에는 보정을 해제한다. Release에는 디버그 버튼과 보정 상태가 없다.

측정 준비에서 ‘5회에서 자동 종료’를 끄면 5회 기립 뒤에도 직접 종료할 때까지 타이머와 관절 기록을 유지한다. 기립 판정은 목표 5회까지 수집한다. ‘수동 종료 · 결과 보기’는 실행 중 또는 일시정지 상태에서 유효한 관절 기록과 경과 시간이 있을 때 사용할 수 있다. 타이머를 멈추고 현재 완료된 회차·관절 기록을 기기에 저장한 뒤 결과를 바로 표시한다. 자동 종료가 켜져 있어도 5회 전에 수동 종료할 수 있다.

기립 0회로 끝낸 결과는 관절 기록을 재생할 수 있지만 회차 지표와 평균을 제공하지 않는다. 수동 기록에는 실제 완료 횟수 n/5와 ‘수동 종료’를 표시하고, 입력하지 않은 측정 조건은 ‘측정 조건 미입력’으로 표시한다. 수동 종료·부분 회차는 자동 5회 검사의 시간 비교에서 제외한다. 저장이 실패하면 결과 화면으로 이동하지 않고 기록 입력 상태와 오류를 유지한다. 기존 기록 호환을 위해 종료/조건 입력 메타데이터는 선택적 필드다.
