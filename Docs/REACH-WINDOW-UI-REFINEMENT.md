# Issue #32 Step 3 — 측정 Window 정보 밀도·레이아웃 개선

2026-11-01. 기준 `feat/#32-reach-measurement-flow`, HEAD `e17e057625de719be1d53557b3c0fe49ced98e4a`.
이번 변경은 구현·검증까지만 수행했다. Commit/Push/Merge를 하지 않으며 Step 4는 시작하지 않았다.

## 변경 파일과 구현

| 파일 | 변경 |
|---|---|
| Native/AppUI/ReachMeasure/ContentView.swift | 안내·준비·측정 공통 레이아웃, 실제 동작을 설명하는 상단 26pt 두 줄 문장, 큰 미디어, 간결한 상태, 접힌 진단/보조 조작 |
| Native/AppUI/ReachMeasure/MovementInstructionVideo.swift | ReachMovementLayout으로 공통 크기 계산, 원본 16:9 fit, 영상/정지 이미지 동일 영역, 안내 플레이어의 큰 기본 컨트롤 제거, 다시 보기 유지 |
| Native/AppUI/ReachMeasure/ReachTheme.swift | 44pt 이상 보조 버튼 스타일 추가 |
| Tests/ReachFlowPreview/PreviewApp.swift | 실제 앱과 동일한 880×750 Window, 테스트 전용 ornament 배너, QA 레이아웃 관찰 저장 |
| Tests/ReachFlowPreview/WindowUICases.swift | 여섯 동작별 안내/준비/측정 캡처와 동일 좌표·비율·휴식 접근성 검사 |
| Tests/ReachFlowPreview/build_preview.py | 임시 QA 컴파일 복사본에만 읽기 전용 geometry probe 삽입 |
| Tests/ReachFlowPreview/run_window_ui.py | 30개 화면 캡처와 ui-layout.json 수집 |
| Tests/ReachFlowPreview/README.md | 재현 절차·검증 범위 갱신 |
| Tests/ReachMeasureReference/unchanged-sources.json | 허용된 UI Theme 해시만 갱신, 측정 소스 동결/테스트 기대값 유지 |
| Docs/REACH-WINDOW-UI-REFINEMENT.md / -EVIDENCE.json | 본 보고서 및 소스 해시/검증 결과 |

## Figma와 같은 단계 비교

