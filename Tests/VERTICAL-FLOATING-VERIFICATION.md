# 수직 보라 챌린지 / 키 구간별 추가 간격

## 파트 4·5 — 이동과 정적 배치

등반 시 카메라/HMD 등록과 기존 Y축 모터는 유지한다. 보라 A→B의 X/Z를 정적으로 일치시키고 도착 면 및 이후 면의 바위·홀드를 함께 이동한다. 면 내부 홀드 편집/받침 정점과 마지막 섬 착지면 중심 X=0을 보존한다. 카메라·그립·점프·증폭 모터 코드는 변경하지 않는다.

## 파트 9 — 측정 간격과 추가값

각 `PreparationPalms` 후보의 X/Z를 고정하고 연속 지원 수직 구간을 찾는다. 후보 중 가장 긴 구간을 사용하며 기존5mm 레이 탐색·92% 및1.5cm 경계 여유를 유지한다. 3D 최대 거리를 Y에 투영하거나 후보 X/Z를 검사 뒤 바꾸지 않는다. unknown은 지원으로 처리하지 않는다.

A는 저자가 정한 지지 기준이며 실제 반대팔 측정이 아니다. `Start`·`Target`·`SupportedLength`는 측정 좌표의 계산 증거이고, 게임 B−A인 `Offset`에는 아래 추가값이 포함된다. 추가값은 게임 배치 정책이며 측정 지원 범위를 확장하지 않는다. 예시/반전 입력과 실제 측정 출처는 기존 `UsesExampleLayout` 구분을 유지한다.

| 시작 경로 | 추가 수직 간격 |
|---|---:|
| 타이틀 140–150cm (`petite`) | 14cm |
| 타이틀 150–160cm (`short`) | 16cm |
| 타이틀 160–170cm (`medium`) | 18cm |
| 타이틀 170–180cm (`tall`) | 20cm |
| 타이틀 180–190cm (`extraTall`) | 22cm |
| 직접 측정한 결과로 시작 | 20cm |

타이틀은 기존 `DYNO.Release.demoHeightProfile` 키를 사용한다. 미선택/알 수 없는 키는 타이틀의 기존 기본값인160대(18cm)다. 키별 측정 JSON은 그대로이며 키 비례로 팔 길이를 곱하지 않는다. 직접 측정 경로는 타이틀 선택과 무관하게20cm이고, 측정 부족으로 기존 예시를 사용하는 경우에도20cm를 유지한다. 원본 측정에는 키 필드를 추가하지 않는다.

Native `RC_PersonalizedSetting(7)`의 타이틀 추가값을 게임 시작 시 main thread에서 캡처해 worker의 `FloatingReachInput`에 전달한다. 준비 재시도·재시작과 이후 구간은 캡처한 값을 재사용하며, 다음 새 게임에서 새 값을 읽는다. 새 Native/Unity 코드를 함께 export해야 한다.

## 파트 13 — 검증

Unity6000.3.27f1. develop5e15605(로프 #235 포함)을 통합해 PR 범위를 확인했다.

- `python3 Tests/check_personalized_workspace.py`: 실제 Swift 브리지/측정 모델/증폭 코드를 production 및 development 조건으로 컴파일. 다섯 키 매핑, 미선택/잘못된 키 기본값, 기존 입력 저장소/모델 검사 통과.
- `HeightChallengeSpacingChecks.Run`: 키5자료×short/long×상/하단=20배치, 직접 측정10입력에서 타이틀 값 무시/20cm 유지, 좌우 예시2경로 통과. 실제 홀드 뒤 받침·수직 원래 지원 구간·X/Z·마지막 섬 중심도 검사한다.
- `VerticalChallengeRiseChecks.Run`: 변경 전 f99e563 fixture 대비32개의 기본20cm 배치에서 정확한 추가값과 누적 면 이동·측정 증거 보존 검사 통과. fixture는 `Tests/Fixtures/VerticalChallengeRise`에 고정돼 있다.
- `FloatingDemoChecks.RunPersonalized`: 키185 자료/추가22cm의 준비→튜토리얼 약한 점프2/완충 점프→본 코스 점프·두 로프·휴식·체크포인트 복구→최종 착지/결과 통과. 최신 develop 통합 후 재검사에서 X/Z 불변522,836표본(보라 그립15,999표본).
- 직접 측정 명령10/기록 오른손, 타이틀 추가14cm를 준 경우에도20cm를 유지하며 전체 모의 완등/체크포인트 복구/결과까지 통과. X/Z 불변356,649표본(보라 그립9,574표본).
- 최신 develop 로프 코어 검사 및 새 일반 Device export(`TITLE_ENTRY_ORDINARY_EXPORT_PASSED`), Xcode Release 기기 SDK 빌드(`BUILD SUCCEEDED`) 통과. 내보낸 Native 브리지는 소스와 바이트 일치한다. 서명/설치는 수행하지 않았다.

`FloatingDemoChecks`는 `DYNO_FLOATING_CHECK_WORKSPACE`로 저장된 자료를 기존 준비 코루틴에 주입하고 실제 attemptID 및 예시 대체 여부를 검사한다. `DYNO_FLOATING_CHECK_EXTRA_RISE`는 Editor 전용 입력이며 `DYNO_FLOATING_CHECK_COMMAND=10`은 실제 오른손 측정 시작 경로다. 실제 손 추적이나 Native 저장소에서의 새 환자 측정을 대신하지 않는다.

## 검증 한계와 설치 이력

Unity Editor 자동 모의 입력/렌더 검사다. 새 Simulator 직접 화면·녹화 및 실착/실손 도달 검증은 하지 않았다. 기존 `UnityEditor.Search.SearchDatabase` 인덱스 예외는 도구 스택에 별도로 기록됐으며 앱 오류로 숨기지 않았다. 실험 앱 DYNO Vertical20261117.2의 기기 설치/버전 확인은 이전 공통20cm 코드05670c3 기준이며 **이번 키 구간별 정책의 기기 설치 검증은 아니다.**

이전 실험/빌드/설치 기록과 로그는 C6의 `output/vertical-reach-20261117/`에 보존했다. 기존 초급 통합 실험 앱/소스는 이 PR에 이식하지 않는다. PR 준비 작업에서 기기 앱 설치와 원격 push/PR 생성·병합은 수행하지 않았다.
