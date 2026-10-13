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

## 앱 언어 전환 (2026-10-13)

- LanguageChecks: 한국어 기본값, 설정 보존, 관찰 상태 변경, 값 보간·상태 번역, 기존 한국어 저장 enum 호환성 검사.
- 언어 전환을 독립 분리한 브랜치에서 순수 로직 전체, Debug·Release 시뮬레이터 빌드, 영어 결과·시점 메뉴·재실행 언어 유지 및 측정 중 언어 전환 UI 두 시나리오가 통과했습니다.
- 직접 확인: Debug의 English 선택 → 환자·측정·결과·더미 설정 표시 확인 → 앱 재실행 → 한국어 복귀. 이름·메모·코멘트는 번역하지 않습니다.


## ProbPose 통합 — 2026-10-13, 이슈 #9

- 순수 로직 전체 통과: 관절 매핑/중점 confidence, capture와 검사 시계 분리, 정지/재개 구간의 재생 보간 차단, 160도 미만 개인 보정 기립 5회, 추적 손실/재개, 실제 저장·재조회·재생, 기존 기록 호환, 합성/실제 저장 격리.
- 이전된 TargetLock/Depth Gate 회귀 통과: 장기 가림 뒤 전경 깊이 거부, 중단된 회복 연속 프레임, 불가능한 인접 관절 거리, 다른 깊이 대상 거부, 장기 손실 뒤 명시적 재선택.
- 공간 닫힘/백그라운드 시 사용 불가 전환과 새 인식 재시작을 순수 로직으로 확인. 실제 공간 입력은 아래 실기기 항목과 구분.
- Xcode 27 / visionOS 27 Simulator: Debug 테스트 빌드 및 Release 빌드 성공. 기기 SDK Debug/Release도 CODE_SIGNING_ALLOWED=NO로 빌드 성공. 서명·설치·실제 카메라 실행 성공을 뜻하지 않음.
- UI 최초 묶음 `testAutomaticPatientSimulation`, `testCalibratedLiveContractFlow` 2개 모두 통과. 보정 화면 높이 조정 후 보정 시나리오 단독 재검사도 통과. 테스트 전용 합성 관절 입력을 사용하며 실제 모델 성능 검사와 구분.
- 라이선스 복사 스크립트: 기기용 placeholder 거부, 시뮬레이터 번들에 라이선스를 넣지 않는 동작 확인.
- 기기 빌드의 라이선스 미설정 경고는 예상한 제한. AppIntents 의존성 부재 메시지와 기존 SceneStorage 관련 시뮬레이터 런타임 경고가 있으며, 이번 검사에서 테스트 실패는 없음. 모델 추론/버퍼의 Swift 동시성 경고는 worker actor와 읽기 전용 소유 버퍼 경계로 해소.

유효 라이선스와 실기기 서명은 팀원이 자신의 컴퓨터에서 설정한다. 실기기 좌표 정합·머리 움직임·손 가림·배경 사람·발목 잘림·실제 반복/시간 비교·지연/메모리/발열 검증은 미실행이다. 안내는 `Docs/ProbPoseIntegration.md`를 참고한다.

최신 develop의 언어 전환 변경을 반영한 뒤 Xcode 실행 설정·타깃 참조 충돌을 수정했습니다. 이후 순수 로직 전체, 기기/시뮬레이터 Debug·Release 빌드가 재통과했습니다. UI 최종 묶음은 `testAutomaticPatientSimulation`, `testCalibratedLiveContractFlow`, `testEnglishCalibrationPreparation` 세 시나리오가 모두 통과했습니다(3 tests, 0 failures).
