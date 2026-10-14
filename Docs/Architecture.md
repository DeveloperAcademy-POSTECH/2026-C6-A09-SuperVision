# 앱 구조와 연결 계약

## 관절 데이터 경로

`PoseTrackingSource → ClinicalStore → PoseAssessment / PoseRecording → 공간 오버레이 / 결과 플레이어`

더미는 실제 모델과 동일한 PoseFrame을 전달합니다. 모델은 환자 ID, 검사 시계의 초, Y-up 월드 미터 좌표, 환자 기준 좌우, 신뢰도, 추적 상태, 몸 정면 방향을 제공해야 합니다. 카메라 좌표를 월드로 바꾸는 책임은 모델 어댑터에 있습니다. 일시정지 시간은 검사 시계에서 제외합니다. 공통 reducer는 오래된 환자/측정 콜백과 역순 시간을 거부합니다.

- `Core/PoseTracking/PoseTracking.swift`: 관절 데이터와 모델 입력 계약.
- `Core/PoseTracking/PatientTrackingSession.swift`: 환자/시간 검증, 최근 관절과 신선도, 인식 dwell 및 시야 상태.
- `Core/PoseTracking/PatientGuide.swift`: 가이드 범위·환자 프레임·경고 히스테리시스.
- `Core/PoseTracking/PoseRecording.swift`: 저장 프레임 보간·정규화·고정 재생 범위.
- `Core/Measurement/PoseAssessment.swift`: 관절 기반 5회 판정·지표 계산. 실제 소스는 `STSPostureDetector`의 개인별 보정을 사용하고 더미는 기존 판정을 유지합니다.
- `Core/Measurement/MeasurementRun.swift`: 한 검사의 횟수·시간·지표·프레임 누적, 재생용 기록 생성.
- `Core/Data/ClinicalRecords.swift`: 환자 검증·조회·저장, 저장 성공 후에만 상태 반영, 모드 변경 시 이전 데이터 제거.
- `Core/Data/ClinicalData.swift`: `AnalysisSource`/`ClinicalRepository` 계약. App 구성은 `LiveServiceFactory`의 ProbPose 소스와 `LocalClinicalRepository`를 주입하며 미지원 환경은 `UnconnectedServices`로 사용 불가를 명시합니다.
- `App/ClinicalStore.swift`: 구성 객체를 연결하고 화면·검사 단계·타이머·소스 콜백 수명을 조정합니다. 기존 UI 읽기/명령 API는 유지하므로 추적·저장 내부 변경이 모든 화면 수정으로 번지지 않습니다.
- `DesignSystem/ClinicalComponents.swift`: 공통 흰 판·서체·버튼·입력 구성.
- `DummyPoseKinematics.swift`, `PatientSimulation.swift`: Debug 더미의 몸체와 관절 데이터를 같은 계산으로 생성합니다. 주기로 횟수를 직접 만들지 않습니다.
- `PoseVisualization.swift`: 더미와 실제 소스가 공유하는 관절·프레임 렌더러. 실제 오버레이는 ARKit world 원점 anchor 아래에 관절과 가이드를 함께 배치합니다.
- `PoseReplayPlayer.swift`: 저장 프레임의 재생/탐색, 회차 범위, 시점 메뉴, 직접 회전/확대. 기록 전체의 고정 중심을 사용해 재생 중 화면이 출렁이지 않게 합니다.
- `Core/Replay/PoseReplaySession.swift`: 작은 플레이어와 공간 재생이 공유하는 시계·회차·기록 범위. 결과 또는 세션이 닫히면 공간 재생을 정리합니다.
- `Core/Replay/ReplayPlacement.swift`: 전체 기록의 1:1 몸체 범위를 계산하고 바닥·환자 투영·장애물·이동 반경에 맞는 위치를 고릅니다. Debug 더미와 실제 모델의 신체 범위를 같은 입력 계약으로 받습니다.
- `Spatial/SpatialTrackingRuntime.swift`: 공간 호스트 하나의 월드 추적과 바닥 감지를 관리합니다. 시뮬레이터에서는 알려진 바닥을 사용하며, 실기기에서는 권한을 받은 뒤 평면 정보를 제공합니다.
- `Features/Results/LifeSizeReplayView.swift`: 기존 혼합 공간에 저장된 관절 재생을 미터 크기로 놓고, 몸체 바깥에 패널을 붙입니다. 환자 범위 또는 추적이 불확실하면 표시를 부드럽게 숨기고 재생을 멈춥니다.

