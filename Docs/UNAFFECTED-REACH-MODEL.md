# #73 건측 인식 시점 리치와 모델 기반 추정

## 측정과 추정의 구분

환측 선택 → 앉아서 양팔을 최대한 앞으로 뻗도록 안내 → 양손의 관절 유효성·최신성 확인 → **동시에 유효한 인식 패킷에서 건측 손 위치 한 번 기록** → 모델 계산·원자적 저장 → 환측 세 동작으로 진행한다. 다시 팔을 뻗는 건측 측정 화면이나 건측 궤적 수집은 없다.

손 위치는 기존 손목/중지 시작 관절의 중점이다. 측정 좌표는 기존 initialHead 기준 `+x 오른쪽, +y 위, -z 전방`, m 단위다. 양손 각각의 원본 timestamp와 추적 플래그, 인식 시각, 고정 머리 frame을 저장한다. recognitionHands의 두 항목은 한 인식 시점의 양손 검증용 위치이며 시계열이 아니다. 손이 없거나 오래됐거나 미래 timestamp이거나 비유한 위치·후방 위치·교차한 손의 자세이면 인식을 완료하지 않고 다시 안내한다. 두 손의 유효성은 독립적으로 갱신한다.

전방 거리 `d_forward = -p.z`와 머리-손 거리 `norm(p)`를 저장한다. **어느 것도 실측 팔 길이가 아니다.** 최대한 뻗도록 안내했지만 어깨·팔꿈치 관절은 관측하지 않으므로 `maximumExtensionVerified=false`다. 양손 검출을 완전 신전 검증으로 해석하지 않는다.

## 확인한 연구 및 공개 구현

