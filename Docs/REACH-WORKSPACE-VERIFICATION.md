# 양팔 ReachMeasure 구현·검증 기록 — 2026-10-29

최신 산출물: `Builds/ReachMeasure-AssumedRegion-20261029-Verified/Unity-VisionOS.xcodeproj`. 최대 도달 후보 공간 선택 확장의 상세 검증은 이 문서 마지막 절과 ASSUMED-REACH-REGION.md를 참조한다.

대상 저장소: `2026-C6-A09-SuperVision`. 원본 수정 위치는 `Native/AppUI/ReachMeasure`와 `DYNO unity/Assets`다. 새로 생성한 Xcode 프로젝트는 `Builds/ReachMeasure-Bilateral-20261029/Unity-VisionOS.xcodeproj`다. 내보낸 모든 ReachMeasure Swift 파일과 저장소 원본의 바이트 일치를 확인했다. 이후에도 Unity의 기존 내보내기 후처리가 새 Swift 파일을 포함한다.

## 구현 결과

환측 선택 → 최초 머리 기준 확정 → 왼팔 3개 동작 → 오른팔 3개 동작 → 팔별 결과 및 자동 저장. 각 팔은 수평 쓸기, 정면 호, 시상면 쓸기 순서다. 각 동작에서 편안한 유효 손 자세를 먼저 고정하고 파란 출발점을 표시한 뒤 준비한다. 실제 측정 중 기존 왕복 감지 규칙을 사용한다. 준비 시간은 최소 측정 시간에 포함하지 않는다. 휴식·누락·수동 완료·환경 확인을 유지한다.

양팔은 동일 frameID를 사용한다. 기존 재보정을 예외로 호출하면 이전 raw 기록을 디스크에 보존하고, 새 attemptID/frameID로 왼팔부터 시작한다. 정상 흐름에 별도 재보정을 추가하지 않는다.

원본 ReachReport v16과 원본 관측 ledger를 raw.json에 보관하며 파생 workspace.json을 별도로 저장한다. 저장된 결과를 앱 시작 화면에서 불러올 수 있다. 완료 절차 상태와 empty/trajectoryOnly/localInterpolation 상태를 구분한다. 모든 결과의 fullVolumeReconstructed는 false다.

ObservedTrajectoryGraph v1은 4cm 색인, 0.4초 최대 시간 간격, 4cm 최대 국소 연결, 서로 다른 위치 3개 이상 지지, 기본 조회 근접성 5mm를 사용한다. 모두 초기 공학적 설정이다. 실제 점과 지원되는 국소 선분만 조회하며 셀이나 Convex Hull 내부를 채우지 않는다. observed/interpolated/unknown/excluded를 구분한다. 좌표계는 최초 머리 원점, +X 오른쪽/+Y 위/-Z 정면, m다.

## 수정·추가 파일

