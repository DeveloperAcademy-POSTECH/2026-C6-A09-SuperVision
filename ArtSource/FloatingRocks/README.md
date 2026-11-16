# Blender 바위 원본

- Course.blend는 하단 8개·상단 9개·접근석 1개와 원뿔대형 홀드 받침을 포함합니다.
- Tutorial.blend는 정상 외곽과 넓이 11.15㎡를 유지한 튜토리얼 바위이며 전용 텍스처를 포함합니다.
- 게임은 DYNO unity/Assets/Resources/FloatingRocks 안의 Unity Mesh .asset 및 JPG를 읽습니다. Blender 원본은 편집용입니다.
- 본 코스는 바위 좌표에 돌무늬를 투영하며 튜토리얼은 메시의 UV와 TutorialStone.jpg를 사용합니다.
- 배치는 FloatingRockLibrary.Assemble에서 홀드 묶음 첫 좌표에 맞추고, 개인화 점프 경계에서는 바위 본체만 잘라 필러 끝을 보존합니다.
- 최종 정상의 `Upper08.asset`에서는 옛 갈색 깃대·노란 표식의 독립된 90개 정점과 30개 삼각형을 제거했습니다. `Course.blend` 원본에서 다시 내보낼 때도 이 두 장식을 제외해야 하며, 바위 본체와 홀드 받침은 유지합니다.
