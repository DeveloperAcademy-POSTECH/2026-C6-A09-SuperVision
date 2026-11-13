# AssumedReachRegion — 최대 도달 프로토콜 기반 후보 공간 v1

## 역할과 현재 한계

기존 ReachWorkspace의 원본 점·국소 궤적·조회 의미는 유지한다. 새 선택 필드 `arms[].assumedRegion`은 최대 신전을 의도한 측정 프로토콜과 내부 도달 가정에 근거한 별도 후보 공간이다. 후보 생성은 홀드 생성·게임 난이도·Scene 연결을 포함하지 않는다.

현재 센서는 손목과 중지 시작 관절 중점, 머리, 주변 면을 제공한다. 팔꿈치·어깨의 신전 정도는 측정하지 않는다. 따라서 어느 프레임이 실제 최대 신전인지를 확정할 수 없다. 이번 구현은 기존 흐름을 바꾸지 않고 이탈·복귀 상태를 추가 기록하여 경계일 가능성이 높은 구간을 추출한다. `maximumExtensionVerified=false`를 항상 남긴다. 자료가 충분하지 않으면 후보 영역을 넓혀 채우지 않고 `insufficient`와 사유를 반환한다.

## 알고리즘 비교와 선택

| 방법 | 장점 | 현재 데이터에서의 한계 | 결정 |
|---|---|---|---|
| 비대칭 타원체 | 작고 단순한 파라미터, 매끄러운 폐곡면 | 어깨 중심 부재, 중심과 방향별 반경을 동시에 정하기 어려움. 미측정 뒤쪽까지 채우는 강한 가정 필요 | 채택하지 않음 |
| 방향별 반경 + 제한된 각도 패치 | 실제 선택 표본과 일치하는 경계 노드, 방향별 다른 거리, 큰 공백은 unknown 유지 | 기하학적 중심과 각도 연결 가정 필요. 전 방향 복원 불가 | 채택 |
| 일반적인 관측 표면 재구성 | 충분한 경계 표본에서 상세 형상 표현 가능 | 세 개 곡선만으로 내부·외부 또는 폐곡면을 결정하기 어려움 | 전체 표면 복원으로 사용하지 않음 |

모델 이름은 `LimitedAngularRadialPatches`, modelVersion=1이다. 경계 표본에 대수적 최소제곱 구 중심 적합을 적용하되 **중심만** 사용한다. 최종 반경을 일정한 구 반경으로 만들지 않는다. 방향별 실제 경계 노드와 그 사이 평면 패치가 반경을 결정한다.

