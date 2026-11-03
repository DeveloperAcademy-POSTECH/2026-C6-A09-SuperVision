# 디오라마 미니맵 (#68)

제공된 DYNO_Diorama.fbx는 Art/Minimap에 보존한다. Resources/DioramaMinimap.prefab은 모델·프로젝트 재질·DioramaMapAsset의 로컬 경로를 묶은 표시 에셋이다. 모델 교체 시 이 프리팹의 스케일/바닥 중심 및 경로만 다시 조정한다. 게임 진행 데이터와 완료 규칙은 MountainMapPublisher가 그대로 공급한다.

초기 프리팹은 DioramaMinimapSetup.Run으로 생성했다. 임포트 높이0.501m를 로컬1.7로 정규화하고 기존 표시 배율0.175를 적용하여 깃발 포함 약29.8cm다. 외부 텍스처 없이11개 색상 재질을 URP Lit로 연결했다. 경로는 절벽 MeshCollider의 앞면으로 raycast하여 생성하고 collider는 저장 전에 제거한다. 경로는 개략 진행 표시이며 실제 홀드의 축소본이 아니다. 기존 모델의 빨간 정상 깃발을 사용한다.

일시정지 설정의 ‘미니맵이 나를 향하게’는 위치를 고정한 채 Y축 회전만 조절한다. 0%는 초기 방향,100%는 사용자 머리 위치를 향하는 방향,25%는 그 사이 회전각의25%다. 회전 속도가 아니라 각도 비율이며 시간 독립 exponential smoothing을 별도로 적용한다. 끄면 초기 방향으로 부드럽게 돌아간다. 기본 꺼짐/초기25%는 비교용 값이다.

Swift UserDefaults: DYNO.Minimap.billboardEnabled(bool), DYNO.Minimap.billboardAmount(double). RC_MinimapBillboardAmount()->float는 꺼짐0,켜짐0..1을 반환하며 비유한값은0으로 처리한다. Unity는 Camera.main의 위치를 읽어 표시 회전만 바꾼다. 높이/진행/카메라/게임 입력에는 쓰지 않는다.

검사: DioramaMinimapChecks.Run — 프리팹/경로 끝점,0/25/50/100% 회전각,수직 유지,머리가 바로 위에 있는 퇴화 조건. 실제 기기 가독성/성능은 별도 확인한다.

회전 목표는 시선 벡터가 아니라 카메라(머리)의 위치다. 제자리에서 고개 방향만 바꾸는 것과, 몸/머리를 옆으로 이동해 보는 각도가 달라지는 것을 구분한다. 비교 영상은 후자의 모의 이동이다. 새 모델 재질은 원본 색상의 URP Lit 불투명 재질이며 기존 절차형 산의80% 알파 셰이더는 새 모델에 적용하지 않았다. 해당 투명도 동등성/실기기 가독성은 후속 확인 대상이다.
