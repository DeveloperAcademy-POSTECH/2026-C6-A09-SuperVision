# 가동범위 경계 기반 손 증폭 (#44)

측정한 방향별 가동범위 경계를 기준으로, 환측 손이 경계 근처로 갈수록 가상 손을 앞서 보내는 증폭이에요. 증폭 식은 Rubio Ballester et al. (JNER 2015) 논문의 식 (1)~(4)를 그대로 써요. 원본 구현은 `Rehabilitation/ReachAmplification`(AmplificationDemo)이고, 이 저장소로 옮기면서 **가동범위 R만 "숫자 하나"에서 "측정한 방향별 경계"로 바꿨어요.**

> 상태: Swift 계산, C ABI, **C# 연결(환측 장갑 표시, 증폭된 손 기준 잡기 판정, 디버그 표시)**까지 구현했어요. Editor용 C# 대체 구현은 없어요. 실기기 검증은 하지 않았어요.

## 파일 배치

| 위치 | 파일 | 역할 |
|---|---|---|
| `Native/SwiftCore/ReachAmplification/` (UnityFramework) | `ReachBoundaryModel.swift` | 방향별 경계 모델 생성·조회·ray 거리 |
| | `ReachPaperAmplifier.swift` | 논문 식 (1)~(4), G(d) 램프, 의도 가중치, One Euro 필터 |
| | `ReachBoundaryAmplifier.swift` | 출발 감지, 홀드별 R, 증폭 적용, 놓은 뒤 복귀 |
| | `ReachAmplificationBridge.swift` | `RC_ReachAmp*` C 함수, 최신 측정 결과 로더 |
| `Native/AppUI/ReachMeasure/` (앱) | `ReachWorkspace.swift` | 측정 확정 시 팔마다 `boundaryModel` 생성 → `workspace.json`에 저장 |
| | `ReachWorkspaceStore.swift` | `boundaryModel` 검증, 이 필드가 없는 이전 파일 호환 |
| `Docs/reach-workspace.schema.json` | | `arms[].boundaryModel` 정의 추가 |
| `DYNO unity/Assets/Scripts/ReachAmplification/` | `ReachAmplificationLink.cs` | C# 연결: 좌표 변환, 환측 장갑·접촉점 오프셋, 홀드 동기화, 잡는 동안 고정, 디버그 표시 |
| `DYNO unity/Assets/Scripts/ExperimentalClimb/` | `ClimbXRInput.cs` | 접촉점에만 오프셋을 더하는 연결 지점(`ContactOffsetWorld`). 손목은 실제 값 유지 |
| `DYNO unity/Assets/Scripts/CourseStart/` | `PlaceholderCourseView.cs` | 장갑 생성 직후 위 연결을 장갑 매핑으로 등록 |

앱 타깃은 `import UnityFramework`로 SwiftCore의 public 타입을 써요. Mac 검사는 같은 파일을 한 모듈로 컴파일해요 (`#if canImport(UnityFramework)`).

## 1. 방향별 경계 모델 (`ReachBoundaryModel`)

- **입력:** 기존 `AssumedReachRegion`의 경계 후보 샘플(바깥으로 뻗었다가 돌아오기 전 구간)과 그 중심(구 맞추기로 구한 기하학적 중심, 어깨 관측 아님). 경계 증거를 새로 고르지 않아요.
- **격자:** 중심 기준 방위각·고도각 15° 칸. 칸 **중심**이 세 측정 평면(고도 0°, 방위 0°·±90°) 위에 오도록 맞췄어요.
- **칸 값:**
  - `observed`: 샘플이 있는 칸. 그 칸의 **가장 먼 샘플 거리**를 써요 (안쪽 점은 "닿는다"는 증거일 뿐 경계가 아니에요).
  - `inferred`: 관측 칸에서 30° 이내인 빈 칸. 이웃 관측 칸 중 **작은 반경**을 써요 (측정하지 않은 대각선을 더 멀리 닿는다고 가정하지 않기 위해). 신뢰도 = 1 − 가장 가까운 관측 칸 각도 / 30°.
  - 그 밖은 `unknown`: 반경을 돌려주지 않아요. 모름 ≠ 못 닿음.