| 구분 | 파일 | 역할 |
|---|---|---|
| 수정 | Native/AppUI/ReachMeasure/ContentView.swift | 환측 선택, 측정 팔 안내, 좌우 결과 선택, 저장 결과 목록 |
| 수정 | Native/AppUI/ReachMeasure/ReachSession.swift | 사전 출발점, 공통 좌표 복원, 원본 관측·연속 구간 보존 |
| 수정 | Native/AppUI/ReachMeasure/ReachGeometry.swift | RoundTripDetector 사전 출발점 주입 및 실제 측정 시간 기준 |
| 수정 | Native/AppUI/ReachMeasure/ReachUnityRootView.swift | 팔 전환 전 센서 태스크 종료 보장, 준비 중 파란 점 표시, checkpoint |
| 추가 | Native/AppUI/ReachMeasure/ReachMeasurementCoordinator.swift | 환측/측정손 분리, 양팔 순서, 시도/프레임 관리, 저장·불러오기 연결 |
| 추가 | Native/AppUI/ReachMeasure/ReachWorkspace.swift | 독립 데이터 모델·부분 공간 그래프·조회·좌표 변환 |
| 추가 | Native/AppUI/ReachMeasure/ReachWorkspaceStore.swift | JSON 검증, 직렬 저장, 원자적 revision 전환, 원본-파생 검증 |
| 추가 | DYNO unity/Assets/Scripts/ReachWorkspace/ReachWorkspaceReader.cs | 공개 C# DTO, Reader, 근거 조회, 좌표 변환 |
| 추가 | DYNO unity/Assets/Editor/ReachWorkspaceReaderChecks.cs | 실제 Swift 생성 JSON을 사용하는 Editor 검증 |
| 수정 | Tests/ReachMeasureReference/SessionChecks.swift | 승인된 사전 출발점 단계 및 누락 시 준비 대기 반영 |
| 수정 | Tests/check_reach_parity.py | 새 데이터 모델을 포함한 기존 회귀 실행 |
| 추가 | Tests/WorkspaceChecks.swift | 양팔·왕복·예외·공간·저장·좌표·예제 검증 |
| 추가 | Tests/check_reach_workspace.py | Swift 모의 센서 검증 실행기 |
| 추가 | Docs/REACH-WORKSPACE-INTERFACE.md | 팀원용 데이터/좌표/오류/사용 계약과 코드 예 |
| 추가 | Docs/reach-raw.schema.json, Docs/reach-workspace.schema.json | JSON Schema v1 |
| 추가 | Docs/ReachWorkspaceExamples/partial/{raw,workspace}.json | 부분 측정 합성 예제 묶음 |
| 추가 | Docs/ReachWorkspaceExamples/bilateral/{raw,workspace}.json | 양팔 완료 합성 예제 묶음 |
| 추가 | Docs/REACH-WORKSPACE-VERIFICATION.md | 이 구현·검증 기록 |

새 Unity 소스와 폴더의 .meta 파일 3개도 추가됐다. 기존 Scene, 클라이밍 스크립트, 공용 Unity 프로젝트 설정은 최종 변경에 포함되지 않는다. 원본 환경/결과 뷰/테마/동작 그림/추적 누락 요약 5개 파일은 원본과 동일하다.

## 실제 실행한 검증

| 검증 | 결과 | 근거/범위 |
|---|---|---|
| 기존 Swift 상태 및 geometry | 통과 | check_reach_parity.py: 상태 검증, 1474 geometry 검증, 원본 5개 파일 일치 |
| 새 Swift 양팔·데이터 | 통과 | check_reach_workspace.py: 실제 세션/코디네이터, 센서만 모의 입력 |
| JSON 왕복·저장 복원 | 통과 | actor store에 저장 후 읽기, 손상 파일/미지원 버전 거부 |
| 재보정 원본 보존 | 통과 | 이전 시도를 실제 저장 후 읽어 old frame/관측 보존 확인 |
| 결정성·희소·미측정 | 통과 | 동일 원본 결과 일치, 중단 구간 연결 금지, 색인 셀 내부 확장 금지 |
| 좌표 변환 | 모의 검증 통과 | 평행이동/90도 회전/Z 반사, 잘못된 frame/epoch 거부 |
| 배포 예제 원본 참조 | 통과 | 각 raw.json으로 재생성한 결과와 workspace.json 완전 일치 |
| Unity C# Reader | Editor 통과 | 최종 예제 JSON, 상태/조회/버전/재등록 가드 |
| 기존 Unity 어댑터 | Editor 통과 | 좌표 반사/회전, 네이티브 손·골격·관절 상태, 나이, 출발점/반경, 누락 시 숨김 |
| visionOS SwiftUI 타입 검증 | 통과 | 실제 xros SDK, 기존 UnityFramework 모듈 사용 |
| 새 Unity visionOS 내보내기 | 성공 | ReachUnityParityChecks.ExportParityBatch |
| 새 Xcode Release 기기 빌드 | 성공 | xros SDK, generic/platform=visionOS, CODE_SIGNING_ALLOWED=NO |
| Scene/클라이밍 회귀 | 원본 파일 보존 확인 | 클라이밍 게임의 실제 플레이·기기 성공률 검증을 뜻하지 않음 |

