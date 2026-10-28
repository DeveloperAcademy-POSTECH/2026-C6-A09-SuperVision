# 관찰된 손의 도달 범위 요약과 향후 입력 계약

이번 구현은 이미 기록한 손바닥 점의 전체·동작별 X/Y/Z 최솟값·최댓값·폭입니다. **관찰된 손의 도달 범위**이며, 임상적 관절 ROM·최대 능력·범위 내부 전체의 도달 가능 공간을 의미하지 않습니다. 후보 점 계산, 영역 추정, 주변 공간 검사, 홀드 배치와 본격적인 결과 화면은 없습니다.

## 계산과 자료 부족 기준

- 기존 recorder가 받아들인 유효한 중간점만 재사용합니다. `position`은 손목(Wrist)과 가운데손가락 시작 관절(MiddleProximal)의 중간점입니다.
- 세 동작은 `horizontalSweep`, `frontalArc`, `sagittalArc`. 인식·준비·휴식에는 recorder가 점을 추가하지 않습니다. 계산기에서도 `recordingPhase=measuring`와 유효 movementIndex/ID, 양수 segment, 유한 좌표/시간, 0 이상 시간을 확인합니다. 자유 궤적은 `freeTrajectory`로 구분합니다.
- 충분함을 표시하기 위한 최소 개발 기준은 **같은 동작·같은 segment의 연속 유효 3점**, 엄격히 증가하는 시각, 첫~셋째 간격 **0.4초 이하**입니다. 잘못된 점·다른 동작·구간 경계는 연속성을 끊습니다. 시간순으로 재정렬해 연결하지 않습니다.
- 연속 3점 기준을 통과하면 해당 전체/동작의 **모든 실제 유효 관찰점**으로 min/max를 계산하고, 폭은 max−min입니다. 다른 segment의 값도 극값 비교에는 포함하지만 선이나 면으로 연결하지 않습니다. 가장자리 점을 지원 필터/백분위수로 제거하지 않습니다. 누락된 위치는 만들지 않습니다.
- 이 기준은 최소 연속 자료를 확인하는 개발 기준입니다. 측정 정확도·충분한 동작 수행·임상적 신뢰도의 기준이 아닙니다. 3점만으로 최대 도달 능력을 주장할 수 없습니다. 실제 기기에서 데이터 밀도/잡음을 평가한 뒤 조정이 필요합니다.

| status | 의미 | axes |
|---|---|---|
| noData | 입력점 없음 | 빈 배열 |
| noUsableData | 입력이 있으나 전부 제외됨 | 빈 배열 |
| insufficientSamples | 유효점 1~2개 | 빈 배열 |
| insufficientContinuity | 유효점 3개 이상이나 연속 3점 조건 미충족 | 빈 배열 |
| observedBounds | 최소 자료 기준을 통과한 관찰점 극값 | X/Y/Z min/max/width |

`hasBounds`가 false이면 0인 가짜 범위를 만들지 않습니다. 충분한 연속점이 모두 같은 위치라면 `hasBounds=true`, `hasCoordinateVariation=false`, 실제 폭 0입니다. 이는 도달 불가를 의미하지 않습니다. 전체에 범위가 있어도 미측정 동작은 `noData`로 남습니다. 전체 요약은 관찰된 부분의 합계이며, 모든 동작이 충분히 측정됐다는 판정은 아닙니다. `completed` 역시 플로우 종료 여부입니다.

## ReachMeasure 원본과 차이

원본 `ReachGeometry.swift`의 `SweepLevels.exploration`/`supportedDistance`는 같은 route의 최근 3점·0.4초 이내 관측을 묶어 지원되는 방향 극값을 계산하고, 1.5cm 이상인지를 관찰 범위 조건으로 사용합니다. 이번 구현은 연속 관측 기준을 참고하되 segment 분리와 엄격한 시간 증가를 추가했습니다. 사용자 요청에 맞춰 지원 외곽이나 공간 볼륨을 이식하지 않고 실제 관찰점의 축별 극값을 계산합니다. 정지 관찰도 구분하기 위해 1.5cm 이동 조건을 적용하지 않습니다. 따라서 원본의 방향별 지원 범위와 수치가 일치하는 알고리즘은 아닙니다.

## C# 객체와 JSON

앱 내부 소비자는 `ReachMeasurementPreview.BuildMeasurementData()`로 타입이 정해진 `Report` 스냅샷을 받습니다. 범위 계산기는 `ReachObservedRange.Calculate(...)`입니다. 파일 저장도 같은 builder의 결과를 직렬화합니다. 저장된 JSON을 읽어야만 계산되는 구조가 아닙니다. 배열과 중첩 객체는 복사하므로 소비자가 받은 객체를 바꿔도 recorder의 원본 기록/품질은 변하지 않습니다. 매 호출은 그 시점의 스냅샷이며 UTC 생성 시각도 새로 생성됩니다.

