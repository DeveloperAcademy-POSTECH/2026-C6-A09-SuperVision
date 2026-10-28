# 세 동작 수동 측정 시작하기

현재 작업 원본은 Desktop의 `2026-C6-A09-SuperVision` 저장소입니다. 아래 `DYNO unity`를 Unity 6000.3.27f1로 엽니다.

1. **Tools → SuperVision → Measurement → Open Step 1 Preview**.
2. `Reach Measurement Step 1`의 **Use Three Movement Flow**가 켜져 있는지 확인합니다.
3. **Play** → Inspector에서 손 선택 → **Start / freeze head reference**.
4. 손 인식 2초와 준비 3초 후 WASDQE로 모의 손을 움직입니다.
5. **N** 또는 **이 동작 마치기 / 다음**으로 세 동작을 마칩니다. 각 동작 전 준비 3초 동안은 기록하지 않습니다.
6. 완료 후 **Save JSON / Enter**. T는 누락 모의, Space는 시작/전체 종료, Backspace는 초기화입니다.

Editor는 가상 손입니다. 기기에서는 같은 흐름을 기존 SwiftUI 창의 버튼으로 조작합니다. 실제 관절/공간 검증은 Vision Pro에서 별도로 해야 합니다.

자동 왕복 완료·주변 공간 검사·범위 계산·홀드 배치는 미구현입니다. 이전 자유 궤적 확인은 Play 전에 Use Three Movement Flow를 끄면 사용할 수 있습니다.

[자세한 안내·기기 빌드·검증 한계](Docs/MEASUREMENT-STEP1-KO.md)
