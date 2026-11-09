# ReachMeasure 양팔 작업공간 데이터 인터페이스 v1

최대 도달 프로토콜 기반 선택 확장: [AssumedReachRegion 인터페이스](ASSUMED-REACH-REGION.md). 기존 관측 모델과 분리하며 과거 파일에는 추정 영역을 만들지 않는다.

## 범위와 흐름

환측(ReachAffectedSide)은 측정 손(AffectedHand, 기존 타입 유지)과 별개다. 환측과 관계없이 왼팔의 horizontalSweep → frontalArc → sagittalArc를 측정한 다음 오른팔의 같은 세 동작을 측정한다. ReachMeasurementCoordinator가 기존 ReachSession을 팔별로 재사용한다. 왼팔 종료 후 기존 센서 태스크와 stop 처리가 끝난 다음 오른팔을 시작한다. 환측 표시는 임상적 회복·장애 평가를 의미하지 않는다.

최초 머리 위치와 수평 yaw를 명시적으로 확정한다. 오른팔로 바꾸거나 동작을 바꿀 때 기준을 바꾸지 않는다. 기존 손 확인·환경 확인 후 각 동작의 편안한 손 자세를 1.2초간 확인하고 파란 출발점을 정한다(3cm 안정성 조건). 파란 점을 표시한 상태로 기존 3초 준비를 진행한다. 준비 중 손 위치가 없으면 시간을 진행하지 않으며, 출발점에서 5cm 넘게 벗어나면 출발점을 다시 확인한다. 측정 시작 후 기존 RoundTripDetector를 사용한다. 최소 3초는 실제 측정 관측부터 계산한다. 왕복 이탈·복귀·체류, 휴식, 수동 종료, 환경 경고를 유지한다. 이 수치는 검증된 측정 정확도가 아닌 공학적 동작 기준이다.

재보정은 정상 흐름에 추가하지 않는다. 기존 재보정 버튼을 누르면 이전 시도를 별도로 보존하고 같은 sessionID의 새 attemptID로 왼팔부터 시작한다. 새 좌표 frameID를 만들며 이전 좌표를 섞지 않는다. 기존 자세 수정으로 현재 경로가 삭제되어도 raw ledger에는 관측이 남고 postureCorrectionAbandonedRoute 사유로 작업공간에서 제외된다.

## 배포할 파일

- `reach-raw.schema.json`: 원본 자료를 감싼 ReachRawRecord v1 형식.
- `reach-workspace.schema.json`: 외부 입력용 ReachWorkspaceResult v1 형식.
- `ReachWorkspaceExamples/partial/raw.json`, `partial/workspace.json`: 왼팔 3점·국소 연결·제외점, 오른팔 미시작 합성 예제.
- `ReachWorkspaceExamples/bilateral/workspace.json`: 양팔 6개 동작 완료 합성 예제. 같은 폴더의 raw.json이 원본 참조다.
- `Native/AppUI/ReachMeasure/ReachWorkspace.swift`: Foundation/simd 모델·빌더·조회·좌표 변환.
- `Native/AppUI/ReachMeasure/ReachWorkspaceStore.swift`: JSON 검증·저장·복원. UI 의존 없음.
- `DYNO unity/Assets/Scripts/ReachWorkspace/ReachWorkspaceReader.cs`: Unity DTO·Reader·조회·좌표 변환. 클라이밍 Scene 의존 없음.

JSON Schema의 구조 검증 외에 Reader/Store가 ID·버전·좌표 프레임·연결 인덱스 등을 검사한다. Store는 원본으로 파생 모델을 다시 생성해 저장된 파생 결과와 일치하는지도 검사한다. 외부에서 직접 수정한 JSON은 신뢰하지 말고 Reader를 거친다.

## 식별자와 상태

sessionID는 양팔 측정 세션, attemptID는 하나의 고정 기준에서 수행한 시도, frame.id는 좌표 기준이다. hand는 실제 측정 손, affectedSide는 환측이다. 원본 ReachReport(schemaVersion 16)는 팔별 report 안에 그대로 보관하며 보고서의 기존 sessionID는 팔별 보고서 ID로 남는다. 상위 ID와 혼동하지 않는다.

workflowStatus: notStarted / inProgress / completed / interrupted / recalibrated / failed. completed는 절차가 끝났다는 뜻이다. 수동 완료도 포함하며 충분한 측정 범위를 의미하지 않는다. 팔별 completionReasons의 route와 endReason으로 automaticRoundTrip/userConfirmed/interrupted를 확인한다. 앱이 비정상 종료되면 마지막 checkpoint의 inProgress가 남을 수 있다. 불러오기는 읽기 전용이며 측정을 자동 재개하지 않는다.