테스트는 환측 두 경우 모두 왼팔부터 측정하는지, 각 팔의 3개 동작 자동 완료, 정지 상태에서 조기 완료 방지, 준비 시간이 최소 측정 시간에 포함되지 않는지, 휴식/누락 후 연속성, 수동 완료, 공통 기준, 이상치 제외, 원본/파생/예제 일치를 확인했다. JSON Schema 파일의 JSON 구문과 예제의 Swift/C# 런타임 해석을 확인했다. 별도 범용 JSON Schema 검증기로 전체 스키마를 검증한 것은 아니다.

검증 로그는 이번 실행 환경의 `/private/tmp/reach-bilateral`에 있다: unity-reader-final.log, unity-adapter.log, unity-export.log, xcode-build.log. 기기 빌드는 서명을 끈 컴파일/링크 검증이며 설치·실행 성공을 의미하지 않는다. Unity 생성 코드의 기존 경고가 남아 있다.

## 실행과 팀원 전달

현재 내보낸 프로젝트를 Xcode에서 열고 Unity-VisionOS scheme, 사용할 Team 및 Vision Pro 실행 대상을 선택해 실행한다. 원본을 추가 수정했다면 Unity의 ReachMeasure 측정 전용 프로필로 다시 내보낸다. 생성 Xcode 내부만 수정하지 않는다.

팀원에게 REACH-WORKSPACE-INTERFACE.md, 두 JSON Schema, 예제 폴더, C# Reader를 전달한다. 간단한 읽기:

```csharp
var result = SuperVision.ReachData.ReachWorkspaceReader.ReadFile(path);
var left = result.GetArm("left");
var affected = result.AffectedArm;
```

raw.json과 workspace.json은 함께 전달한다. 실제 기기 결과는 앱 컨테이너 Application Support/ReachMeasurements/v1의 current.json이 가리키는 revision에 있다. 앱 재실행 후 기존 로컬 결과를 조회할 수 있어도 새 XR 공간에서의 월드 배치는 별도 기준 등록 없이는 할 수 없다. worldEpochID를 읽기만 한 것으로 등록했다고 간주하지 않는다.

## 기기 미검증 및 한계

실제 Vision Pro의 손 추적·권한·주변 면 인식·출발점 안정성/위치 표시·양팔 전환·좌표 일치·XR 원점 변화·공간 재등록·앱 재실행 복원 UX는 미검증이다. 자동 몸통/어깨 보상 또는 방향 변화 감지를 구현했다고 주장하지 않는다. 시스템 XR 원점 재설정은 자동 감지하지 못한다. 이상 변화가 있으면 새 기준으로 다시 측정해야 한다.

현재는 동작 완료 checkpoint와 최종 계산·저장을 사용한다. 비동기 쓰기가 성공하기 전 관측과 진행 중 동작은 강제 종료 시 유실될 수 있다. 현재 저장·복구 검증은 [기록·저장 흐름](REACH-DATA-FLOW.md)을 참고한다. 이전 단일손/구 Unity/PlacementProfile을 새 양팔 형식으로 자동 변환하지 않으며 기존 파일을 덮어쓰지 않는다. 보고서 없는 미완료 팔의 원본은 JSON으로 읽을 수 있지만 기존 보고서 시각화는 없다.

세 동작은 전체 3D 도달 공간이나 임상적 능력을 검증하지 않는다. unknown은 도달 불가능이 아니다. 홀드 생성·배치·난이도·클라이밍 Scene 연결·터치 성공률은 구현하지 않았다.

## 최대 도달 후보 공간 선택 확장 — 최종 검증

이번 확장의 최종 실행 프로젝트는 `Builds/ReachMeasure-AssumedRegion-20261029-Verified/Unity-VisionOS.xcodeproj`다. 앞선 measurement-only/bilateral 내보내기는 이전 단계의 산출물이다. 구현·수학·JSON·C# 호출 계약은 `ASSUMED-REACH-REGION.md`에 정리했다.

### 구현 결과

