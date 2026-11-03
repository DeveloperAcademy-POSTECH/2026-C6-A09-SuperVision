# Issue #69: 환측 전용 프로토콜

신규 측정은 raw.json/workspace.json의 `schemaVersion: 2`,
`measurementProtocol: "affected-three-plane-v1"`으로 식별한다.
`affectedSide`의 horizontalSweep → frontalArc → sagittalArc 세 동작이 완료되면
최종 결과를 한 번 계산하고 저장한다. 첫 두 동작은 기존 checkpoint 정책을 따른다.
수동 종료·재측정·일시정지·손 추적·좌표·동작 계산 규칙은 유지한다.

식별자가 없는 schemaVersion 1은 기존 양팔 프로토콜이다. v1 JSON은 변환하거나
덮어쓰지 않고 읽으며, 기존 revision/previousRevision/hash 검증과 복구를 사용한다.
원시 기록·결과·sidecar는 같은 revision에 저장한다. 저장 경로
`ReachMeasurements/v1`은 데이터 검색 호환성을 위해 유지한다(파일 스키마 버전과 별개).

두 팔의 슬롯과 기존 필드 형식은 유지한다. 신규 프로토콜의 건측 슬롯은
notStarted, 빈 observations/events/completionReasons, report/workspace/assumedRegion/
boundaryModel 없음이다. 건측 데이터를 생성하거나 완료로 표시하지 않는다.
Swift 및 Unity Reader는 지원하지 않는 버전/프로토콜 조합, 건측 데이터 혼입,
완료에 필요한 동작 누락을 거부한다. 결과 UI는 보고서가 있는 팔만 선택할 수 있다.

향후 건측 리치는 독립 프로토콜/attempt로 저장하고 환측 attempt와의 명시적 참조를
추가하는 방향을 권장한다. 현재 환측 attempt에 건측 결과를 끼워 넣지 않는다.
이번 작업은 건측 측정, 공 자동 이동, 영상 제거, 새로운 시작/복귀 규칙,
Unity 공간 진행 UI 또는 사운드를 구현하지 않는다.

Unity ReachWorkspaceReader는 v1/v2를 모두 읽는다. ReachBoundaryStore는 같은
arms/affectedSide/boundaryModel 필드를 소비하므로 신규 결과에도 기존 선택 방식을
사용한다. Reader 단독은 current.json/state.json 거래 무결성을 보장하지 않으며,
파일 쌍의 신뢰성·복구는 기존 Native store 검증 경로에 의존한다.

실기기 손 추적·권한·공간 정합·Unity 렌더링·환측 안내 사용성은 Vision Pro에서
별도 확인해야 한다. 합성 입력 테스트와 QA 앱 컴파일로 이를 검증할 수 없다.