workspace.status: empty / trajectoryOnly / localInterpolation. fullVolumeReconstructed는 항상 false다. 양팔 모두 절차 완료해도 empty/trajectoryOnly일 수 있다. 시작하지 않은 팔은 workspace가 생략될 수 있다. Swift Optional 필드는 nil이면 JSON에 생략된다. Unity JsonUtility의 숫자는 생략 시 0이므로 방향별 status와 hasBounds/sourceTimeKnown을 반드시 확인한다. 추적 플래그는 trackingFlags의 known/value를 사용한다. known=false를 추적 실패로 해석하지 않는다.

## 관측 원본

각 raw arm에는 observations, events, 선택적 기존 report가 있다. observation은 id, sequence, time, sourceTimeKnown/sourceTime, hand, route, phase, frameID, segmentID, position, jointMethod, tracking/trackingFlags, inclusion, reason을 가진다. 상위 레코드에 session/attempt/affectedSide가 있다. 관측 순서는 sequence로 확인하며 시간만으로 다시 정렬하지 않는다.

position은 실제 입력에서 얻은 기준 좌표(m)이며 없으면 생략한다. 손목–중지 knuckle 중점이다. 서비스에서 위치를 얻지 못한 프레임에 임의 좌표를 만들지 않는다. 원본 ledger는 앱 센서 어댑터가 제공한 입력을 보존하며 ARKit 내부의 모든 센서 원시 프레임을 의미하지 않는다. 기존 보고서의 ~11Hz 샘플과 달리 ledger는 센서 루프 관측(~30Hz, 실제 타이밍에 따라 다름)을 보존한다. 서비스가 중복 제공한 sourceTime은 duplicateSourceObservation으로 보존하되 공간 추정에 쓰지 않는다. sourceTime은 현 어댑터가 수신 시각과 sourceAge로 산출한 monotonic 시각이며 ARKit anchor의 원래 double timestamp를 직접 내보낸 값은 아니다. UTC가 아니다. createdAt/updatedAt/generatedAt만 ISO 8601 UTC다.

연속 구간은 휴식·추적 누락·동작 전환·환경 경고·재보정/자세 수정 경계에서 연결하지 않는다. 제외 사유: nonMeasurementPhase/userRest/positionJump/각 추적 누락 사유/environmentConflict/duplicateSourceObservation/postureCorrectionAbandonedRoute. 제외된 유효 좌표도 raw에 남는다. 알고리즘은 원본값을 추정점으로 덮어쓰지 않는다. 기존 events와 trackingFrames/trackingGaps도 유지한다.

## 좌표 계약과 재등록

원점: 최초 고정 머리 위치. +X 사용자 오른쪽, +Y 중력 위, -Z 최초 정면. 오른손 좌표계, m. 어깨 원점이 아니다. 최대/최소 높이와 depth는 이 원점 상대 좌표다. depth가 더 음수일수록 더 앞이다. 방향별 값은 머리 원점에서 해당 축의 30도 원뿔 안에 실제 관측된 점의 최대 반지름이며 축 투영 길이나 미측정 방향 보간값이 아니다. 방향 근거가 없으면 unknown이며 거리 값이 없다.

frame.canonicalWorldFromMeasurement는 16개 Float의 column-major 강체 변환이다. Unity의 canonical world는 Unity world의 Z를 반사한 오른손 좌표계다. 기존 Unity 어댑터와 같은 계약:

`UnityWorld = F * canonicalWorldFromMeasurement * measurementPoint`, `F = diag(1,1,-1,1)`.

현재의 동일 worldEpochID 기준이 명시적으로 등록되었을 때만 제공 helper를 사용한다. 저장된 행렬과 문자열 ID를 읽는 것만으로 새 공간 등록이 되는 것은 아니다. 앱 재실행·XR 원점 변경·공간 이동/재배치 후에는 requiresRegistrationOnLoad=true를 존중하고 새 등록 절차가 필요하다. 자동 공간 재등록 알고리즘은 이번 범위에 포함하지 않는다. helper는 ID가 다르거나 행렬이 없으면 실패하며 임의 월드 좌표를 만들지 않는다. 로컬 궤적 조회/시각화는 재등록 없이 가능하다.

머리 이동 경고는 기준 대비 머리 평행이동 관측일 뿐이다. 몸통·어깨 보상, 사용자 몸 방향 변화, 실제 도달 정확도를 검증하지 못한다. 머리를 돌려도 기준 yaw는 유지한다. XR 월드 원점이 시스템에서 재설정되었는지는 현재 어댑터가 자동 검출하지 못하므로 이상 이동이 있으면 측정을 중단하고 새 기준으로 다시 측정한다. 조용히 자동 재등록했다고 주장하지 않는다.

## 공간 모델과 조회