1. [DAS3 모델 소스, 고정 리비전 d6f2ff0](https://github.com/dasproject/DAS3/blob/d6f2ff0d49ada37bd6c3c1edbacc101ea8d9af92/model/das3.osim): 실제 XML의 GH_y/GH_z/GH_yy/EL_x 범위, 회전축, hu/ur/rc 관절 offset을 확인해 수치 prior로 사용했다. 개발자는 Ton van den Bogert, Dimitra Blana, Ed Chadwick이며 저장소 라이선스는 Apache-2.0이다. 원본 시뮬레이터나 근육 동역학 코드를 복사/실행하지 않고 **4 DOF 고정 어깨의 단순화한 FK prior**를 구현했다. [저장소 README와 Chadwick et al. 2014 참조](https://github.com/dasproject/DAS3/blob/d6f2ff0d49ada37bd6c3c1edbacc101ea8d9af92/README.md).
2. [Wu et al. (2005), ISB 상지 JCS 권고](https://doi.org/10.1016/j.jbiomech.2004.05.042): 해부학적 좌표계/회전 정의를 명시해야 하는 근거다. 이 권고가 개인별 관절 범위나 머리-어깨 offset을 제공하는 것은 아니다. 본 구현의 source Y-Z-Y 순서는 DAS3 파일에서 확인했다. 머리·손만으로 ISB의 GH/흉곽 해부학 좌표계를 실측했다고 주장하지 않는다.
3. [Pei et al., biomechanical simulation/point-cloud framework, DOI 10.54941/ahfe1007798](https://openaccess.cms-conferences.org/publications/book/978-1-964867-99-1/article/978-1-964867-99-1_8): 공개 초록에서 관절 제한 내 자세 샘플링 → FK → 점군 방법을 확인했다. 논문의 수치 ROM이나 comfort 비율은 사용하지 않았다.
4. [Kurillo et al. (2013)](https://pubmed.ncbi.nlm.nih.gov/24284552/): 실제 움직임의 관측 기반 reachable workspace 연구로 검토했다. 이번 건측의 한 점 기반 모델을 이 연구의 실측 방법/임상 검증 결과와 동일시하지 않는다.
5. [OpenSim Arm26](https://github.com/opensim-org/opensim-models/blob/d9b05d470b1a481c222372c85b75772faf8f7792/Models/Arm26/arm26.osim): 공개 파일을 확인했으나 2 DOF 모델을 임의로 3D로 확장하지 않기 위해 수치 prior로 채택하지 않았다.

DAS3의 추출 수치, 좌표 이름, 원본 SHA256은 `UNAFFECTED-REACH-SOURCES.json`에 보관한다. 연구의 ROM은 일반 모델의 범위이며 환자에게 확인된 ROM이 아니다.

## 모델, 보정, 수식

입력 `p`는 건측의 한 번 측정한 머리 기준 중점이다. 어깨는 다음과 같은 **명시적이며 미검증인 기하 prior**로 추정한다.

`S = (p.x, p.y, 0)`

이는 안내한 정면 뻗기에서 손과 어깨가 같은 lateral/height에 있다는 가정과, GH 깊이를 초기 머리 coronal plane에 두는 가정이다. 어깨를 HandTracking으로 직접 측정한 것이 아니며, 실제 어깨 깊이·자세가 다르면 결과가 달라진다.

DAS3 source 좌표는 X anterior, Y superior, Z right로 사용한다. 오른팔 source → 프로젝트 좌표는 `(X,Y,Z) -> (Z,Y,-X)`, 왼팔은 x를 반사한다. 저장된 모든 출력은 프로젝트의 기존 머리 좌표계다. 머리 reference를 만들 때는 기존 좌표계 생성 함수를 그대로 호출한다.

`R_sh = Ry(q0) Rz(q1) Ry(q2)`

`R_el = axisAngle(normalize(0.99976612, 0.008446, -0.019909), q3)`

`u = (0,-L_upper,0), f = (0,-L_distalProxy,0)`

`hand = S + sourceToHead(R_align R_sh (u + R_el f))`

`elbow = S + sourceToHead(R_align R_sh u)`

DAS3 hu offset norm을 reference upper length로 사용한다. distal reference는 `ur.offset + Ry(PS_y default) rc.offset`의 norm이다. distal은 wrist/capitate proxy여서 실측 전완 또는 손목-중지 중점과 동일하지 않다. 그 불일치도 scale 가정에 포함된다.

가정한 calibration 자세는 source `q_ref = [0, 1.4661, 0, 0.08726646]` rad다. 마지막 값은 source의 **5도 팔꿈치 reference**이며 피검자의 실제 각도로 판정하지 않는다. `v_ref = FK(q_ref, referenceLengths)`를 계산하고,

`scale = norm(p-S) / norm(v_ref)`

로 두 reference 분절을 함께 보정한다. `R_align`은 reference endpoint 방향을 source 전방 X로 맞추는 최소 회전이다. 이 회전과 reference 자세도 단일 벡터로 해부학 방향을 관측할 수 없다는 점을 보완하는 prior다. 그 결과는 **estimated upper/link lengths**로 저장되며, 실제 팔꿈치가 펴졌다고 가정해 전방 거리를 실제 분절 길이의 합으로 기록하지 않는다. reference 팔꿈치가 0도가 아니므로 추정 링크 길이의 합도 보정한 어깨-손 거리와 다르다.

## 범위와 점군

DAS3에서 확인한 rad 범위다. 원본 Coordinate의 clamped는 false이므로 이 숫자를 원본 시뮬레이터의 강제 물리 stop이나 개인별 정상 ROM이라고 주장하지 않는다. 본 단순 모델에서 명시적인 샘플링 prior 제한으로 적용한다.

DAS3 range 메타데이터:

| source 좌표 | 하한 | 상한 |
|---|---:|---:|
| GH_y | -2.9671 | 3.0543 |
| GH_z | -0.5236 | 1.4661 |
| GH_yy | -3.0892 | 3.1241 |
| EL_x | 0.08726646 | 2.44346095 |

기본 interval은 `[12,8,8,8]`로 9,477개 grid 자세와 reference 자세를 평가한다. 범위를 넘는 설정은 거부한다. 어깨 girdle, 손목과 pronation은 고정한다. 샘플 endpoint와 팔꿈치가 추정 어깨의 coronal plane 앞에 있는 자세만 남긴다. 이는 posterior 몸통 침범을 줄이는 보수적 평면 clipping일 뿐, 실제 몸통·머리의 충돌 검사나 결합 관절 제한의 완전한 대체가 아니다.

결과는 `{position, jointAngles[4]}`의 순서가 고정된 점군이다. 각 점에는 FK를 재현할 관절 각도가 있다. convex hull, 내부 체적 채우기, 관측하지 않은 방향을 실제 측정으로 표시하기는 하지 않는다. `clinicallyValidated=false`, `fullDirectionalCoverage=false`, `evidence=modelBasedEstimateFromSingleRecognitionPose` 및 가정을 저장한다. grid 해상도와 clipping은 완전한 공간 재구성을 보장하지 않는다.

## 저장 및 호환성

- 기존 v1 양팔, v2 `affected-three-plane-v1`의 의미와 `ReachMeasurements/v1` 저장 경로는 유지한다.
- 건측은 별도 attempt의 schema v3 `unaffected-forward-kinematics-v1`이다. raw.json의 `forwardReach`에 실제 한 시점 측정과 유효성, `kinematicParameters`에 prior 설정을 저장한다. 양팔 trajectory/report 배열은 비어 있다.
- 같은 revision의 workspace.json에는 별도 `modeledReach`를 저장한다. 관측 graph, assumedRegion, boundaryModel로 바꾸지 않는다. 모델 ID/버전, source revision, 어깨 추정, 링크 추정 길이, 각도 범위, 보정값, 가정, 점군을 포함한다.
- 기존 revision/hash/previousRevision, 저장 실패 retry cache를 재사용한다. 모델 계산과 파일 저장은 store actor에서 실행한다. **커밋 성공 전에는 환측으로 넘어가지 않는다.** 중단하면 snapshot을 보존하고 자동 전환하지 않는다. 앱/공간을 다시 열어 과거 좌표를 실측 진행에 복구하지 않는다.
- 환측은 새 v2 attempt로 시작한다. sessionID로 한 흐름을 연결하되 attemptID와 raw/result는 분리한다. 자동 정상 전환에서만 같은 head frame을 유지한다. 건측 측정값과 모델 샘플은 환측 세 동작 계산에 넣지 않는다.
- Unity Reader는 v1/v2/v3를 구분해 읽는다. 게임의 ReachBoundaryStore는 v3 건측 모델을 명시적으로 제외한다. 공의 범위/경로나 클라이밍 동작에 이 모델을 연결하지 않았다.

## 해석 한계

한 점으로 실제 어깨 위치, 상완/전완 길이, 실제 팔꿈치 각도, 관절 ROM, 몸통 보상, scapulohumeral coupling을 식별할 수 없다. 생성되는 것은 위 가정에 조건부인 운동학 prior다. 실제 측정 공간, 개인별 최대 reach envelope 또는 임상적으로 검증된 공간이 아니다. 정확도 검증에는 독립적인 어깨/팔꿈치·분절 보정, 모션 캡처 비교 및 Vision Pro 실기기 검증이 필요하다. 추정 어깨 깊이와 calibration 자세에 대한 민감도도 후속 검증 대상이다.