- **조회 `radius(toward:)`:** 주변 칸을 가우시안(폭 12°, 25°에서 정확히 0)으로 섞어서, 방향이 바뀔 때 R이 튀지 않아요. 가중치는 신뢰도²라서 관측 칸이 우세해요.
- **`rayDistance(from:direction:)`:** 출발점에서 어떤 방향으로 경계면 `|p − c| = R(dir)`까지의 거리예요. 1cm 간격으로 전진한 뒤 이분법으로 다듬어요. 경계를 만나기 전에 모르는 방향을 지나면 nil이에요.
- 샘플이 있는 칸이 6개 미만이면 `insufficient` 상태가 되고, 증폭은 꺼져요.

## 2. 증폭 흐름 (`ReachBoundaryAmplifier`)

```
손이 쉬는 동안 출발점 s가 손을 따라감
→ (홀드가 있을 때) s가 아래 둘 중 하나일 때만 출발할 수 있음
     ① 측정 경계 안쪽 (경계에서 2cm 이상 안)
     ② 출발 기준점에서 20cm 안
        출발 기준점 = 홀드를 놓은 자리, 또는 장갑이 홀드 표면 10cm 안에 있는 채로 0.3초 멈춘 자리
        추적이 0.2초 넘게 끊기거나 일시정지하면 기준점도 지움
     그 밖(무릎 등 경계 밖)에서는 1:1이고 s는 손을 계속 따라감.
     그래서 손을 내렸다(시야 밖 포함) 다시 올리면, 손이 경계 안에 들어온 자리에서 출발함
→ 주변 홀드 중 하나에 3cm 다가가면 출발 (가장 많이 가까워진 홀드 기준, 홀드가 없으면 경계 중심에서 바깥쪽으로 3cm)
     s에서 30° 넘게 아래에 있는 홀드는 출발 판단에서 뺌 (손을 내리는 동작은 뻗기가 아님)
→ 출발 순간 목표마다 고정:
     R_h = s에서 홀드 방향으로 경계까지 거리 (모르는 방향 → 증폭 안 함)
     |t_h| ≥ R_h − 여유  → 경계·바깥 홀드: Gmax(1.4)
     |t_h| <  R_h − 여유 → 안쪽 홀드: G = 1 (논문 식 적용 안 함)
     여유 = 1cm + 3cm × (1 − 경계 신뢰도)
     홀드가 없으면: s에서 움직인 방향의 경계 교차점이 목표 (끌 수 있음)
→ 매 프레임 목표마다:
     d = m · t̂,  G(d) = 1 + (Gmax − 1)·smoothstep(d / R_h)   (출발점 1 → 경계 Gmax)
     논문 (1) me = m·G  (2) mp = (t̂·me)t̂  (4) α = |mp|/(|t|·G)  (3) ma = α·mp + (1−α)·me
   여러 목표는 의도 가중치(움직임 방향 코사인 softmax)로 섞음
→ 터치·잡기(`endReach`)나 5초 경과 시 종료, 남은 오프셋은 손이 움직인 만큼 줄어듦
```

논문 식 (1)~(4)는 그대로 계산해요. 논문과 다른 점은 다음과 같아요.
- **G:** 논문은 1.4 상수예요. 여기서는 출발점 1 → 경계 1.4로 매 프레임 바꿔 넣어요 (α에서는 G가 약분돼 영향이 없어요).
- **α를 0~1로 제한:** 실제 손이 목표를 지나칠 때 가상 손이 반대쪽으로 튀지 않게 해요.
- **G = 1이면 식을 적용하지 않음:** 안쪽 홀드와 모르는 방향은 1:1이에요. 논문 식은 G = 1이어도 방향 보정이 남아요.
- **목표 여러 개:** 의도 가중치로 섞어요. 논문은 목표가 하나예요.
- **손떨림 필터·속도 제한:** 식은 필터 거친 손 위치로 계산하고, 가상 손 속도는 실제 손의 1.8배까지로 제한해요. 논문에는 필터 이야기가 없어요.
- **출발 위치 제한:** 측정 경계 밖에서 시작하는 움직임과 아래쪽 홀드로 내리는 움직임은 증폭하지 않아요. 논문은 증폭 단계에서 마비 측 팔의 모든 뻗기를 증폭하고, 증폭을 여러 시도에 걸쳐 서서히 넣고 뺐어요.

