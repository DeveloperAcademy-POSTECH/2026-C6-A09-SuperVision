# #78 측정 상태 공간 UI

Figma 690:1229 / 690:1334의 큰 24pt 안내, 작은 17pt 단계, 흰 글씨·lime 강조·500×250 glass 패널을 기준으로 한다. 해당 section에는 폴더형 3단계 탭이 없어 요청된 fallback인 나란한 폴더 탭을 사용한다. 각 탭은 버튼/선택 입력 없이 현재·완료·대기를 구별한다. Unity에서는 배경 blur 대신 높은 대비의 반투명 패널, 본문을 24–30px 범위에서 자동 조절해 긴 한글 문구의 잘림을 방지한다. glow는 Figma 690:1234의 원본 PNG export(500×91)이다.

SF Pro와 기존 Unity 내장 폰트는 배포/한글 제약이 있어 [Google Fonts Nanum Gothic](https://github.com/google/fonts/tree/main/ofl/nanumgothic)의 수정하지 않은 Regular TTF와 OFL 라이선스를 포함한다. 본문의 크기, 패널 색/폭/높이/위치 offset은 Unity inspector 설정이다.

안내 문구·추적·휴식 상태는 최초 머리 기준 정면 (0,0,-0.85)m의 별도 0.42×0.14m 패널에 공간 고정한다. 현재 머리나 손, 공, 동작 단계가 바뀌어도 같은 기준 frame 내 위치는 바뀌지 않는다. 재측정에서 새 머리 기준을 확보하면 새 정면에 배치한다.

폴더형 1/3·2/3·3/3과 완료 진행 바는 별도 0.42×0.075m 패널로 공 경로 위에 놓는다. 공 시작점에 lift +0.35m, depth -0.30m를 적용하고 경로 최고점보다 중심이 0.14m 이상 높도록 한다(ReachSpatialPlacement). 단계가 바뀔 때 해당 경로의 고정 기준으로 배치하며 움직이는 공은 따라가지 않는다. 양 패널의 크기·offset은 독립 설정이다. 알려진 공/손/점선을 패널이 먼저 가리면 그 패널만 숨긴다. 미래 움직임·실제 방 구조에서의 가림은 실기기 검증이 필요하다.

진행 바는 **세 동작의 완료 여부를 나타내는 3칸**이다. 각 칸은 미완료 0 또는 실제 동작 완료 1만 사용한다. 준비·관측·이탈·복귀·공 왕복 완료는 칸을 부분 채우거나 완료시키지 않는다. 현재 단계 강조와 완료 칸은 별개이며, 중단 기록도 완료 칸으로 표시하지 않는다. 기존 실제 손 측정의 automaticRoundTrip 또는 userConfirmed 완료 기록만 사용한다.

기존 display JSON에 optional `spatialProgress` snapshot만 추가한다. 측정 Session을 유일한 상태 원천으로 사용하고 raw/result/schema, 공/손/점선, 2D 조작을 바꾸지 않는다. attempt/frame·순번·생성 시각을 snapshot에 넣어 중복/역순·stale를 처리하며 늦은 Unity 생성/재활성화에서는 최신 전체 snapshot을 다시 적용한다. 건측 인식 및 과거 결과 조회에는 공간 환측 탭을 띄우지 않는다.
