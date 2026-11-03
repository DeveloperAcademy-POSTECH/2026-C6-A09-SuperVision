# Issue #32 Step 3 — Figma 기반 SwiftUI Window UX/UI

검증일: 2026-11-01. 기준 브랜치: `feat/#32-reach-measurement-flow`.
Step 1 `53613e736ef358e194292b0c7f23b57e2a3917b1`, Step 2 `10636ce9ed30283c707b9ae3f84ec3f3b8a4651c` 이후의 독립적인 UI 변경이다. Step 1/2를 수정하거나 합치지 않는다. Push/Merge 및 Step 4는 수행하지 않는다.

## 1. 구현 화면과 변경 파일

- `Native/AppUI/ReachMeasure/ContentView.swift`: 시작, 환측 메타데이터 선택, 머리 기준 고정, 손 확인, 주변 공간/준비, 동작 안내, 측정, 휴식/손 복구, 결과 및 저장 재시도 화면을 같은 Window 구성으로 통일했다. 환측 선택과 무관하게 실제 측정 순서는 왼팔 3개 → 오른팔 3개다. 하단 조작을 고정하고 상세 진단은 접어서 표시한다. 결과의 좌우 선택과 기존 실제 도달 영역 시각화를 유지한다.
- `ReachTheme.swift`: 중앙 제목, 흰색 글자, 회색 캡슐 버튼, 반투명 회색 패널, 여섯 단계 진행 표시 컴포넌트.
- `MovementInstructionVideo.swift`: 안내 영상 재생, 대표 장면 생성, 준비/측정 중 정지 화면, 휴식 시 재생 정지, 재생 실패 대체 안내 및 리소스 해제. 세션/저장 콜백을 호출하지 않는다.
- `Native/Assets/ReachMeasure.xcassets`: Paper/Room/Ink/Muted 네 색상과 Figma 원본 welcome PNG/hand SVG 두 이미지셋. 컴파일된 Assets.car 색상 및 이미지 존재를 검증한다. 기존 MP4 여섯 파일은 수정하지 않았다.
- `Tests/ReachFlowPreview/{PreviewApp.swift,WindowUICases.swift,build_preview.py,run_window_ui.py,README.md}`: 별도 QA 타깃의 상태/동작/미디어/저장 오류 검증과 화면 캡처. 실제 앱 UI를 재사용하며 합성 입력 배너를 표시한다.
- `Tests/ReachMeasureReference/unchanged-sources.json`: 이번 범위의 ReachTheme 해시만 갱신했다. 측정 소스의 동결 해시 및 기존 테스트 기대값은 유지했다.
- 본 보고서와 `REACH-WINDOW-UX-STEP3-EVIDENCE.json`.

## 2. Figma 대응과 남은 차이

기준: https://www.figma.com/design/XFqmpdaKSC7aayQHEtN2zK/개인-작업?node-id=688-875

| Figma 요소 | 적용 결과 | 차이와 이유 |
|---|---|---|
| 시작 화면 688:948 | 중앙 제목, welcome 이미지, 주 버튼 | 기존 데모/기록 조회 진입도 유지 |
| 손 확인 Window 688:994 | 손 SVG, 확인 안내, 준비 상태 | 진단 펼침/종료 등 필수 예외 기능 보존 |
| 동작 안내/측정 688:1021 | 동작 미디어, 제목, 측정 상태와 진행 표시 | 기존 준비 버튼 유지. 미디어 높이는 Window 안에서 190~330pt로 적응하며 필수 조작 공간 확보 |
| 결과 688:1379 | 결과 제목과 좌우 전환 | 디자인의 정적 예시 대신 기존 실제 ReachRegionView 사용. 클라이밍 시작 연결 제외 |
| 색상/타이포그래피 | 중립 회색 유리 패널, 흰색 SF Pro 제목, 캡슐 버튼 | SF Pro/native material 사용. 배경 방/손 합성 이미지를 앱의 가상 환경으로 추가하지 않음 |
| 팔 순서 | 왼팔 → 오른팔 | Figma 순서와 다른 경우에도 확정된 제품 정책 우선 |

실제 Simulator 화면 14장을 캡처하고 주요 화면을 육안 비교했다. 픽셀 단위 자동 일치 테스트 또는 UI 제스처 자동화는 수행하지 않았다. 전체 가상 배경을 어둡게 하는 동작은 추가하지 않았다.

## 3. 영상 정책

안내(calibrating)에서 묵음 영상 재생/반복 및 다시 보기, 준비(preparing)와 측정(measuring)에서 AVAssetImageGenerator가 만든 UIImage 대표 장면을 표시한다. AVPlayer는 정지한다. 휴식 중에도 재생하지 않는다. 화면 이탈 시 관찰자, 생성 작업, player item을 해제한다. 요청 세대 토큰으로 이전 비동기 결과의 덮어쓰기를 차단한다.

대표 시각은 수평/정면 0초, 기존 시상면의 높은 시작 자세를 안내하기 위해 시상면 2.4초다. 정확 시각 허용 오차를 0으로 지정하고 실제 추출 시각을 여섯 파일 모두 검사했다. 시상면 동작 정의는 변경하지 않았다. 미디어 누락/손상은 대체 안내로 표시하며 준비/측정 조건에 관여하지 않는다.

**사용자 지시에 따라 오른팔 영상을 좌우 반전하지 않는다. 기존 왼팔 원본을 포함한 여섯 MP4의 바이트가 HEAD와 동일하다.** 초기 점검에서 왼팔이 정지 영상이라고 판단했던 것은 근사 키프레임 추출에 의한 오판이었다. 정확 프레임으로 다시 확인한 결과 여섯 파일 모두 동작을 포함한다. 잘못된 판단을 근거로 리소스를 교체하지 않았다.