- 기존 관측 ReachWorkspace와 별도인 선택적 AssumedReachRegion을 추가했다.
- 최대 신전 자체를 센서로 확인할 수 없으므로, 기존 이탈/복귀 상태와 명시적으로 유효한 추적을 사용해 경계 대리 표본을 추출한다. maximumExtensionVerified=false를 유지한다.
- 기하학적 중심 적합 후 방향별 실제 경계 노드와 제한된 각도 패치를 만든다. 기본적으로 관측 좌표 범위 밖의 중심 외삽과 60도 넘는 방향 연결은 거부한다.
- 지지된 경계 패치와 중심 사이의 내부만 assumedReachable로 가정한다. 후보 밖/미측정 방향은 unknown이며 도달 불가능 판정이 아니다.
- 원본·방사상 축소 모델, 내부·외곽 경계·열린 각도 측면·외부 조회를 제공한다. 삼각형 사이 내부 이음새는 외부 경계로 오판하지 않는다.
- 기존 JSON은 새 영역 없이 읽는다. Unity JsonUtility가 누락 필드를 빈 객체로 만드는 경우도 명시적인 JSON 필드 존재 검사로 null을 보존한다.
- 기존 좌표 계약의 Unity 월드→측정 기준 역변환과 등록 확인을 거친 월드 좌표 조회를 추가했다.

### 이번 확장 파일 목록

| 변경 | 파일 | 내용 |
|---|---|---|
| 추가 | Native/AppUI/ReachMeasure/AssumedReachRegion.swift | 프로토콜 메타데이터, 추정 모델·파라미터·검증·방향/점 조회 |
| 수정 | Native/AppUI/ReachMeasure/ReachSession.swift | 기존 판정 상태를 읽어 boundaryContext만 추가 기록 |
| 수정 | Native/AppUI/ReachMeasure/ReachWorkspace.swift | 선택적 assumedRegion 연결, 원본 관측 모델 보존, 좌표 역변환 |
| 수정 | Native/AppUI/ReachMeasure/ReachWorkspaceStore.swift | 선택 확장 검증, 파라미터를 유지한 저장·재생성 비교 |
| 추가 | DYNO unity/Assets/Scripts/ReachWorkspace/AssumedReachRegionReader.cs | 공개 DTO, 내부/경계/외부·근거·월드 좌표 조회 |
| 추가 | DYNO unity/Assets/Scripts/ReachWorkspace/ReachJsonPresence.cs | 선택 필드/좌표 존재 및 타입 확인 |
| 수정 | DYNO unity/Assets/Scripts/ReachWorkspace/ReachWorkspaceReader.cs | 선택 영역·과거 파일·누락 좌표 처리 및 역변환 |
| 추가 | DYNO unity/Assets/Editor/AssumedReachRegionChecks.cs | Swift/C# 조회 일치, 원본 호환, 부족 자료, 내보내기 검증 |
| 수정 | DYNO unity/Assets/Editor/ReachWorkspaceReaderChecks.cs | 새 검증 연결 |
| 추가 | Tests/AssumedRegionChecks.swift, Tests/check_assumed_region.py | 결정성·추출·영역·축소·양팔·저장·좌표 회귀 |
| 수정 | Tests/check_reach_parity.py, Tests/check_reach_workspace.py | 새 독립 모델을 포함한 기존 회귀 실행 |
| 추가 | Tests/render_assumed_region.py | 동일 JSON에서 개발용 SVG 생성 |
| 추가/수정 | Docs/ASSUMED-REACH-REGION.md, REACH-WORKSPACE-INTERFACE.md, REACH-WORKSPACE-VERIFICATION.md | 설계 근거·인터페이스·완료 보고 |
| 추가/수정 | Docs/assumed-reach-region.schema.json, reach-raw.schema.json, reach-workspace.schema.json | 하위 호환 선택 확장 Schema |
| 추가 | Docs/ReachWorkspaceExamples/assumed/ | 정상/자료 부족 합성 raw·workspace, 40개 조회 사례, 개발용 그림 |

새 Unity 소스 3개에 대응하는 .meta 파일도 포함한다. 기존 JSON 예제와 기존 측정 원본은 덮어쓰지 않았다.