ObservedTrajectoryGraph algorithmVersion=1. 팔·시도·프레임별 독립 생성. points는 유효 실제 관측, excluded는 제외 기록과 사유다. cells는 4cm 공간 색인으로 실제 점의 인덱스를 보관하며 **셀 전체를 도달 가능으로 보지 않는다**. links는 같은 route/segment의 연속 순번에 한정된 국소 선분이며 supportIDs가 근거다.

초기 parameters: cellSize=.04m, maxTimeGap=.4s, maxLinkDistance=.04m, minimumSupport=3, queryTolerance=.005m. 시간·거리·최소 지지를 독립 관리한다. 최소 3개의 서로 다른 위치 관측으로 뒷받침된 선분만 연결한다. 손실 경계를 시간 기준으로 덮지 않는다. 원본에서 거른 8cm/.15s 이상치에 더해 빌더도 급격한 점프를 검사한다. 추적 플래그를 측정 정확도나 확률적 신뢰도로 변환하지 않는다.

Query 결과: observed(실제 점 근처), interpolated(지원되는 짧은 선분 근처), excluded(제외점 근처의 기록만 존재), unknown(근거 없음). observed가 excluded보다 우선한다. tolerance는 조회 근접성 공학값이며 도달 허용 오차나 안전 마진이 아니다. 기본 5mm 범위의 점/선 근접 판정은 전체 3D 체적 복원이 아니다. Convex Hull은 기존 결과 화면의 참고 외피로만 남고 데이터 모델/조회는 내부를 채우지 않는다. 홀드 후보 생성 함수는 없다.

## Swift 사용

```swift
let raw = try ReachWorkspaceIO.decodeRaw(rawJSON)
let derived = try ReachWorkspaceBuilder.build(raw)
let result = try ReachWorkspaceIO.decodeResult(workspaceJSON)
if let workspace = result.arm(.left)?.workspace {
    let evidence = try workspace.query(Position3D([0.1,-0.3,-0.4]), frameID:workspace.frameID)
    print(evidence.state, evidence.evidence)
}
```

## Unity C# 사용

```csharp
using SuperVision.ReachData;
var result = ReachWorkspaceReader.ReadFile(workspacePath);
var affected = result.AffectedArm;
var left = result.GetArm("left");
if (left.workspace != null) {
    var evidence = ReachWorkspaceReader.Query(left.workspace,
        new UnityEngine.Vector3(.1f,-.3f,-.4f), left.workspace.frameID);
    UnityEngine.Debug.Log(evidence.State); // measurement-local coordinates
}
var raw = ReachWorkspaceReader.ReadRaw(System.IO.File.ReadAllText(rawPath));
// Only after the caller has really registered this measurement frame in the current XR world:
// var world = ReachWorkspaceReader.ToUnityWorld(result, point, registeredWorldEpochID);
```

DTO는 공개 타입이다. Reader는 UI나 네이티브 추적을 시작하지 않는다.

## 저장·복원 및 호환성

앱 Application Support의 `ReachMeasurements/v1/<attemptID>/current.json`이 최신 revision 폴더를 가리킨다. revision에는 raw.json와 workspace.json이 별도 저장된다. 임시 폴더에 두 파일을 완성한 뒤 폴더를 이동하고 current.json을 원자적으로 갱신한다. 직전 revision도 보존한다. 직렬 actor writer가 순서를 보장한다. 각 동작 완료 시 복구용 checkpoint를 저장하고, 양팔 여섯 동작 완료 시 최종 작업공간을 한 번 계산해 저장한다. 중간 workspace는 계산하지 않은 envelope이며 완료 결과로 사용하지 않는다. 명시적 종료·재보정은 진단용 checkpoint를 보존할 수 있다. 강제 종료 시 마지막 정상 저장 이후의 진행 중 동작과 아직 처리 중인 쓰기는 유실 가능하다. 저장 상태·재시도·복구·state.json 호환성은 [기록·저장 흐름](REACH-DATA-FLOW.md)을 참고한다. 절전/OS 종료의 모든 상황에서 무손실을 보장하지 않는다.

시작 화면 ‘저장된 측정 결과’에서 목록을 새로고침하고 선택한다. 완료 보고서가 있는 팔은 기존 시각화로 확인하고, 보고서가 없는 미완료 팔의 원본은 JSON으로 접근한다. UI는 원본 데이터를 삭제하지 않는다. 네이티브 추적을 시작하지 않고 불러온다. 저장/읽기 오류를 화면에 표시한다. 손상/미지원 버전/행렬 오류/원본–파생 불일치 파일을 묵인하거나 덮어쓰지 않는다. 사용자 파일 삭제나 기존 파일 자동 마이그레이션은 수행하지 않는다.

