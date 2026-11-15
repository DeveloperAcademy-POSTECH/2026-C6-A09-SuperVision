# #190 배경용 부유섬

## 반영 범위

- `Assets/Art/SkyIslands`: 제공받은 FBX·BaseColor·Normal 3세트, URP Lit 재질.
- `Assets/Resources/SkyIslands`: 1m 기준으로 정규화한 모델 Prefab 3개와 실제 배치 `Backdrop.prefab`.
- `ForestClimbEnvironment`: 기존 밧줄 상승 비율을 배경 표시 컴포넌트로 전달한다.
- `SkyIslandBackdrop`: 상승 50%부터 95%까지 SmoothStep으로 페이드 인한다. 상승 값이 그대로면 표시도 유지한다.
- 숲·안개·EXR 전환, 원본 EXR, 기존 Scene, 홀드, 이동 경로, 게임 판정은 변경하지 않는다.
- 충돌체가 없는 장식이다. 별도의 섬 부유 애니메이션은 추가하지 않았다.

## 첫 배치 (조정 가능한 초기안)

배경 공개 시 머리 위치를 원점으로 고정하고 코스 정면 방향을 기준으로 배치한다.
이후 고개를 돌리더라도 섬이 시선을 따라오지 않는다. 내려가는 숲 지형의 위치 변화도 따라가지 않는다.
세 모델을 각각 4개씩 총 12개 사용한다. 각도 간격·높이·거리·모델 회전을 달리하여 규칙적인 고리처럼 보이지 않도록 배치했다.
정면 중앙은 홀드가 보이는 통로로 비워두고, 좌우와 뒤쪽까지 360도로 분산한다.
최대 수평 폭은 6~13m, 수평 거리는 35~68m, 머리 기준 높이는 -8~+14m인 초기안이다.
위치·크기·회전은 `Backdrop.prefab`에서 조정할 수 있다.
명시적인 `Apply 360 layout` 메뉴는 배치를 초기안으로 교체한다. 일반 모델 Bake는 기존 배치를 보존한다.

## 전체 빌드 없이 확인·배치하기

1. Unity 메뉴 `Tools > SuperVision > Sky Islands > Open layout preview`를 연다. Play는 필요 없다.
2. `밧줄 상승 비율`로 섬의 숨김·페이드를 확인하고 `둘러보기`로 좌우·상하를 확인한다.
3. `배치 Prefab 열기`를 누른다. Prefab Mode에서 Island_01~03의 Transform Position/Rotation/Scale을 조절하고 저장한다.
4. 미리보기의 `배치 새로고침`을 누른다. 이 Prefab은 제품에서도 그대로 사용한다.
5. `이미지 저장`으로 현재 시점을 PNG로 저장할 수 있다.

기준 모델은 수평 최대 폭이 1m라서 균등 Scale 8은 수평 최대 폭 8m를 뜻한다.
Prefab Mode에서 섬 루트의 Transform만 바꾸면 모델 재가공은 필요 없다.
`Bake supplied models`는 원본 수입/정규화 도구이며 기존 Backdrop 배치가 있으면 덮어쓰지 않는다.

미리보기는 실제 Prefab·URP 재질·EXR 하늘을 렌더링한다. 최종 하늘을 고정해서 보여주므로
숲과 상승 안개의 전체 전환, 실제 기기의 조명·노출·양안 깊이·성능은 재현하지 않는다.
기존 게임을 실행하면 실제 전환 중에 표시 여부를 확인할 수 있다.

## 수행한 검증

- Unity 6000.3.27f1 Editor 스크립트 컴파일 및 실제 미리보기 렌더링 확인.
- `Tools > SuperVision > Sky Islands > Preview supplied models`: 세 모델의 텍스처 연결·1m 정규화·충돌체 없음 검사 통과.
- `Verify and capture layout`: 12개 배치, 모델당 4개, 360도 최대 빈 각도 60° 이하, 안전 거리·하늘 돔 내부, 충돌체 없음, 숲/중간/완전 표시/초기화, 원본 재질 비변경, 반복 표시 시 재질 재할당 없음, Preview Scene 빌드 목록 미추가 검사 통과.
- 미리보기 창에서 상승 비율 0과 1을 직접 조절하여 섬 숨김/표시 확인.
- 360도 확장 후 전방/우측/후방/좌측(0/90/180/270°)을 실제 Unity에서 렌더링하여 확인.
- 복사한 FBX·PNG 9개가 제공된 원본과 SHA-256 일치.
- 기존 `python3 Tests/check_forest_visibility_optimization.py`는 숲 바위 occlusion 설정 검사에서 실패한다.
  수정 전 HEAD 파일들을 사용해도 동일하게 실패함을 재현했다. 이번 작업에서 이 Scene이나 기존 검사 조건은 변경하지 않았다.
- visionOS 전체 빌드, 실제 게임의 전환 통합 실행, Vision Pro 가독성·겹침·성능은 미검증.

## 깊이 렌더링 수정 (2026-11-14)

- 완전 표시 후에도 Transparent/ZWrite Off였던 회귀를 재현했다. 세 모델 모두 뒤쪽 삼각형이 앞쪽을 덮어 보였다.
- `SkyIslandBackdrop`은 실행 중 자신이 소유한 색 재질에 ZWrite On을 적용한다. URP가 검증하는 원본 투명 재질과 분리한다.
- 페이드 중에는 같은 Mesh와 Transform을 공유하는 `SkyIslandDepth`가 가장 가까운 면의 깊이를 먼저 기록한다. 그 뒤 기존 URP Lit 색상·Normal Map·알파를 적용한다.
- 깊이 패스는 panorama(2980) 뒤, 섬 색상(3000) 앞인 2990에서 실행한다. 색을 그리지 않으며 XR instancing/stereo 매크로를 사용한다.
- 숨김/초기화 때 깊이 렌더러도 비활성화한다. 완전 표시 상태에서는 추가 깊이 그리기를 끄고 색 패스만 깊이를 기록한다.
- 12개 배치, 표시 시점, 원본 FBX/PNG/EXR, Scene 및 게임 판정은 변경하지 않았다.
- `Tools > SuperVision > Sky Islands > Verify depth and fade rendering`: 기존 깨짐 재현 / 실제 수정의 50% 페이드 / 완전 표시를 세 모델 모두 동일 카메라·조명으로 캡처했다. 삼각형 깨짐 제거와 페이드 유지 확인.
- 기존 배치·페이드 검사에 깊이 shader 오류, queue 순서, 공유 mesh·동일 transform, 숨김/재설정 시 깊이 비활성화, 반복 전환 시 렌더러 수 유지 검사를 추가했고 Unity Editor에서 통과했다.
- 진단용 `HOLD TEST` 글씨 중첩은 별도 현상으로 이번 수정에 포함하지 않았다.
- 기존 Xcode export는 갱신하지 않았다. visionOS 전체 재빌드 및 Vision Pro의 양안 표시·성능은 후속 실기기 확인이 필요하다.