### 실행한 검증 결과

| 항목 | 결과 |
|---|---|
| 기존 상태·기하 계산 | 통과: 기존 상태 검사 및 1474개 geometry 검사 |
| 기존 양팔 데이터/저장/흐름 | 통과: 환측 분리, 왼팔→오른팔, 출발점, 왕복, 휴식/누락, 재보정·원본 보존 |
| 경계 추출 | 통과: 준비·복귀·제외점·unknown 추적을 경계로 사용하지 않음 |
| 새 모델 결정성·분리 | 통과: 동일 입력 결과 일치, 좌우 독립 중심/경계 |
| 내부·경계·외부 | 통과: 반경 경계, 열린 각도 측면, 내부 이음새 구분 |
| 방향별 범위/부족 방향 | 통과: 비대칭 반경, 뒤쪽 무근거 닫기 없음, 단일 동작/부족 자료는 insufficient |
| 축소 | 통과: 원본/축소 반경 차이, 큰 축소로 후보 소멸, 사용자 지정 값 저장·복원 |
| JSON 호환 | 통과: 기존 파일의 region=null, 새 자료 왕복·저장·불러오기 |
| 누락 필드 | Unity Editor 통과: region/context/center/diagnostics/report/제외·누락 좌표를 0 객체로 만들지 않음 |
| Swift↔C# 조회 | Unity Editor 통과: 동일 40개 좌표의 상태·관계·경계 반경, 월드/로컬 조회 일치 |
| 기존 Unity 어댑터 | Editor 통과: 손/골격/관절 상태, 좌표 반사, 출발점/복귀 반경, 누락 표시 |
| 최종 Unity visionOS 내보내기 | 성공: AssumedReachRegionChecks.ExportBatch |
| 최종 Xcode Release 기기 빌드 | 성공: xros, generic/platform=visionOS, CODE_SIGNING_ALLOWED=NO |
| 내보낸 원본 일치 | 통과: 모든 ReachMeasure Swift 파일 바이트 일치 |
| 기존 UI·측정 판정 보존 | 이전 bilateral 내보내기의 UI/geometry/루트/코디네이터/결과 뷰/센서 어댑터와 바이트 일치. ReachSession은 메타데이터 기록만 추가 |
| 클라이밍 보존 | 기존 Scene/게임 스크립트 수정 없음. 공용 Unity 설정은 검증 전 상태로 복원 |

최종 로그: `/private/tmp/reach-assumed/unity-export-verified.log`, `xcode-verified.log`; 기존 어댑터 로그는 `unity-adapter.log`다. 테스트는 모의 입력이다. 새 Xcode 빌드는 서명을 끈 컴파일·링크 검증이며 기기 설치·실행 증거가 아니다. 기존 Unity 생성 코드의 빌드 경고는 남아 있다. Schema 파일의 JSON 구문·Swift/C# 실제 해석을 확인했으며 범용 JSON Schema 엔진 검증을 별도로 수행한 것은 아니다.

### Vision Pro에서 추가로 확인할 항목

- 실제 사용자가 프로토콜대로 최대 신전을 유지하는지와 대리 표본 추출의 적절성.
- 실제 추적·가림·권한·주변 면 상태, 양팔별 경계의 반복 측정 일관성.
- 머리 기준 좌표/월드 역변환의 실제 공간 일치, 프레임 변화 및 실제 재등록.
- 몸통·어깨/앉은 위치 변화에 따른 중심·경계 편향.
- 실제 양팔 데이터에서 파라미터·부족 사유가 적절한지와 처리 성능.
- 기기 재실행 후 JSON 복원 및 현재 공간과의 구분.

팔꿈치/어깨 신전, 내부 공간의 실제 도달 가능성, 임상적 안전성, 몸통/장애물 충돌, 홀드 터치 성공률은 검증하지 않았다. inwardMargin은 공학적 방사상 축소량이며 안전거리로 해석하지 않는다. 새 사용자 화면·홀드 배치·난이도·게임/Scene 연동은 구현하지 않았다.
