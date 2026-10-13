# 검증 안내

## 개발 환경

Xcode 27, visionOS 27.0 Simulator에서 검증합니다. 앱의 최소 배포 설정은 visionOS 2.0이며 해당 버전·실기기 동작은 별도 확인이 필요합니다. 시뮬레이터 검증이 실제 환자 모델·임상 지표의 정확도를 보장하지 않습니다.

## 순수 로직 검사

저장소 루트에서 `bash check-ui-flow.sh`를 실행합니다. 별도 모델 파일이나 카메라가 필요하지 않습니다.

- 환자 등록·기록 저장 오류 시 상태 보존, 데이터 모드 전환 격리.
- 합성 관찰 상태를 통한 기존 화면의 업데이트 전달.
- 환자 식별·역순 관절 프레임 거부·0.5초 신선도.
- 인식 dwell·환자 고정 가이드·시야 경고 및 표시 생명주기.
- 관절 기반 5회 판정·지표·저장·보간·기록 초기화 독립성.
- 벤치 팔 지지 324 조합·고정 팔 길이·접촉/손 떼기 연속성.
- 타이머·일시정지·재개·자동 완료·기록·소스 전환·창 복구 상태.

소스는 `Tests/Logic`, 진입점은 ClinicalFlowChecks입니다. SwiftUI·RealityKit·모델 런타임과 분리해 실행합니다.

## UI 검사

Xcode에서 SuperVision scheme의 Product → Test로 실행합니다. 테스트별 범위는 `Tests/UITests/SuperVisionUITests.swift`에 있습니다.

리팩토링 후 관련 회귀 검사는 다음 네 시나리오를 실행했습니다 (2026-10-12, 4개 통과·실패 0개).

- `testAddPatientAndSearch`: 환자 등록·검색.
- `testAutomaticPatientSimulation`: 인식·5회 자동 측정·조건 입력·저장·결과 재생/시점/회차·재측정.
- `testManualMeasurementFlow`: 수동 신호 기반 측정·기록 흐름.
- `testClosedMainWindowCanRecoverDuringMeasurement`: 검사 중 창 닫기·복구·일시정지.

같은 변경에서 순수 로직 검사 전체, Debug 테스트 빌드 및 Release 시뮬레이터 빌드가 통과했습니다. 이전 검증의 벤치 UI·직접 공간 입력 결과와 이번 네 UI 검사 결과는 구분합니다.

## 직접 확인할 입력

visionOS UI 자동화는 RealityKit의 실제 핀치 좌표 입력을 충분히 검증하지 못합니다. 아래 항목은 직접 확인하고 PR에 결과를 적습니다.

1. 인식 전 머리를 돌리면 검색 가이드가 시야 중앙을 따라오는지.
2. 인식 후 머리를 돌려도 프레임은 환자에게 남으며 경고가 변하는지.
3. 조건 입력부터 프레임·관절이 숨겨지고 환자 더미는 유지되는지.
4. 결과에서 잡아서 회전·두 손 확대가 자연스러운지.
5. 창 이동·닫기·복구, 더미 핀치 이동·범위 제한·톱니바퀴 추종.
6. 벤치 팔 지지·기립 시 손 떼기·착석 시 재접촉.

기존 UI 실행에는 SwiftUI SceneStorage 경고가 남아 있습니다. 현재 빌드와 위 관련 검사는 통과했습니다.

`.build`, `.build-release`, `test-results`, xcresult·개인 캡처는 공유하지 않습니다. PR에는 재현 방법과 실제 검증 요약을 기록합니다.

## 앱 이전 범위 정리 후 검증 (2026-10-12)

앱과 무관한 영상 추적 실험 도구를 제거한 후 순수 로직 검사 전체, Debug·Release 시뮬레이터 빌드, `testDummySettingsAreDiscoverableAndDismissible` UI 검사가 통과했습니다. 시뮬레이터 더미·설정 진입 및 닫기 흐름을 유지합니다.
