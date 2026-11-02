# 가동범위 경계 기반 손 증폭 (#44)

측정한 방향별 가동범위 경계를 기준으로, 환측 손이 경계 근처로 갈수록 가상 손을 앞서 보내는 증폭이에요. 증폭 식은 Rubio Ballester et al. (JNER 2015) 논문의 식 (1)~(4)를 그대로 써요. 원본 구현은 `Rehabilitation/ReachAmplification`(AmplificationDemo)이고, 이 저장소로 옮기면서 **가동범위 R만 "숫자 하나"에서 "측정한 방향별 경계"로 바꿨어요.**

> 상태: Swift 계산과 C ABI만 구현했어요. **Unity C# 호출(`DllImport`), 잡기 판정·장갑 연결, Editor용 C# 대체 구현은 아직 없어요.** 실기기 검증도 하지 않았어요.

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
→ 홀드 쪽(홀드가 없으면 경계 중심에서 바깥쪽)으로 3cm 다가가면 출발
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

논문과 다른 점은 G 하나예요. 논문은 G=1.4 상수이고, 여기서는 출발점 1 → 경계 1.4로 매 프레임 바꿔 넣어요. 식의 형태는 같아요.

나머지는 데모와 같아요: One Euro 필터, 가상 손 속도 제한(실제 손의 1.8배까지), 놓은 뒤 경로를 따라 복귀, 의도 가중치.

**설계상 결과:** 경계에 놓은 홀드는 실제로 경계의 약 75%까지 뻗으면 닿아요. 경계까지 끝까지 뻗게 하려면 홀드를 약 `R × 1.4`에 놓아야 해요. 홀드 거리 = 원하는 실제 도달 거리 k·R × G(k·R)로 배치하면 증폭과 맞아떨어져요.

## 3. C ABI (`RC_ReachAmp*`)

좌표는 **측정 좌표계**예요: 미터, 원점 = 측정 시작 머리, +x 오른쪽, +y 위, −z 앞. C#은 게임 시작 때의 머리 위치와 수평 정면으로 변환해요: `local = (d·right, d.y, −d·forward)`, `d = p − head`. 측정 때와 같은 자리에 앉아 있다고 가정해요.

| 함수 | 설명 |
|---|---|
| `int RC_ReachAmpLoadLatest(int hand)` | 저장된 최신 완료(비합성) 측정을 불러와요. hand −1 = 환측, 0 왼쪽, 1 오른쪽. 1 = 설치됨, 0 = 없음(증폭 꺼짐) |
| `int RC_ReachAmpLoadWorkspaceJSON(const char*, int hand)` | `workspace.json` 텍스트에서 불러와요 (개발용 fixture). −1 = 잘못된 JSON |
| `void RC_ReachAmpConfigure(float maxGain, float onsetFraction, float marginBase, float marginExtra)` | 기본값 1.4, 0, 0.01, 0.03 |
| `int RC_ReachAmpSetHolds(const float* centers, const float* radii, int count)` | 홀드 중심(xyz×count)과 반경. 뻗는 중에는 무시돼요 (0 반환) |
| `int RC_ReachAmpUpdate(float x, float y, float z, double time, int tracked, float* out)` | 환측 손바닥 → `out[0..2]` 가상 손바닥, `out[3]` 현재 G. 반환: 0 idle, 1 resting, 2 reaching |
| `void RC_ReachAmpEndReach()` | 가상 손이 홀드에 닿거나 잡았을 때 호출 |
| `void RC_ReachAmpReset()` | 오프셋 즉시 제거 (타이틀 복귀, 일시정지, 재보정) |
| `int RC_ReachAmpBoundaryRayDistance(sx,sy,sz, dx,dy,dz, float* out)` | 홀드 배치·디버그용 경계 거리. `out[0]` 거리, `out[1]` 신뢰도 |

## 4. 남은 작업

1. **C# 연결:** `DllImport` 선언, 게임 시작 시 `RC_ReachAmpLoadLatest`, 손 좌표 변환, 매 프레임 `RC_ReachAmpUpdate`.
2. **적용 지점:** 잡기 판정의 `ClimbHandFrame.contact`와 장갑 `IGlovePoseMapping`(현재 Identity)에 같은 오프셋을 적용하고, 상승량(`VerticalClimbMotor`)은 실제 손으로 계산해요. 잡는 동안 오프셋 처리 방식도 정해야 해요.
3. **Editor용 C# 대체 구현:** Swift는 Unity Editor에서 돌지 않아요.
4. **실기기 확인:** 경계 정확도, 증폭 체감(Gmax, onset), 여유값

## 5. 한계

- 경계는 **관찰된 손 경로의 근사**예요. 최대 신전을 확인하지 않았고(`maximumExtensionVerified = false`), 임상 ROM이 아니에요.
- 중심은 구 맞추기로 구한 기하학적 중심이에요. 실제 어깨가 아니에요.
- 추정 칸은 보수적으로 작게 잡지만 여전히 추정이에요. 뇌졸중 환자의 대각선 결손(공동운동)은 반영하지 못해요.
- 15°, 30°, 1cm/3cm, 3cm 출발 등은 모두 검증되지 않은 엔지니어링 값이에요.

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
- 데이터 연동: 합성 측정 fixture로 `workspace.json` 생성·저장·불러오기, 스키마 키 일치, 최신 측정 로더, C ABI

Mac 합성 검사이고 Vision Pro 추적과 Unity 호출 경로는 포함하지 않아요.