출발 감지는 데모와 달라요. 데모는 홀드들의 중심점 쪽으로 다가가야 출발했는데, 등반 벽 중간에서는 손 위아래에 홀드가 있어 중심점이 손 높이에 와요. 그래서 위로 뻗어도 출발로 보지 않아 증폭이 꺼졌어요. 지금은 가장 많이 가까워진 홀드 하나를 기준으로 봐요.

출발 위치 제한은 장갑이 튀던 문제 때문에 넣었어요. 무릎에 둔 손이 출발점이 되면 그 자리가 측정 경계 밖이라 R이 0(→ 최소값 5cm)이 되고, 들어 올리는 동작 전체가 G 1.4로 증폭돼 장갑이 약 20cm 앞서 튀어나갔어요.

처음에는 출발 기준점 근처에서만 출발하게 했어요. 그런데 건측·환측을 번갈아 잡는 동안 환측 손을 내려 쉬다가(시야 밖으로 나가기도 함) 다시 뻗으면, 기준점이 없거나 멀어서 1:1이 됐어요. 그래서 측정 경계 안쪽이면 기준점 없이도 출발하게 바꿨어요. 경계 밖에서는 s가 손을 따라가기 때문에 R이 0이 되는 일이 없고, 출발 순간 G는 1이에요.

경계 안에서 출발하게 되면서 손을 내리는 동작이 아래쪽 홀드를 향한 뻗기로 잡혔어요. 그 뻗기가 최대 5초 이어져서 바로 다시 올리는 뻗기가 제대로 증폭되지 않았어요. 코스는 위·위+앞·앞 방향 뻗기만 쓰므로(`PersonalizedCourse.ReachDirection`), s에서 30° 넘게 아래에 있는 홀드는 출발 판단에서 빼요. 옆으로 조금 낮은 홀드(30° 이내)는 그대로 출발할 수 있어요.

**긴 뻗기:** 증폭이 앞서는 거리는 뻗는 거리에 비례해요(논문도 같음). Mac 합성 검사(경계 반경 50cm) 기준으로, 홀드를 잡는 순간 장갑이 실제 손바닥보다 앞선 거리는 다음과 같아요.

| 뻗기 | 뻗는 거리 | 장갑이 앞선 거리 |
|---|---|---|
| 벽 위 홀드 → 40cm 위 홀드 | 40cm | 9–10cm |
| 시야 밖에서 돌아와 가슴 높이에서 출발 | 68cm | 15cm |
| 시야 밖에서 돌아와 배 높이에서 출발 | 83cm | 17cm |

나머지는 데모와 같아요: One Euro 필터, 가상 손 속도 제한(실제 손의 1.8배까지), 놓은 뒤 경로를 따라 복귀, 의도 가중치.

**설계상 결과:** 경계에 놓은 홀드는 실제로 경계의 약 75%까지 뻗으면 닿아요. 경계까지 끝까지 뻗게 하려면 홀드를 약 `R × 1.4`에 놓아야 해요. 홀드 거리 = 원하는 실제 도달 거리 k·R × G(k·R)로 배치하면 증폭과 맞아떨어져요.

## 3. C ABI (`RC_ReachAmp*`)

좌표는 **측정 좌표계**예요: 미터, 원점 = 측정 시작 머리, +x 오른쪽, +y 위, −z 앞. C#은 게임 시작 때의 머리 위치와 수평 정면으로 변환해요: `local = (d·right, d.y, −d·forward)`, `d = p − head`. 측정 때와 같은 자리에 앉아 있다고 가정해요.