기준: [Figma 수평면 측정](https://www.figma.com/design/XFqmpdaKSC7aayQHEtN2zK/개인-작업?node-id=688-1021).

- 이전 Step 3는 영상 높이 최대 330pt, 별도 제목/상세 안내/상태/진단/여러 조작이 세로로 쌓였다. QA Window도 실제 앱의 880×750 대신 880×900이었다.
- 수정 후 실제 기본 크기 880×750에서 영상은 **800×450pt**이며 원본 1920×1080과 같은 16:9다. 이미지 scaledToFit, AVPlayerLayer.resizeAspect로 전체 프레임을 보존한다. 포스터와 동작 중 손이 화면 경계에서 잘리는지 실제 캡처로 확인했다. 원본 영상 안에 이미 포함된 구도는 변경하지 않는다.
- Figma Window는 820×720, 미디어 슬롯 약 760×435(1658:949)다. 앱은 원본 동영상의 16:9를 우선하여 약간 다른 슬롯 비율을 사용한다. Window 대비 영상 높이 비중은 시안 약 60%, 앱 60%로 유사하다. 폰트는 기존 SF Pro/회색 토큰을 재사용하며 동작 안내를 26pt 굵은 두 줄로 강조한다.
- 정상 안내/준비/측정에서 미디어 `(x:40,y:126,w:800,h:450)`, 제목 `(12,40,856,76)`, 상태 `(12,586,856,62)`, 보조 조작 `(20,694,840,44)`가 여섯 동작 모두 동일했다. 좌표는 Window 내부 pt다. 정상 Checkpoint 상태가 표시되어도 영역이 이동하지 않는다. 저장 실패는 기존 오류 상세/재시도 접근성을 위해 하단을 확장할 수 있다.
- Figma에는 없는 필수 기능은 보존했다. 휴식/계속은 하단에 항상 보이고, 준비 및 출발점 재설정은 해당 기존 단계에서 표시된다. 측정 중 수동 완료/종료와 진단은 '더 보기'에서 접근한다. 수동 완료는 기존대로 휴식 중 비활성화된다. 재설정 가능 단계/조건은 바꾸지 않았다.
- 측정 단계는 작은 상단 표시, 저장 상태는 하단 보조 안내로 유지한다. 손 누락·휴식·환경 경고·출발 영역 복귀 안내는 미디어 아래 간결한 상태로 표시한다. 진단/기록 수는 평소 숨기며 요청하면 팝오버로 표시한다.
- QA 배너는 Tests/ReachFlowPreview의 ornament에만 존재한다. production ContentView에는 QA 배너나 geometry probe가 없다. 임시 컴파일 복사본에만 probe를 주입한다.

## 안내 문구와 기존 동작 정의

- 수평: 팔을 몸 앞에서 좌우로 크게 움직인 뒤, 같은 길로 출발 영역 복귀.
- 정면 호: 팔을 위로 가능한 만큼 큰 호로 움직인 뒤, 같은 길로 복귀.
- 시상면: 높은 곳에서 정면 아래로 내린 뒤 다시 올려 복귀. **기존 정의를 유지하며 '올리기 → 내리기'로 바꾸지 않았다.**

안내에서는 원본 영상 재생, 준비/측정에서는 같은 대표 UIImage, 휴식에서는 재생 정지 정책을 유지했다. 여섯 원본 MP4의 바이트가 HEAD와 같으며 좌우 반전하지 않는다. 영상 다시 보기는 작은 오버레이로 유지하고 큰 타임라인/건너뛰기 등 기본 컨트롤은 제거했다. 미디어 누락/손상은 같은 슬롯에서 대체 안내를 보여주며 측정을 막지 않는다.

## 검증 결과

| 분류 | 항목 | 결과 |
|---|---|---|
| PASS | 실제 SwiftUI 원본의 visionOS Simulator 빌드/실행 | arm64 xrsimulator, 별도 QA 앱. Unity Player 미포함 |
| PASS | 기존+추가 UI 검사 | 99개: 기존 51개, 6개 원본 영상 비율 검사, 42개 레이아웃·비율·접근성 크기 검사 |
| PASS | 실제 화면 캡처 | 30장. 여섯 동작별 안내/준비/측정 18장과 시작·환측·기준·추적 누락·휴식·저장 오류/재시도 등 |
| PASS | 기존 자동 완료 회귀 | 58/58 |
| PASS | #30 저장/기록 회귀 | check_reach_data_flow.py 10개 그룹 |
| PASS | 기존 상태/계산 회귀 | check_reach_parity.py 상태 흐름 및 1474개 계산/신선도/결과 검사 |
| PASS | 실제 SwiftUI 데모의 여섯 동작 자동 진행 | 왼팔 3 → 오른팔 3, 모두 automaticRoundTrip, 저장 요청/쓰기 6회, Workspace 계산 1회, 최종 저장 성공 |
| PASS | 미디어 실패·추적 누락·휴식·수동 완료·Final 실패/재시도 | 기존 실제 상태/저장 객체 사용. 데이터 유지 및 재시도 후 추가 계산 없음 |
| PASS | 소스/리소스 보존 | 측정/저장/추적/Unity Bridge 소스 및 MP4 바이트 unchanged, Assets.car/manifest 검증 |
| NOT TESTED | 실제 Vision Pro 손 추적·권한·Mixed 실행·UI 제스처 | Simulator 결과로 대체하지 않음 |
| NOT TESTED | 전체 Unity Player export/기기용 빌드 | 이번 UI 작업에서 실행하지 않음 |

UI 검사는 실제 ContentView 및 실제 모델 동작과 렌더링 geometry를 사용한다. 메뉴를 눈/핀치로 여는 자동 UI 제스처 검사는 수행하지 않았다. 휴식 44pt 타깃이 하단에 있고 스크롤 없이 보이는 것은 실제 geometry/캡처로 검사했다. 실제 착용 중 접근성은 실기기 확인이 필요하다. 빌드에 기존 sysroot/target 경고는 있으나 오류 없이 성공했다.

## 실제 비교 자료와 재현

원본 자료 폴더: `/Users/ds/Documents/ChatGPT/C6(클라이밍)/Reach32-Window-Refinement-2026-11-01`.

- `comparison.html`: Figma 수평면 측정과 수정된 실제 SwiftUI 캡처를 나란히 비교한다. 여섯 동작의 안내/준비/측정 선택 가능. Figma 참고 화면은 수평면 측정 한 장임을 명시했다. PNG 원본을 편집하지 않고 SVG viewport로 Window 부분만 표시한다.
- `ui/*.png`: QA 배너를 포함한 실제 Simulator 원본 30장.
- `ui/ui-layout.json`, `ui/ui-result.json`, `ui/screens.json`.
- `flow/reach-flow-simulator.mp4`: 실제 QA 앱 실행 녹화, 합성 입력. 별도 모형 애니메이션이나 실제 Vision Pro 녹화가 아니다.
- `flow/preview-result.json`, `flow/preview-trace.json`, `automatic/automatic-cases.json`, `source-manifest.json`, 빌드/회귀 로그.

재현: Tests/ReachFlowPreview/README.md의 build_preview.py → run_window_ui.py 및 run_preview.py 절차. 임시 빌드/녹화/캡처는 저장소 밖에 두었다.

## 유지 범위와 실기기 확인

ReachSession, RoundTripDetector/ReachGeometry, Coordinator, Store, HandTrackingService, ReachUnityRootView와 Unity 코드는 변경하지 않았다. Full Space + Mixed + SwiftUI Window, 왼팔→오른팔 6동작, 자동/수동 완료·추적 누락·휴식·재시도 및 #30 raw/Checkpoint/Final JSON 정책/인터페이스가 동일하다. 영상/UI는 별도로 완료나 저장 콜백을 호출하지 않는다. Swift 원본은 기존 export 후처리가 복사하는 위치에서 수정했다.

실제 Vision Pro에서는 Window 거리/크기별 읽기 쉬움, 눈/핀치로 휴식/더 보기/수동 완료/종료/진단·재시도 접근, 가상 출발 영역과 Window의 가림, 추적/권한, 영상 안내 이해도와 어지러움을 확인해야 한다. 모두 **NOT TESTED**다. 자동 준비와 시상면 정의 변경은 구현하지 않았다.

기존 미추적 Window 분석 문서 2개를 보존했다. HEAD는 작업 시작 시점과 동일하며 Commit/Push/Merge하지 않았다.
