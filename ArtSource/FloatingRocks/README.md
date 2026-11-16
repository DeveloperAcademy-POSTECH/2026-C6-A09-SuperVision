# Blender 바위 원본

- Course.blend는 하단 8개·상단 9개·접근석 1개와 원뿔대형 홀드 받침을 포함합니다.
- Tutorial.blend는 정상 외곽과 넓이 11.15㎡를 유지한 튜토리얼 바위이며 전용 텍스처를 포함합니다.
- 게임은 DYNO unity/Assets/Resources/FloatingRocks 안의 Unity Mesh .asset 및 JPG를 읽습니다. Blender 원본은 편집용입니다.
- 본 코스는 바위 좌표에 돌무늬를 투영하며 튜토리얼은 메시의 UV와 TutorialStone.jpg를 사용합니다.
- 배치는 FloatingRockLibrary.Assemble에서 홀드 묶음 첫 좌표에 맞추고, 개인화 점프 경계에서는 바위 본체만 잘라 필러 끝을 보존합니다.

## #216 튜토리얼 비교 실험
- 런타임 BuildIslands에서 바깥쪽 좌우 각각 0.5m를 평면으로 잘라내고 옆면을 닫습니다. 남은 삼각형 표면은 압축하지 않아 홀드 지지면 좌표를 유지합니다. Blender 원본은 보존합니다. 전체 폭은 약 4.34m→3.34m이고 정상 윗면에도 같은 변형을 적용합니다.
- 튜토리얼 재질은 _UseRockUV=2의 clean-region triplanar projection을 사용합니다. TutorialStone 이미지의 늘어진 padding 띠를 피한 영역을 mirrored sampling하고 cell별 offset을 부드럽게 혼합합니다. _RockUVTiling은 일시정지 비교값(기본4)을 따릅니다. 일반 부유 돌의 투영 경로는 유지합니다.
- 기존 authored UV atlas를 단순 반복하면 padding 띠가 노출되므로 새 경로로 교체했습니다. 새 경로의 실기기 성능/체감은 별도 확인이 필요합니다.