기존 ReachReport v16 형식을 변경하지 않고 새 raw envelope 안에 보존한다. 예전 단일손 파일·구 Unity schema5·PlacementProfile을 새 양팔 v1로 자동 해석하지 않는다. 환측을 측정손에서 추정하지 않는다. 구 파일을 읽으려면 별도 명시적 마이그레이션이 필요하다. 현재 저장소에는 직전 범위 축소로 사용 중인 파일 저장/PlacementProfile 코드가 없으며 이번 작업은 독립 경로를 추가한다.

## 개발/검증

수정 원본은 Native/AppUI와 Unity Assets이며 내보내기 후처리가 모든 Swift 파일을 다시 등록/복사한다. 생성 Xcode 내부만 수정하지 않는다. Unity에서 기존 ReachMeasure 프로필로 새 visionOS 내보내기를 수행한다. 이전 생성 프로젝트에는 새 데이터 모델이 없으므로 다시 내보내거나 기존 후처리 메뉴를 적용해야 한다. 기존 클라이밍 Scene·게임 로직은 수정하지 않는다.

- `python3 Tests/check_reach_parity.py`: 기존 상태/1474 geometry 검증, 원본 5개 파일 보존 확인.
- `python3 Tests/check_reach_workspace.py`: 실제 Swift 모델/세션/코디네이터, 센서만 모의 입력. 양팔/환측/같은 기준/왕복/휴식/누락/재보정/공간/JSON/저장 검증.
- Unity `-batchmode -buildTarget VisionOS -executeMethod ReachWorkspaceReaderChecks.VerifyBatch`: 실제 Swift 생성 합성 JSON을 JsonUtility로 읽고 조회·변환 검증.
- 기존 `ReachUnityParityChecks.VerifyBatch`: Editor 모의 렌더링과 좌표 반사·네이티브 플래그 매핑 회귀.

기기 미검증: 실제 손 추적 정확도·가림·권한·주변 면·출발점 안정성/표시·양팔 전환 지연·실세계 좌표 일치·XR 원점 변화·재등록·앱 재실행 결과 복원 UX. 단위 테스트와 unsigned 빌드는 기기 실행 증거가 아니다. 홀드 생성·난이도·Scene 연결·터치 성공률 검증은 범위 밖이다.

실측 JSON을 팀원에게 전달하려면 앱 컨테이너 Application Support의 최신 revision에서 raw.json과 workspace.json을 함께 복사한다. 합성 예제도 partial/ 및 bilateral/ 각각에 두 파일을 함께 제공한다. worldEpochID는 시도마다 새로 발급하는 보수적 등록 토큰이며 시스템의 실제 XR 원점 변화를 자동 탐지하는 값이 아니다.

## 가정 기반 후보 영역 선택 확장

새 `arms[].assumedRegion`은 최대 도달 프로토콜의 경계 대리 표본, 방향별 패치, 방사상 내부 가정 및 inwardMargin을 제공한다. 기존 workspace의 관측 조회 의미는 그대로다. `AssumedReachRegionReader.QueryArm`은 observed/interpolated/excluded 근거를 우선하고 그 밖에서 assumedReachable/unknown을 구분한다. 축소 모델 내부·경계·외부는 `Query(region, ..., contracted:true)`로 별도 확인한다. 예전 파일의 선택 필드는 실제 null로 읽힌다. 새 예제와 전체 C#/Swift 계약·알고리즘 비교는 ASSUMED-REACH-REGION.md에 있다.

독립 Unity 사용 시 Assets/Scripts/ReachWorkspace의 세 runtime C# 파일을 함께 가져온다. Reader 한 파일만 복사하면 선택 확장 타입을 찾을 수 없다. C# DTO는 읽기용이며, 원본 기록 보존/저장은 전체 모델을 유지하는 Swift IO 또는 원본 JSON 파일로 수행한다.

## 건측·환측 공통 도달 범위 (#118)

양팔 인식과 이후 세 동작의 결과는 같은 `sessionID`, 별도 `attemptID`의 `workspace.json`에 저장한다.
두 파일 모두 `reachRange.hand`, `frameID`, `units`, `source`, `positions`를 제공한다.
좌표는 `frame`의 측정 좌표계 기준 미터 단위이며, Unity에서는 `ReachWorkspaceReader.ReadFile(path).reachRange`로 읽는다.

| 결과 | source | positions의 원본 |
| --- | --- | --- |
| 건측 추정 | `kinematicEstimate` | `modeledReach.points[].position` (모델이 생성한 자세별 점) |
| 환측 실측 기반 | `observedTrajectory` | 해당 손의 `arms[].workspace.points[].position` (채택된 손 관측점) |

기존 v2·v3 파일은 읽을 때 같은 필드를 복원한다. 원본 범위가 없는 중간 저장이나 양손을 함께 기록한 v1에서는 공통 범위가 비어 있다. 추정 모델의 가정·관절 각도와 환측의 구간·관측 근거는 각각 기존 필드에서 확인한다.
