# 3D 산 미니맵 (#29)

일시정지 아래 산 모형으로 현재 가상 등반 높이와 정상까지의 진행을 보여줍니다. 산과 경로는 진행을 설명하는 모형이며 실제 홀드 배치나 개인별 가동범위 지도가 아닙니다.

## 역할과 연결

- `MountainMapGeometry`: Unity에서 저폴리 산 삼각형과 표면 경로를 생성합니다. 모델 좌표는 +Y 위, +Z 관찰자 방향이며 월드/XR 좌표가 아닙니다.
- `MountainMapProgress`: 유효한 목표에 대해 승인된 상승량/목표를 0–1로 변환합니다. 목표 없음·비유한 값은 무효입니다.
- `MountainMapPublisher`: `DevelopmentCourseController`와 같은 오브젝트에서 등반 엔진의 `Motor.Height`와 `Layout.GoalHeight`를 읽습니다. 게임 입력·그립·엔진 상태를 변경하지 않습니다.
- `MountainMinimapPlugin.swift`: 코스 교체 때 도형 JSON을 받고 진행값을 최대 10Hz로 받는 잠금 보호 최신 메모리 상태입니다. 별도 UserDefaults·파일·손 추적 세션을 만들지 않습니다.
- `MountainMinimapView`: 같은 SwiftUI 일시정지 창 안의 RealityView에 Unity의 삼각형과 경로를 표시합니다. Unity Metal 화면에 별도의 미니맵 좌표를 추정해 놓지 않으므로 두 UI의 공간 기준이 같습니다. 새로운 WindowGroup은 없습니다.

## 생명주기와 확장

코스가 바뀌면 도형과 진행을 초기화합니다. 멈춘 엔진 높이를 그대로 읽으므로 휴식 중 위치는 유지됩니다. 타이틀 복귀·비활성화 시 진행을 비우며 기존 창 생명주기로 뷰가 정리됩니다.

Unity에서 만드는 도형 데이터, 네이티브 렌더링 어댑터, 창 내부 배치를 분리했습니다. 디자이너 에셋 도입 시 렌더링 어댑터와 경로를 교체할 수 있습니다. 현재는 고정 크기/방향이며 호버·이동·회전·확대·사용자 위치 선택과 충돌/입력 타깃 컴포넌트는 추가하지 않습니다. 시스템 창 자체의 동작을 별도 게임 기능으로 설명하지 않습니다.

향후 포복/여러 구간이 연결되면 단순 높이 비율을 구간 진행 계약으로 확장해야 합니다. 실제 움직임 증폭을 도입하더라도 표시는 게임이 인정한 가상 등반 높이를 따릅니다.

## 브리지 계약

- `RC_MinimapGeometry(const char*)`: UTF-8 JSON(version=1, vertices[{x,y,z}], triangles[int], route[{x,y,z}]); 빈 문자열은 정리입니다. 동기 호출 안에서 복사합니다.
- `RC_MinimapProgress(float height, float goal, int active)`: 단위 m, active=1만 유효합니다. 다른 값/비정상 수치/0 이하 목표는 비활성화합니다.
- SwiftUI는 공개 `MountainMinimapTransport.snapshot()`을 통해 일관된 스냅샷을 읽습니다.

이는 개발용 게임 흐름에만 연결합니다. 케빈 측정·헨젤 홀드 원본·게임 결과 저장 스키마는 변경하지 않습니다.