## 4. 로직·저장·공간 보존

ReachSession, ReachGeometry/RoundTripDetector, ReachMeasurementCoordinator, ReachWorkspaceStore, HandTrackingService, ReachUnityRootView 및 Unity 코드는 변경하지 않았다. ContentView의 기존 시작/측정 공간 열기 구현도 유지했다. 여섯 동작 자동 완료와 저장은 기존 콜백을 통해서만 실행된다. 영상 완료 이벤트는 영상 반복에만 사용한다.

Issue #30의 측정 중 raw 기록, 동작별 Checkpoint, 마지막 Final/Workspace 계산, 새 앱 실행 시 새 측정 정책, 실패 시 메모리 보존 및 재시도는 그대로다. raw/workspace/state/current 및 Unity DTO/Reader 스키마 변경이 없다. Full Space + Mixed + SwiftUI Window와 Unity/ARKit 손·머리 추적 및 좌표계 연결을 변경하지 않았다.

## 5. 실행 검증

| 분류 | 검증 | 결과 |
|---|---|---|
| PASS | 실제 SwiftUI 원본 기반 visionOS Simulator Debug 빌드 | arm64 xrsimulator 빌드/실행 성공. 별도 QA 타깃이며 Unity Player 미포함 |
| PASS | 기존 자동 완료 테스트 | 58/58. 정상 왕복, 정지/체류 부족, 추적/머리/환경 손실, 여섯 동작 및 저장 경계 |
| PASS | 새 Window/AVFoundation QA | 51개 검사. 여섯 영상의 재생·정확 포스터·정지·휴식·해제, 누락/손상, 좌우 순서, 수동 완료, 저장 실패·재시도 |
| PASS | 실제 Window 캡처 | 14장. 준비·안내·측정·휴식·추적 누락·최종 저장 실패/재시도 등 |
| PASS | 실제 session.run 데모 경로 + 원본 ContentView 자동 진행 | 왼팔 3/오른팔 3 모두 automaticRoundTrip, 요청 6/쓰기 6/Workspace 계산 1/최종 저장 성공 |
| PASS | #30 데이터 흐름 회귀 | check_reach_data_flow.py 10개 시나리오 그룹 통과 |
| PASS | 상태/계산 회귀 | check_reach_parity.py 상태 흐름 및 1474 geometry/freshness/result 검사 통과 |
| PASS | 컴파일된 에셋/소스 검증 | 6개 색상 값/2개 이미지, Swift·리소스 해시 일치, 주요 측정 소스와 6개 MP4 변경 없음 |
| NOT TESTED | 실제 Vision Pro | 아래 체크리스트 |

저장 실패 QA는 기존 Store hook으로 쓰기 오류를 주입했다. 최종 실패 시 결과 미저장/메모리 유지/초기화 차단, 재시도 중 saving, 실제 성공 후 saved, 동일 attempt/raw 수 및 추가 Workspace 계산 없음까지 검사했다. 이 검사는 실제 저장 공간 부족을 기기에서 재현한 것이 아니다.

재현 방법은 Tests/ReachFlowPreview/README.md의 기존 빌드/자동 검사와 새 run_window_ui.py 절차를 사용한다. 빌드의 기존 SDK sysroot/target 경고는 있으나 오류 없이 종료했다. 기기용 Unity export/Xcode 전체 앱 재빌드는 이번 Step 3에서 실행하지 않았다.

## 6. 검증 자료

저장소 밖 실측 자료 폴더: `/Users/ds/Documents/ChatGPT/C6(클라이밍)/Reach32-Step3-2026-11-01`.
- `flow/reach-flow-simulator.mp4`: 실제 QA 앱 실행 녹화. 합성 손/머리 입력이며 실제 Vision Pro 측정이 아니다.
- `flow/preview-result.json`, `flow/preview-trace.json`, `flow/final-result.png`.
- `ui/*.png` 14장, `ui/ui-result.json`, `ui/screens.json`, `ui/preview-trace.json`.
- `automatic/automatic-cases.json`, `data.log`, `parity.log`, `simulator-build.log`, `source-manifest.json`.

빌드 산출물/녹화/임시 폴더는 커밋에 포함하지 않는다. Evidence JSON에는 결과와 소스 해시를 포함한다. 기존 미추적 Window 분석 문서 2개도 제외한다.

## 7. Vision Pro 추가 확인 (모두 NOT TESTED)

1. 실제 물리 배경에 따른 Window 대비, 글자 크기, 거리, 스크롤/고정 하단 조작 접근성.
2. Mixed Full Space 진입/종료와 Window 동시 표시, 권한 승인 후 공급자 시작, 실제 손·머리 센서 업데이트.
3. 고정 출발점/복귀 영역의 실제 깊이와 Window 가림, 실제 왕복 자동 완료·추적 누락 복구.
4. 원본 여섯 영상의 자세와 현재 동작 안내 정합성, 환자에게 혼동이 없는지, 실제 착용 중 어지러움.
5. 앱 생명주기 변화, 실제 저장 공간 부족과 실패 재시도, 정상 6동작 Final 및 Unity 전달.

Simulator의 합성 손/환경 입력은 위 항목의 통과 근거가 아니다.

## 8. Step 4로 남긴 작업

매 동작 준비 버튼은 이번 단계에서 유지했다. 자동 준비·출발점 확정과 시상면 '팔 올리기 → 내리기' 정의 변경은 Step 4에서 별도 설계/테스트한다. 그때 영상 대표 시각 및 안내 문구도 새 정의와 함께 검토해야 한다. 이번 단계는 해당 규칙을 구현하지 않았다.
