# #75 환측 공 안내

현재 제품의 세 평면 각도, 손 인식 및 복귀 안내는 [#112 환측 3평면 측정](REACH-FIGMA-HAND-PREPARATION.md)에 정리했다. 아래는 #75 당시의 설정이다.

공은 측정/추정 데이터와 무관한 display-only scaffold다. #69의 세 동작 순서, 준비 입력 유효성·안정성·안내 재생·3초 준비, 실제 손의 왕복 detector, 계산/저장은 유지한다. #73의 건측 모델은 읽지 않는다. production ContentView에서만 안내 정책을 켜며 기존 격리 #69 테스트 API의 self-paced 기본값은 유지한다.

기존 ReachRoute.illustrationPoint / roundTripPoint의 세 반원을 보수적인 고정 반지름으로 공간에 옮긴다. 원래 illustration은 단위 없는 교육 도식이며 개인별 공간 경로가 아니므로 다음 값은 연구 기반 ROM이 아닌 조정 가능한 UX 가정이다. 좌표는 기존 머리 기준 +x 오른쪽 +y 위 -z 전방(m).

| 동작 | 오른팔 중심(x,y,z) | 반지름 | 속도 | 왕복 시간(대기 제외) |
|---|---|---|---|---|
| horizontalSweep | (0.10,-0.25,-0.40) | 0.16m | 0.07m/s | 14.36s |
| frontalArc | (0.10,-0.25,-0.40) | 0.16m | 0.06m/s | 16.76s |
| sagittalArc | (0.16,-0.20,-0.40) | 0.16m | 0.06m/s | 16.76s |

왼팔은 x 반사. 각 반원의 시작→끝→시작 한 번 왕복이며 속도·반지름·중심·최초 대기(0.5s)는 ReachBallPathConfiguration에서 분리한다. 공간 등록은 session.worldPosition 및 기존 Unity canonical→world 변환만 사용한다. 손/건측 공간으로 경로를 보정하지 않는다. 사용자에게 최대 범위나 도달 의무를 부과하지 않는다.

첫 동작은 기존 준비가 모두 끝나면 ‘측정 시작’으로 기록과 공의 타이머를 함께 시작한다. 이후는 기존 준비를 통과하면 자동으로 시작한다. 공의 대기는 측정 기록 중에도 적용되지만, 공의 왕복 종료는 측정 완료를 발생시키지 않는다. 완료 후에는 시작점에서 실제 측정 완료를 기다린다. 실제 측정이 먼저 끝나면 즉시 다음 동작의 고정 시작점으로 초기화한다. 시간 누적은 monotonic tick 차이를 사용하며 pause/추적 실패 전후 경계를 넘겨 누적하지 않는다. 250ms보다 긴 tick 공백도 정지로 취급한다.

Unity의 별도 큰 안내 구와 작은 파란 실제 손 marker를 사용한다. 실제 측정 raw의 accepted observation 사본만 기존 bounded dotted mesh로 표시한다. 누락·excluded·segment·frame·sequence·150ms 공백을 연결하지 않는다. 동작/재측정 frame 변경 시 초기화하며 시각화는 raw를 변경하지 않는다. 점선 간격/비율/굵기/색/갱신 주기는 Unity inspector 설정값이다.

Figma 690:1229의 1/3 capsule·24pt 안내·glass panel, 690:1477의 ‘측정 시작’을 기존 Window에 적용한다. 영상 안내는 유지한다. 공간의 공은 2D 이미지 대신 기존 Unity sphere를 재사용한다. 소리·공 접촉 성공·게임 변경은 없다. 고정 범위는 개인별 안전/도달 가능성을 보장하지 않으며 실기기에서 속도, 가시성, 피로도 및 window 배치 확인이 필요하다.