방향 삼각분할의 일반적인 기하학적 개념은 [CGAL 구면 삼각분할 문서](https://doc.cgal.org/latest/Triangulation_on_sphere_2/index.html)를 참고했다. 구현은 Foundation/simd와 Unity 기본 API를 사용하는 자체 코드이며, 삼각분할 자체가 도달 가능성을 검증해 주는 것은 아니다.

## 최대 도달 경계 대리 표본 추출

각 원본 관측에 선택적 `boundaryContext`를 추가한다.

```json
{
  "protocolID": "maximumExtensionSweep-v1",
  "startPosition": {"x": -0.2, "y": -0.3, "z": -0.4},
  "excursionConfirmed": true,
  "returnObserved": false,
  "returnRadius": 0.05,
  "maximumExtensionVerified": false
}
```

출발점은 각 동작의 파란 출발점이며 공통 머리 좌표계의 m 값이다. 어깨가 아니다. 플래그는 기존 RoundTripDetector에서 읽는다. 판정 규칙·시간·동작 전환은 수정하지 않는다.

다음 조건을 모두 만족하는 연속 3관측의 가운데 실제 좌표를 경계 대리 표본으로 채택한다.

- 측정 중이며 올바른 손·frameID의 `inclusion=observed` 관측.
- 공급자·손·골격·손목·중지 관절의 상태가 모두 명시적으로 true. unknown은 새 경계 추정 근거로 사용하지 않는다.
- 해당 프로토콜 의도 메타데이터가 있고 이탈 확인=true, 복귀 확인=false.
- 출발점에서 현재 returnRadius + startExclusionMargin보다 멀다.
- 동일 동작·연속 구간, 연속 순번, 증가하는 시각. 원본 관측 시각을 아는 경우 중복/역순 소스 시각을 연결하지 않는다.
- 각 인접 관측의 시간·거리 제한을 만족한다.

준비·휴식·추적 누락·환경 경고·명백한 복귀·급격한 좌표 변화 구간을 배제한다. 동작별 2cm 공간 색인으로 중복을 줄인다. 좌표를 평균점이나 추정점으로 바꾸지 않으며 원본 관측 ID와 지지 관측 ID를 저장한다.

**복귀 플래그는 실제 팔꿈치 동작이나 최대 신전을 나타내지 않는다.** 바깥 방향 이동 중 팔을 굽혔거나 복귀가 플래그보다 먼저 시작되면 일부 비경계 점이 포함될 수 있고, 반대로 유효한 경계 점이 제외될 수 있다. 이를 해결했다고 주장하지 않는다. 추가 센서/별도 검증 없이 가능한 최소한의 프로토콜 대리 지표다. 새 메타데이터가 없는 과거 기록은 이 방식으로 자동 분류하지 않는다.

## 중심, 경계와 내부 생성

1. 팔별로 세 동작 각각의 최소 지지 수와 전체 표본 수를 검사한다.
2. 평균을 뺀 좌표에서 `2q·center + constant ≈ |q|²`의 최소제곱식을 푼다. 수치적으로 불안정한 적합은 거부한다.
3. 기본 설정에서 중심이 실제 관측의 좌표별 min/max 범위를 벗어나면 거부한다. 후보가 중심 외삽 때문에 원본 좌표 범위 밖으로 확장되는 것을 막는다.
4. 중심에서 각 표본을 바라보는 방향을 10도 색인으로 나누고, 각 색인에서 가장 먼 실제 지지 표본을 노드로 선택한다. 최대 노드 수 제한은 결정적으로 적용한다.
5. 단위 방향들의 볼록 외피로 각도 이웃 관계만 얻는다. 실제 측정 위치의 Convex Hull 내부를 사용하지 않는다.
6. 큰 각도 공백, 중심을 향한 뒷면 닫기 면, 퇴화된 면은 버린다. 인접 노드 사이 방향만 평면 경계 패치로 보간한다.
7. 남은 경계 패치와 기하학적 중심 사이의 방사상 내부를 `assumedReachable`로 가정한다. 지지 각도 밖은 unknown이다.

노드 위치는 실제 선택 표본과 같다. 선택되지 않은 표본은 패치와 약간 어긋나거나 모델에 없는 방향에 놓일 수 있다. `fitDiagnostics`에 모델과 비교할 수 있는 표본 수, unknown 방향 표본 수, 원본 반경과 경계 반경의 최대·평균 차이를 기록한다. 이는 추적 정확도나 임상 오차가 아니다. 관측 기반 QueryArm은 실제 관측 근거를 우선한다.

`center`는 팔별 기하학적 적합 중심이며 최초 머리 좌표계에 있다. 손 출발점·해부학적 어깨 위치·직접 관측한 관절이 아니다. 비대칭 형상과 일부 곡선만으로 적합하므로 편향될 수 있다. 몸통 이동·어깨 보상·좌석 변경이 좌표와 중심·경계를 함께 왜곡할 수 있다. 기존 머리 이동 경고는 몸통이나 어깨 고정을 입증하지 않는다. 내부의 몸통·환경 충돌도 검사하지 않는다.

## 파라미터와 조회 수학

| 필드 | 기본값 | 의미 |
|---|---:|---|
| inwardMargin | 0.03 m | 각 방향 반경에서 빼는 공학적 축소량 |
| boundaryTolerance | 0.001 m | 내부·경계·외부 판정의 수치 근접 구간 |
| spatialBinSize | 0.02 m | 경계 대리 표본의 중복 완화 색인 |
| angularBinDegrees | 10° | 방향별 외곽 노드 색인 |
| maximumAngularGapDegrees | 60° | 면을 연결할 수 있는 최대 인접 방향 각도 |
| maxTimeGap | 0.4 s | 인접 지지 관측의 최대 시간 간격 |
| maxSupportStep | 0.04 m | 인접 지지 관측의 최대 공간 이동 |
| minimumBoundarySamples | 24 | 전체 경계 대리 표본 최소 수 |
| minimumSamplesPerRoute | 6 | 세 동작 각각의 최소 수 |
| maximumNodes | 144 | 방향 경계 노드 상한 |
| centerPivotTolerance | 0.0001 | 중심 적합 선형계의 상대 피벗 기준 |
| minimumSpatialSpan | 0.1 m | 중심을 적합하기 위한 관측 대각 폭 기준 |
| maximumCenterExtrapolationFraction | 0.3 | 관측 범위 대각선 길이의 30%까지 기하학적 중심 외삽 허용. 표본·방향·패치 검사는 그대로 적용 |
| startExclusionMargin | 0.02 m | 복귀 반경 바깥에서 더 제외할 출발점 근처 폭 |
| minimumNodeRadius | 0.01 m | 중심 바로 근처의 불안정한 방향 노드 제외 |

모두 초기 공학적 설정이며 측정 정밀도·임상 기준·안전거리가 아니다. 작은 운동 범위가 실제로 존재해도 최소 표본/공간 폭 기준 때문에 후보 영역은 insufficient일 수 있다. 원본 ReachWorkspace는 그대로 제공된다. 파라미터는 조정 가능하며 결과에 그대로 기록한다.

방향 단위벡터 d와 한 패치의 중심 상대 꼭짓점 a,b,c에 대해 `[a b c]k=d`를 푼다. k의 각 성분이 음수가 아니면 해당 각도 패치 안이다. 원본 경계 반경은 `r=1/sum(k)`다. 축소 반경은 `r'=r-inwardMargin`이고, 0 이하이면 해당 방향에 후보가 없다. unknown 방향을 margin 변경으로 채우지 않는다.

이 축소량은 **중심으로 향한 방사상 축소**이며 표면 법선 방향의 균일 간격이 아니다. contracted=false로 원본 모델, true로 축소 모델을 조회한다. 기본 판정은 경계 반경의 ±boundaryTolerance를 boundary로 취급한다. 열린 각도 영역의 측면도 boundary이며, 내부 삼각분할 이음새는 외부 경계로 취급하지 않는다. 후보 밖은 relation=outside, state=unknown이며 도달 불가능을 뜻하지 않는다. 중심점은 지지 패치가 남아 있을 때 부분 원뿔 영역의 공통 꼭짓점(boundary)으로 분류한다.

## JSON과 하위 호환

기존 최상위 schemaVersion=1 및 ReachReport v16을 유지하는 선택 확장이다. 추가 필드는 다음과 같다.

- raw: `arms[].observations[].boundaryContext` (선택).
- workspace result: `arms[].assumedRegion` (선택).
- assumedRegion: model/modelVersion, hand/frameID/status, center/centerMethod, parameters, boundarySamples, nodes, triangles, fitDiagnostics, 가정과 검증 한계.

triangles는 `[{"indices":[0,1,2]}]` 형식이다. Unity JsonUtility가 지원하지 않는 중첩 배열을 새 인터페이스에 사용하지 않는다. status는 partialCandidate 또는 insufficient이고, 부족 사유는 insufficiencyReasons에 있다. 모델 status는 측정 workflowStatus와 별개다. 최대 신전이 검증됐다는 뜻으로 completed를 해석하지 않는다.

이전 파일에 메타데이터가 없으면 assumedRegion은 생략된다. 이전 데이터에서 자동으로 팔 길이나 어깨를 추정해 공간을 만들어 넣지 않는다. 기존 raw/workspace 예제는 변경하지 않았고 새 예제를 `ReachWorkspaceExamples/assumed/`에 추가했다. JSON 구조는 reach-raw.schema.json, reach-workspace.schema.json 및 assumed-reach-region.schema.json에 있다.

Unity JsonUtility는 없는 참조 필드도 빈 객체로 만들 수 있다. Reader는 별도 JSON 필드 존재 확인으로 누락된 region/center/context/좌표/보고서를 null로 유지한다. 이 확인기는 외부 패키지를 추가하지 않으며 중복 키·잘못된 좌표 타입·과도한 중첩 등을 거부한다. 새 영역의 버전·행렬·삼각형 인덱스·각도·근거·가정도 검사한다.

저장은 기존 raw/derived 분리와 원자적 revision 방식을 유지한다. Swift `store.save(raw, assumedParameters: parameters)`로 시도 전체에 적용할 축소값을 저장할 수 있다. 불러올 때 저장된 파라미터로 다시 생성해 비교한다. 원본 좌표나 기존 보고서를 변경하지 않는다.

## Unity C# 호출 예제

```csharp
using SuperVision.ReachData;
using UnityEngine;

var result = ReachWorkspaceReader.ReadFile(workspacePath);
var arm = result.GetArm("left");
var region = arm.assumedRegion; // 과거 파일이면 null일 수 있음
var p = new Vector3(.1f, -.3f, -.4f); // 최초 머리 기준, m, -Z가 정면

// 실제 관측/국소 보간/제외가 우선. 그 밖에 가정 기반 후보 또는 unknown.
var evidence = AssumedReachRegionReader.QueryArm(arm, p, result.frame.id);
Debug.Log(evidence.State); // observed / interpolated / excluded / assumedReachable / unknown

// 축소 후보에 포함되는지 따로 확인. 관측점도 축소 경계 밖일 수 있음.
var contracted = AssumedReachRegionReader.Query(region, p, result.frame.id, true);
var original = AssumedReachRegionReader.Query(region, p, result.frame.id, false);
Debug.Log(contracted.Relation); // inside / boundary / outside / unknown

var forward = AssumedReachRegionReader.RadialLimit(region, Vector3.back, true);
if (forward.RadialLimit.HasValue) Debug.Log(forward.RadialLimit.Value);

// 메모리에서 공학적 축소량 변경. 원본 데이터나 측정값을 바꾸지 않음.
if (region != null) region.parameters.inwardMargin = .05f;
```

`QueryArm`의 observed/interpolated/excluded 우선 반환은 축소 후보 포함 판정과 다르다. 축소 조건까지 적용하려면 Query(region, ..., true)를 별도로 확인한다. excluded는 해당 위치의 제외 기록이 있다는 뜻이며 물리적으로 도달 불가능한 영역이라는 뜻이 아니다.

월드 좌표는 실제 기준 등록을 마친 경우에만 사용한다.

```csharp
// saved JSON의 worldEpochID를 읽는 것만으로 등록이 되는 것은 아님.
var local = ReachWorkspaceReader.FromUnityWorld(result, unityWorldPoint, registeredEpoch);
var answer = AssumedReachRegionReader.QueryUnityWorld(
    result, "right", unityWorldPoint, registeredEpoch, contracted: true);
```

기존 계약 `UnityWorld = F * canonicalWorldFromMeasurement * local`, `F=diag(1,1,-1,1)`을 유지한다. 새 FromUnityWorld는 등록 토큰과 강체 행렬을 확인한 후 역변환한다. 잘못된 epoch/프레임, 미등록 공간에서는 임의 좌표를 만들지 않는다. 앱 재실행/공간 재설정에 대한 실제 재등록 알고리즘은 추가하지 않았다.

Swift도 AssumedReachRegion.query/radialLimit, ReachWorkspaceArm.query 및 ReachWorkspaceResult.queryUnityWorld를 제공한다. 모델과 Reader는 SwiftUI·ReachSession 내부 상태에 의존하지 않는다.

## 개발용 예제와 검증 자료

`ReachWorkspaceExamples/assumed/`의 raw.json과 workspace.json은 서로 대응하는 양팔 합성 자료다. 임상 자료가 아니다. workflowStatus는 interrupted지만 세 동작의 경계 대리 표본이 있어 partialCandidate를 생성하는 예제다. query-cases.json은 Swift 판정 결과를 담고 Unity Editor가 같은 40개 좌표를 비교한다.

`region-preview.svg`는 같은 JSON으로 생성한 개발용 형태 확인 자료다. 점은 경계 대리 표본, 파란 선은 원본 패치, 색칠은 축소 패치, 빨간 점은 기하학적 중심이다. 모든 방향을 닫지 않는다. 개발 그림은 투영/테셀레이션 근사이며 조회 함수와 JSON이 정확한 기준이다. 앱 결과 화면이나 새 Scene을 추가하지 않는다.

생성 명령:

```sh
C6_ASSUMED_FIXTURE=/private/tmp/assumed-example python3 Tests/check_assumed_region.py
python3 Tests/render_assumed_region.py Docs/ReachWorkspaceExamples/assumed/workspace.json Docs/ReachWorkspaceExamples/assumed/region-preview.svg
```

합성 자료의 모델-표본 비교: 왼팔의 지원 방향 최대 반경 차이는 약 4.37mm, 오른팔은 약 3.84mm다. 각각 58개/47개 대리 표본 방향은 모델 공백으로 남는다. 이 수치는 **선택한 합성 표본과 모델의 기하학적 차이**일 뿐, Vision Pro의 추적 오차·실제 도달 정확도 또는 임상적 안전성을 검증한 수치가 아니다.

## 전달할 원본과 사용 파일

실제 예제: [원본 JSON](ReachWorkspaceExamples/assumed/raw.json), [작업공간 JSON](ReachWorkspaceExamples/assumed/workspace.json), [조회 사례](ReachWorkspaceExamples/assumed/query-cases.json), [자료 부족 예제](ReachWorkspaceExamples/assumed/incomplete/workspace.json), [개발용 그림](ReachWorkspaceExamples/assumed/region-preview.svg).

Unity 팀원에게는 `Assets/Scripts/ReachWorkspace` 폴더 전체(ReachWorkspaceReader.cs, AssumedReachRegionReader.cs, ReachJsonPresence.cs와 .meta)를 전달한다. Editor 검증을 사용하지 않으면 Editor 폴더 파일은 필요 없다. C# DTO는 읽기용이며 일부 기존 ReachReport 필드를 요약해서 노출한다. 원본 JSON을 보존하려면 DTO를 다시 직렬화해 원본 파일을 덮어쓰지 않는다.

Swift 독립 사용에는 ReachGeometry.swift, ReachEnvironment.swift, ReachWorkspace.swift, AssumedReachRegion.swift, ReachWorkspaceStore.swift가 필요하다. 이 파일들만으로 실행하는 검증을 제공하며 SwiftUI·ReachSession·UnityFramework 없이 데이터 생성·읽기가 가능하다. 전체 변경 목록과 최종 빌드/기기 미검증 구분은 REACH-WORKSPACE-VERIFICATION.md의 마지막 절을 참조한다.
