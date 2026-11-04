# #96 네이티브 메뉴 손 표시

기반 develop `e3a6abb`, 브랜치 `fix/#96-native-menu-hand-visibility`.

일시정지/결과에서는 양손 게임 장갑을 숨기고 시스템 현실 손 `.visible`을 요청한다. 재개는 최신 유효 pose만 표시하고, 측정 흐름의 기존 손 표시 정책과 몰입 모드 선택은 유지한다. Presenter는 살아 있으므로 기존 샘플 손 숨김과 추적 구독을 보존한다. 첫 일시정지 진입의 기존 가림은 사용자 수용 범위이며 현재 볼은 사용하지 않는다.

## 검사 기록

2026-11-05, Unity 6000.3.27f1 / 기반 develop e3a6abb.

- `GloveVisibilityChecks.Run` exit0: 실제 측정 Scene의 양손/3회 방문, 메뉴 숨김 중 추적·LateUpdate, 재개/유실, 추적 구독/샘플 숨김 보존, 종료 복원 통과.
- `ImmersiveHandsVerification.Run` exit0: 패키지 원본/이전 #50 출력의 새 메뉴 정책 변환, phase 상태 단일 삽입, 반복 적용·예상 밖 형식 거부 및 실제 새 출력 두 번 재적용 통과.
- `DevelopmentCourseChecks.Run` exit0: 실제 Playing→Pause→추적/렌더 갱신→Resume에서 장갑 숨김/최신 pose 복원 확인. 기존 32홀드/31획득/5.292m 완등, 정상·일시정지·재시작·종료/시간초과·결과·타이틀 정리와 절벽10시드 검사 통과.
- `TitleEntryBuildVerification.Run` exit0: Forest 포함 일반 Device 새 export, BuildOptions.None 및 후처리 반복 안정성 통과. 첫 지형/재질 셰이더 컴파일로 빌드가 오래 걸렸다.
- 두 Play 검사 로그의 `UnityEditor.Search.SearchDatabase` 초기 인덱싱 예외는 Editor 도구 문제로 별도 기록한다. 게임 검사 성공 마커와 프로세스 exit0을 확인했다.
- 로그는 `.local-work/menu96-gloves.log`, `menu96-policy.log`, `menu96-course.log`, `menu96-export.log`. 변경한 런타임/후처리 원본의 SHA256을 출력 전후 대조해 동일함을 확인했다.

- 새 출력의 Xcode 27.1 / xros SDK 27.0 Debug·Release 전체 빌드 모두 exit0. 설치용 Debug 앱의 기존 개발 프로필 적용과 codesign --verify --deep --strict 통과.
- POS Vision Pro에 **DYNO Hands 96**, `dev.supervision.menu96`, build `20261105.9601` 설치 성공(exit0). 기기 앱 목록에서 같은 이름·식별자·버전을 확인했다.
- 로그/설치 근거: `.local-work/menu96-device-Debug.log`, `menu96-device-Release.log`, `menu96-build-sign.log`, `menu96-install.json`, `menu96-installed-app.json`. 설치 앱 경로는 `menu96-device-ready.json`을 따른다.
- 설치 후 사용자가 손 전환은 “아주 잘 됨”, “지금 손은 잘 되니까 PR”이라고 확인했다. 핵심 메뉴 손 전환의 실기기 사용자 성공 피드백이다. 모든 추적 유실/결과/재진입 조건의 전수 검증으로 확대하지 않는다. 에이전트의 Simulator 화면 검증/녹화·직접 착용 조작 검증은 수행하지 않았다.
- 별도 사용자 제보: 최초 시작 위치가 맵 중간이고 재시작하면 정상이다. 기존 초기 배치/추적 갱신 순서의 후속 조사 대상으로 관리하며 이 손 표시 변경의 해결 범위에 포함하지 않는다.

## 사용자 실기기 확인

1. 타이틀에서 게임을 시작하고 양손 장갑이 보이는지 확인한다.
2. 일시정지 메뉴에 들어가면 두 장갑이 사라지고 현실 손이 나타나는지 확인한다.
3. 시선 호버와 직접 터치/시선+핀치로 메뉴를 조작한다. 손을 움직여도 가상 장갑/샘플 오른손이 다시 나타나지 않아야 한다.
4. 계속하기 후 최신 손 위치에서 장갑이 복원되고 몸/홀드가 갑자기 이동하지 않는지 확인한다. 3회 반복한다.
5. 휴식 중 손을 시야 밖으로 옮긴 뒤 재개하면 추적이 유효해질 때만 장갑이 보이는지 확인한다.
6. 결과·다시하기·타이틀/측정 복귀·앱 재실행에서도 손 표시가 남지 않는지 확인한다.

시스템 손 표시의 실제 반응/깜빡임·양안 가독성·네이티브 입력 개선은 착용 검증 항목이다. 빌드/설치 성공으로 대신하지 않는다.