새 저장분은 세 동작/자유 궤적 모두 **schemaVersion=5**, **inputContractVersion=1**입니다. kind는 기존처럼 구별합니다. 구 schema JSON을 새 입력으로 읽는 importer/마이그레이션은 구현하지 않았습니다. ReachMeasure 전체 보고서 schema 16과 호환을 가정하지 않습니다.

| 데이터 | 보존 항목 |
|---|---|
| samples | 실제 position, time, movementIndex/ID, recordingPhase, segment |
| hand / palmMethod / simulated | 측정 손, Wrist–MiddleProximal 중간점 정의, Editor 모의 여부 |
| sampleTimeReference | time은 시작 기준 단조 증가 초. 인식·준비·휴식도 시계는 흐름. createdAt은 스냅샷 UTC이며 점마다 UTC를 측정한 값이 아님 |
| coordinateReference | 시작 머리 위치/수평 yaw 고정 원점, isCaptured, 원점 world position/Unity quaternion, meters, +X 오른쪽/+Y 위/+Z 뒤/−Z 앞, Unity local 변환 (x,y,−z) |
| movements | 시작/종료, 점 수, 자동·수동·중단 완료 원인, 동작별 누락/휴식 요약 |
| trackingGaps / userRests | 동작별 구간/시각/시간/닫힌 이유, 알려진 누락 원인 목록 |
| rangeSummary | 전체/모든 동작의 상태, 입력/유효/제외 수, 연속 3점 창 개수, 범위 유무, 실제 축별 극값/폭, 계산 정책 |
| environmentCheck | **status=notPerformed**, 보류 이유, **obstacleClearanceVerified=false** |
| isFinalized / completed | 종료된 기록인지 / 세 동작을 마쳤는지. 정확도나 환경 안전 검증이 아님 |

진행 중 스냅샷에는 `completionReason=inProgress`와 열린 휴식/누락 `closedBy=open`이 사용됩니다. 열린 휴식은 조회 시점까지의 부분 시간이며, 누락은 기존 정책대로 마지막 무효 관측까지만 계산합니다. 기존 quality의 준비·휴식 제외 정책을 유지합니다. 합쳐진 손/관절 실패 신호로 어떤 관절이 실패했는지 추정하지 않습니다.

## Unity에서 확인

1. Desktop 저장소의 `DYNO unity`를 Unity 6000.3.27f1로 열고 기존 메뉴 **Tools → SuperVision → Measurement → Open Step 1 Preview**를 선택합니다.
2. Play 후 Hierarchy의 **Reach Measurement Step 1**을 선택합니다. 기존 손 선택·측정 시작 절차를 따릅니다. 동작 준비 중에는 점 수가 늘지 않아야 합니다.
3. Inspector의 **관찰된 손의 도달 범위 요약 갱신**을 누릅니다. 전체 및 세 동작의 상태·유효점 수, 충분하면 X/Y/Z min/max/width(m)가 표시됩니다.
4. 아직 시작하지 않았을 때 noData, 첫 1~2점은 insufficientSamples, 같은 위치 연속 3점은 폭 0을 확인합니다. WASDQE는 Editor 가상 손, T는 누락 모의입니다. 휴식 전후에는 궤적 선이 연결되지 않아야 합니다.
5. **Stop** 또는 세 동작 종료 후 다시 요약 갱신을 누르고 **Save JSON**으로 저장합니다. LastSavedPath의 JSON에 rangeSummary와 environmentCheck를 확인합니다. 자동 저장은 아닙니다.

추가 Scene·GameObject·패키지 설정은 필요 없습니다. 요약은 **수동 갱신 스냅샷**이므로 기록이 늘거나 상태가 바뀌면 다시 눌러야 합니다. Unity 자체 Play를 끄면 런타임 기록이 사라집니다. Play를 유지한 채 측정만 종료하고 확인/저장하세요. SwiftUI에는 요약 화면을 추가하지 않았고 미구현 안내 문구만 현재 범위에 맞췄습니다. 기기 반영 시 기존 절차대로 Unity에서 새 Xcode 출력을 Build해야 합니다.

## 남은 한계

유효 판정을 통과한 센서 잡음은 극값에 남을 수 있습니다. 저장되는 점은 기존 recorder의 약 30Hz 채택점이며 센서의 모든 원시 이벤트가 아닙니다. 빠른 점프 제외 등 기존 정책도 그대로입니다. 고정 원점 이후 몸/머리 이동 보정, 가려진 공간 추정, 환경 충돌 판정은 추가하지 않았습니다. 미래 후보 생성기는 상태·모의 여부·추적 품질·좌표 계약·환경 미실시를 확인해야 하며, 범위 내부를 자유 공간으로 가정해서는 안 됩니다. 실제 Vision Pro의 추적·네이티브 링크·UI 배치는 별도 검증이 필요합니다.
