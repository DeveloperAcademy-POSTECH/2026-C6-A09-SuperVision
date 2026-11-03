# #78 측정 상태 공간 UI

Figma 690:1229 / 690:1334의 큰 24pt 안내, 작은 17pt 단계, 흰 글씨·lime 강조·500×250 glass 패널을 기준으로 한다. 해당 section에는 폴더형 3단계 탭이 없어 요청된 fallback인 나란한 폴더 탭을 사용한다. 각 탭은 버튼/선택 입력 없이 현재·완료·대기를 구별한다. Unity에서는 배경 blur 대신 높은 대비의 반투명 패널, 큰 본문 30px을 쓴다. glow는 Figma 690:1234의 원본 PNG export(500×91)이다.

SF Pro와 기존 Unity 내장 폰트는 배포/한글 제약이 있어 [Google Fonts Nanum Gothic](https://github.com/google/fonts/tree/main/ofl/nanumgothic)의 수정하지 않은 Regular TTF와 OFL 라이선스를 포함한다. 본문의 크기, 패널 색/폭/높이/위치 offset은 Unity inspector 설정이다.

공 경로의 시작점을 머리 고정 좌표계에서 구하고, 기본 offset (0,+0.65,-0.30)m를 더한다. 0.42×0.21m 패널의 하단이 세 동작의 고정 공 경로 위에 오도록 배치한다. 움직이는 공이나 현재 머리를 따라 위치를 갱신하지 않는다. 좌우는 기존 x 반사와 동일하며 각 동작에서 새로운 고정 시작점을 쓴다. 렌더러는 카메라→공/손/점선 ray가 패널을 먼저 만나는 경우 패널을 숨겨 알려진 관측점을 가리지 않는다. 미래 손 움직임·실제 방 구조에 대한 안전/가림 보장은 아니며 실기기 확인이 필요하다.

진행 바는 시간/ROM/공 경로 백분율이 아니다. 준비 0, 실제 측정 관측 .2, 실제 이탈 확인 .5, 복귀 확인 .8, 실제 동작 완료 1의 단계 표시다. 추적 중단이나 휴식은 자체 성공을 만들지 않는다. 중단 기록은 완료 탭으로 표시하지 않는다.

기존 display JSON에 optional `spatialProgress` snapshot만 추가한다. 측정 Session을 유일한 상태 원천으로 사용하고 raw/result/schema, 공/손/점선, 2D 조작을 바꾸지 않는다. attempt/frame·순번·생성 시각을 snapshot에 넣어 중복/역순·stale를 처리하며 늦은 Unity 생성/재활성화에서는 최신 전체 snapshot을 다시 적용한다. 건측 인식 및 과거 결과 조회에는 공간 환측 탭을 띄우지 않는다.