## 가이드 생명주기

- `detecting / failed`: 머리 방향 중앙의 검색 가이드 + 현재 유효한 부분 관절점·연결선.
- `detected / ready / running / stopped` 중 미완료 검사: 환자의 월드 좌표와 몸 크기를 감싸는 프레임 + 관절점·연결선.
- `recording / finished`, 5회 완료, 결과 및 다른 화면: 추적 표시 숨김. 공간의 Debug 더미는 별도로 유지합니다.

검색 프레임은 현재 기기 자세의 정면에 놓입니다. 환자 프레임은 몸통 중심에 좌우 대칭 폭·상하 동일 여백으로 놓아 한쪽 팔을 뻗거나 몸을 돌려도 중심이 옆으로 이동하지 않게 합니다. 머리 방향이 바뀌어도 환자 프레임의 월드 좌표는 바뀌지 않습니다. 시야 중심과의 거리로 경고 색/안내를 갱신하고, 0.18초 dwell 및 진입/복원 임계값 차이로 경계 깜빡임을 줄입니다. 관절 표시와 측정 준비를 구분합니다. 표시에는 현재 유효한 한 점 이상과 0.5초 미만 신선도를 요구하며, 측정 시작·지속에는 기준 관절 10개 중 8개 이상을 요구합니다. 기립 판정은 별도로 양쪽 다리 관측을 확인합니다. 추적 손실에는 관절을 숨기고 마지막 환자 프레임을 빨갛게 표시합니다. 기기 추적 자체가 없으면 올바른 배치를 알 수 없어 오버레이를 숨깁니다.

## 창과 Debug 공간

명단·상세·등록·측정·기록·결과·디버그는 일반 visionOS 창입니다. 흰 판 디자인과 시스템 핸들·닫기를 유지합니다. 더미에 붙는 attachment는 작은 톱니바퀴와 상세 설정뿐입니다.

가림 방지는 신체 메시 투영·깊이·겹침 면적으로 판정합니다. 벤치나 핀치 충돌 영역은 신체 가림 범위에 포함하지 않습니다. 콘텐츠만 부드럽게 반투명해지고 시스템 핸들과 입력은 유지합니다. 실제 환자 가림 범위 추정은 모델 연결 시 추가해야 합니다.

결과의 실제 크기 재생은 별도 볼륨 창이 아니라 같은 혼합 공간의 바닥 엔티티입니다. 기록 전체의 관절 좌표로 잡은 몸체 범위와 옆 조작 패널을 바닥 평면에 함께 배치합니다. 시작 시 환자 몸체와 투영 시야를 피하고, 이동 중에도 바닥 접촉·1.5~3.5m 범위·감지된 장애물·환자 가림을 다시 검사합니다. 공간 추적이나 바닥이 불확실하면 배치하지 않습니다. 환자 이동 등으로 겹치면 투명도를 천천히 낮추고 재생을 일시정지합니다. 실제 환자 판단에 쓸 모델의 신체 범위와 추적 신뢰도는 별도 어댑터에서 제공해야 합니다.

Debug 더미는 폭 1.2m·높이 0.48m 벤치를 사용합니다. 손바닥 접촉, 고정 팔 길이, 뒤쪽/바깥쪽 팔꿈치 방향과 연속 손 떼기/재접촉을 계산합니다. 골반/몸통 자세를 조절해도 발은 바닥에 남습니다.

## 배포 전 남은 작업

실제 카메라/추론 어댑터와 기기 내 환자 저장소를 연결했습니다. ProbPose 보정·권한·실행 구성은 [통합 안내](ProbPoseIntegration.md)를 참고합니다. 유효한 라이선스·서명, 실기기 정합·성능 검증, 서버 인증·보관 정책, 필요 시 RGB 기록, 정식 아이콘과 지표의 임상 검증은 남아 있습니다. 로컬 자동 검사와 빌드는 실기기 또는 제품 배포 완료를 의미하지 않습니다.

## 소스 배치