| 함수 | 설명 |
|---|---|
| `int RC_ReachAmpLoadLatest(int hand)` | 저장된 최신 완료(비합성) 측정을 불러와요. hand −1 = 환측, 0 왼쪽, 1 오른쪽. 1 = 설치됨, 0 = 없음(증폭 꺼짐) |
| `int RC_ReachAmpModelHand()` | 불러온 경계의 팔(증폭할 손): 0 왼쪽, 1 오른쪽, −1 없음 |
| `int RC_ReachAmpLoadWorkspaceJSON(const char*, int hand)` | `workspace.json` 텍스트에서 불러와요 (개발용 fixture). −1 = 잘못된 JSON |
| `void RC_ReachAmpConfigure(float maxGain, float onsetFraction, float marginBase, float marginExtra)` | 기본값 1.4, 0, 0.01, 0.03 |
| `int RC_ReachAmpSetHolds(const float* centers, const float* radii, int count)` | 홀드 중심(xyz×count)과 반경. 뻗는 중에는 무시돼요 (0 반환) |
| `int RC_ReachAmpUpdate(float x, float y, float z, double time, int tracked, float* out)` | 환측 손바닥 → `out[0..2]` 오프셋(가상 손 − 필터 거친 손바닥, 측정 좌표의 **벡터**), `out[3]` 현재 G. 추적이 안 되면 오프셋 0. 반환: 0 idle, 1 resting, 2 reaching |
| `void RC_ReachAmpSetHolding(int holding)` | 1: 증폭된 손이 홀드를 잡음 → 잡는 동안 오프셋 고정, 0: 놓음 → 손이 움직이는 만큼 서서히 복귀 |
| `void RC_ReachAmpEndReach()` | 잡지 않고 뻗기만 끝낼 때 (현재 C#에서는 사용하지 않음) |
| `void RC_ReachAmpReset()` | 오프셋 즉시 제거 (타이틀 복귀, 일시정지, 재보정) |
| `int RC_ReachAmpBoundaryRayDistance(sx,sy,sz, dx,dy,dz, float* out)` | 홀드 배치·디버그용 경계 거리. `out[0]` 거리, `out[1]` 신뢰도 |

## 4. C# 연결 (`ReachAmplificationLink`)

- 게임 준비(`PlaceholderCourseView.Prepare`)에서 장갑을 만든 직후 `RC_ReachAmpLoadLatest(-1)`로 환측 경계를 불러와요. 없으면 증폭이 꺼지고 장갑은 1:1이에요.
- 좌표: 코스 루트(게임 시작 머리 + 수평 정면, Unity +z 앞)의 로컬 좌표에서 **z 부호만 뒤집어** 측정 좌표로 바꿔요.
- 장갑 매핑(`IGlovePoseMapping`): 환측 손바닥(손목–가운데손가락 시작 관절 중점, 측정과 같은 정의)으로 `RC_ReachAmpUpdate`를 호출하고, 돌려받은 오프셋을 벡터로 바꿔(`TransformVector`, z 부호 반전) **환측 장갑 관절 전체**의 실제 위치에 더해요. 필터 지연이 장갑에 섞이지 않아서 G = 1이면 장갑이 실제 손과 같아요. 건측은 1:1이에요.
- 홀드: 보이는 홀드 위치를 0.2초마다 Swift에 보내요 (반경 6cm). 뻗는 중에는 Swift가 무시해요.
- **잡기 판정:** 환측 손의 접촉점(가운데손가락 끝마디)에 장갑과 같은 오프셋을 더해요 (`ClimbXRInput.ContactOffsetWorld`). **증폭된 장갑이 홀드에 닿으면 잡혀요.** 손목은 실제 값이라 상승량·빠른 당김 판정은 실제 움직임 기준이에요.
- 환측 손이 홀드를 잡으면 `RC_ReachAmpSetHolding(1)`로 오프셋을 고정해요. 당기는 동안 장갑이 홀드에서 미끄러지지 않아요 (홀드와 손이 함께 움직임). 놓으면 `RC_ReachAmpSetHolding(0)`으로 서서히 실제 손으로 돌아와요. 일시정지·카운트다운·완료 때는 `RC_ReachAmpReset`으로 바로 없애요.
- 디버그 표시: 실제 손바닥 위치(흰 점, 오프셋이 있을 때만)와 장갑 위의 `AMP L/R  G 1.23  reaching / offset 4.2 cm` 문구. 증폭이 꺼져 있으면 정면 아래에 `AMP OFF`가 보여요. 기본 폰트에 한글이 없어서 영어로 표시해요. **이 표시(장갑 위 문구, 흰 점, HOLD TEST, 홀드 위 문구)는 Xcode Debug 설정 빌드에서만 보이고, Release 설정이면 만들지 않아요** (`RC_ReachAmpShowsDebug`, #140). 증폭 계산은 두 설정에서 같아요. Release에서는 Xcode 콘솔의 `[ReachAmp] boundary loaded from …; amplifying … hand` 줄로 확인해요 (경계를 어디서 불러왔는지, 어느 손인지).

## 5. 남은 작업

1. **Editor용 C# 대체 구현:** Swift는 Unity Editor에서 돌지 않아요.
2. **실기기 확인:** 경계 정확도, 증폭 체감(Gmax, onset), 여유값, 잡는 동안 고정 오프셋의 자연스러움
3. 결과의 '당긴 홀드'에 증폭으로 잡은 홀드를 따로 표시할지 결정

## 6. 한계

- 경계는 **관찰된 손 경로의 근사**예요. 최대 신전을 확인하지 않았고(`maximumExtensionVerified = false`), 임상 ROM이 아니에요.
- 중심은 구 맞추기로 구한 기하학적 중심이에요. 실제 어깨가 아니에요.
- 추정 칸은 보수적으로 작게 잡지만 여전히 추정이에요. 뇌졸중 환자의 대각선 결손(공동운동)은 반영하지 못해요.
- 손이 측정 경계 밖에 있으면, 홀드를 잡았다 놓은 자리나 홀드 앞에서 0.3초 멈춘 자리 근처가 아닌 한 1:1이에요.
- 무릎이 측정 경계 안이면 무릎에서 바로 출발해요. 이때는 뻗기가 길어서 장갑이 더 많이 앞서요(위 표).
- 무릎이 아래쪽 홀드 표면 10cm 안에 있는 채로 쉬면 그 자리도 출발 기준점이 될 수 있어요.
- 벽을 따라 손을 똑바로 내리면 옆쪽의 조금 낮은 홀드(30° 이내)를 향한 뻗기로 잡힐 수 있어요.
- 증폭 계산에 필터 거친 손을 쓰기 때문에, 빠르게 움직이는 동안에는 실제 손 기준 논문 식과 3–5cm 차이가 남아요 (손떨림을 증폭하지 않기 위한 의도된 차이).
- 15°, 30°, 1cm/3cm, 3cm 출발, 경계 안쪽 2cm, 아래 30°, 출발 기준점 20cm/10cm/0.3초 등은 모두 검증되지 않은 엔지니어링 값이에요.

## 검증

```bash
python3 Tests/check_reach_amplification.py   # 이번 기능
python3 Tests/check_reach_workspace.py        # 기존 측정·저장 (새 SwiftCore 파일 포함하도록 갱신)
python3 Tests/check_assumed_region.py
python3 Tests/check_reach_data_flow.py
python3 Tests/check_reach_parity.py
python3 Tests/check_reach_data_flow_audit.py --output <새 폴더>
```

`check_reach_amplification.py`가 확인하는 것:
- 논문 식 (1)~(4)가 직접 계산값과 일치하는지, G(d) 램프
- 경계 모델: 관측·추정·모름, 매끄러움, 보수적 보간, ray 거리
- 증폭 시나리오: 안쪽·경계·모르는 방향 홀드, 홀드 없음, 가상 손 연속성과 복귀
- 등반 벽 중간(손 위아래에 홀드): 위로 뻗으면 출발·증폭, 손을 몸 쪽으로 당기거나 홀드만 움직일 때는 출발하지 않음
- 출발 위치: 무릎(경계 밖)에서 들어 올리기, 놓은 뒤 무릎까지 내렸다 바로 올리기, 번갈아 잡는 중 시야 밖에서 돌아오기(그사이 벽이 내려감)는 경계 안에 들어온 자리에서 G ≈ 1로 출발해 증폭되고, 경계 밖 구간은 1:1. 돌아온 뻗기에서 장갑이 실제 손보다 먼저 경계 밖 홀드를 잡음. 손을 내리는 동작·바로 아래 홀드로 내리기는 출발 아님, 옆으로 조금 낮은 홀드는 출발. 경계 밖 홀드 앞에서는 0.3초 쉬어야 출발. 출발점은 실제 손 위치
- 데이터 연동: 합성 측정 fixture로 `workspace.json` 생성·저장·불러오기, 스키마 키 일치, 최신 측정 로더, C ABI (오프셋 출력이 필터 거친 손 기준인지, 추적이 안 되면 0인지)

Mac 합성 검사이고 Vision Pro 추적과 Unity 호출 경로는 포함하지 않아요.
