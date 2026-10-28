# 세 동작 측정 시작하기 (왕복 자동 완료·수동 대체)

현재 작업 원본은 Desktop의 `2026-C6-A09-SuperVision` 저장소입니다. 아래 `DYNO unity`를 Unity 6000.3.27f1로 엽니다.

1. **Tools → SuperVision → Measurement → Open Step 1 Preview**.
2. `Reach Measurement Step 1`의 **Use Three Movement Flow**, **Automatic Movement Completion**이 켜져 있는지 확인합니다.
3. **Play** → Inspector에서 손 선택 → **Start / freeze head reference**.
4. 손 인식 2초와 준비 3초 후 WASDQE로 모의 손을 움직입니다.
5. 출발 위치에서 움직였다 돌아와 잠깐 머무르면 자동 완료됩니다. 어려우면 **N / 이 동작 마치기**로 마칠 수 있습니다. 각 동작 전 준비 3초 동안은 기록하지 않습니다.
6. 측정 중 **P / 잠시 쉬기**로 휴식하고 **P / 같은 동작 재개**로 이어갑니다. 휴식 중 기록·누락 집계는 멈추고, 준비 중에는 휴식 버튼이 없습니다.
7. 완료 후 **Save JSON / Enter**. T는 누락 모의, Space는 시작/전체 종료, Backspace는 초기화입니다.

Editor는 가상 손입니다. 기기에서는 같은 흐름을 기존 SwiftUI 창의 버튼으로 조작합니다. 실제 관절/공간 검증은 Vision Pro에서 별도로 해야 합니다.

주변 공간 검사·홀드 후보 계산·추정 영역·홀드 배치는 미구현입니다. 휴식/누락 후에는 새 연속 왕복이 필요합니다. 관찰점 범위 요약은 Inspector의 **관찰된 손의 도달 범위 요약 갱신**으로 확인합니다. 이전 자유 궤적 확인은 Play 전에 Use Three Movement Flow를 끄면 사용할 수 있습니다.

[자세한 안내·기기 빌드·검증 한계](Docs/MEASUREMENT-STEP1-KO.md)

JSON schema 5는 동작별 관찰된 누락 구간·시간과 사용자 휴식 구간·시간을 별도로 저장하고 자동/수동/중단 원인도 구분합니다. 누락 시간은 정확한 센서 손실 시간이 아니라 첫~마지막 무효 앱 관측 사이입니다.

수동 경로만 필요하면 Play 전에 Automatic Movement Completion을 끕니다. Inspector의 설정 필드는 Play 중 잠기며, 기존 조작 버튼은 계속 사용할 수 있습니다.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](Docs/OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.