앱 진입·공통 상태는 `SuperVision/App`, 화면은 `Features/Patients`, `Features/Measurement`, `Features/Results`에 둡니다. 관절 계약·계산은 `Core/PoseTracking`, 데이터 모델은 `Core/Models`, 저장 계약은 `Core/Data`, 공용 공간 렌더러는 `Spatial`에 둡니다. Debug 더미 소스는 앱 폴더 밖 `DebugTools/PatientSimulation`에 모으고 Release 제외 조건을 유지합니다. 구체적인 파일 추가 방법과 검증은 [협업 안내](../CONTRIBUTING.md)를 참고합니다.

## 책임과 의존성

각 폴더는 팀원 소유권을 지정하지 않습니다. Core는 SwiftUI·RealityKit·구체 추론 엔진을 가져오지 않습니다. App이 모델 소스와 저장소를 주입하고 UI/공간 뷰가 읽는 상태를 제공합니다. Infrastructure에 실제 어댑터를 추가하고 DebugTools의 더미를 대체할 수 있으며 Core의 검사 계산은 유지합니다.

ClinicalRecords·MeasurementRun·PatientTrackingSession은 독립 관찰 상태를 가지며 ClinicalStore가 합성합니다. 기존 화면이 읽는 계산 프로퍼티도 내부 상태 변경을 관찰합니다. 저장 오류에는 화면용 배열이 변경되지 않고, 추적 입력에는 환자 식별·역순 시간·신선도 검사가 적용됩니다. 검사 초기화는 기록 값을 복사해 저장한 결과를 지우지 않습니다.

공통 API를 바꿀 때만 조정 파일을 함께 수정합니다. 소스 연결·타이머·창 수명·Debug 모드 선택은 아직 ClinicalStore의 조정 책임이며, 파일 충돌을 완전히 없애거나 패키지 수준 접근을 강제하는 구조는 아닙니다.

## 모델을 연결할 때

1. `PoseTrackingSource`를 구현하는 어댑터를 Infrastructure에 추가합니다. 카메라 입력·모델 런타임은 그 어댑터 내부에 둡니다.
2. 학습 코드·데이터셋은 앱에 필요한 추론 자산과 구분합니다. 모델 자산의 Git LFS/다운로드 방식은 크기와 팀 배포 정책을 확인한 뒤 결정합니다.
3. 월드 미터 좌표로 변환한 PoseFrame을 main actor 콜백으로 전달합니다. 시간은 일시정지를 제외한 검사 시계에 맞춥니다. 추적 소스의 시간 변환 방법은 어댑터에서 명시해야 합니다.
4. App 구성 지점에 소스를 주입하고 `Tests/Logic`에서 좌표·추적 손실·시간 계약을, UI 테스트에서 측정 흐름을 확인합니다.

## 앱 내부 언어

`Core/Localization/AppLanguage`가 한국어 기본값과 명시적 선택을 저장합니다. MainActor에서만 변경하며 검사 상태·저장소를 초기화하지 않습니다. `Resources/ko.lproj/App.strings`, `en.lproj/App.strings`가 공통 리소스입니다.

- 새 UI 문구는 `L("한국어 원문")`으로 표시하고 양쪽 문자열 테이블에 추가합니다. 보간 값은 번역하지 않으므로 이름·사용자 입력을 유지합니다.
- `T`는 기존 앱 생성 상태/옵션의 표시를 번역합니다. 환자 이름·임상 메모·사용자 코멘트에는 적용하지 않습니다.
- Codable enum rawValue와 accessibilityIdentifier는 언어 전환 시 변경하지 않습니다. 한국어 값으로 저장한 기존 기록도 그대로 읽습니다.
- 앱의 locale을 각 창·공간 뷰에 전달하지만 OS 메뉴·권한 UI의 언어를 강제하지 않습니다.


## 표시 프레임 보정·수동 측정 종료

디버그 프레임 재정렬은 PatientGuideAdjustment에 현재 시야를 기준으로 한 표시 이동/회전만 저장합니다. ClinicalStore는 기기 자세 신선도와 검사 생명주기를 관리하며, 공간 렌더러는 변경 revision에 프레임을 즉시 재배치합니다. 실제 관절 데이터와 측정 판정은 보정하지 않습니다.

자동 종료 여부는 검사별로 설정하며 기본값은 5회 자동 종료입니다. 수동 종료는 현재 회차 지표와 관절 기록을 ClinicalRepository에 저장한 다음 결과로 이동합니다. 빈 회차·미입력 조건은 별도로 표시하고, 저장 실패 시 저장된 결과로 간주하지 않습니다. 자동 5회 흐름의 조건 입력·저장 단계는 유지합니다.
