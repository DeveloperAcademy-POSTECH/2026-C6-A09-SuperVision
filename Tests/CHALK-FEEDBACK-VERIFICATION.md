# #35 초크 피드백 검증

## 기준

- 최신 `develop`의 PR #33 포함 커밋 `7712617`에서 `fix/#35-chalk-climb-feedback` 시작.
- 기존 홀드 모델/연출 위에 자국의 Renderer 로컬 앵커, 가루의 공통 절벽 Custom 공간, 셰이더 Player 리소스 포함 및 XR 매크로를 적용.
- 잡기 판정·상승량·배치 및 초크 초기 속도/중력 설정은 변경하지 않음.

## 자동 검사

Unity 6000.3.27f1의 `DevelopmentCourseChecks.Run` 종료 코드 0.

- 실제 팀 홀드의 초크 셰이더와 마스크 적용.
- 부모 이동 0.8m, 홀드 회전, 모델 눌림 뒤 로컬 앵커 유지.
- 가루가 공통 절벽 공간을 사용하고, 그 공간에서 상대적으로 낙하.
- 재시작·비활성화 시 자국/가루 제거, 재활성화 뒤 다시 표시.
- 전체 모의 등반 5.292m, 휴식/재개/다시하기/종료/시간 종료/결과/타이틀, 가상 손, 100개 배치 시드·10개 절벽 메시·미니맵 검사 통과.

로그: `.local-work/chalk35-checks.log`. 기존 Editor SearchDatabase 인덱싱 예외는 제품 검사 결과와 구분한다.

## 빌드 주의

첫 출력은 XR 초기화 매크로 오류가 있었는데도 Unity 출력 성공을 반환했다. 해당 출력은 폐기 대상으로 구분하며 검증 근거로 사용하지 않는다. URP에서 지원하는 구조체 0 초기화로 수정하고 새 `chalk35-normal2-export`를 생성했다. 새 로그에는 Shader error가 없고 `Data/resources.assets`에 초크 셰이더가 포함된 것을 확인했다.

실제 Vision Pro 시선/핀치·양안 정렬·낙하감은 별도 검증이 필요하다.

## 일반 앱 빌드

새 일반 출력의 visionOS 27 Simulator Debug/Release 모두 `BUILD SUCCEEDED` 및 exit 0. 로그는 `.local-work/chalk35-final-Debug.log`, `chalk35-final-Release.log`다. 일반 출력에는 녹화용 모의 손/자동 UI 소스를 넣지 않았다.

## Simulator 실행·녹화

- 별도 촬영 출력 `chalk35-review2-export`를 Debug로 빌드·설치하고 화면을 직접 확인했다. 초크 자국, 가루 방출, 절벽 100%→50%→0%→100%, 휴식/재개, 5.292m 완등·결과·타이틀 복귀 확인. `TITLE_RETURNED`, `DONE`, `RECORD_EXIT 0`, 캡처 스크립트 exit 0.
- Player 로그 `CHALK_PLAYER_RESOURCE=True`와 실제 초크 자국 표시를 확인했다. 최종 실행에는 Exception/Shader error가 없다. 샘플링된 자국의 모델 로컬 좌표 차이는 최대 0.000834였다. 재접촉에 따른 자국 재생성을 구분하지 않는 촬영 진단값이며 실제 거리 오차로 해석하지 않는다. 고정 자국의 이동/회전 검증은 위 자동 검사로 구분한다.
- `.local-work/chalk35-review.mp4`: 70.37초, 1920×1080, 30fps, 9,143,304 bytes. 전체 디코딩 및 주요 프레임 확인. UI/표시량과 결과는 1배속, 중간 등반은 4배속. 모의 손·자동 UI·촬영 카메라25°를 명시했다. 높이·완료값을 직접 주입하지 않았다.
- 첫 촬영의 진단 전용 `ChalkRecordingEvidence`에서 MaterialPropertyBlock 생성 시점 오류가 있었다. 보조 코드의 Awake에서 생성하도록 고쳐 재출력·재녹화했으며, 첫 시도는 최종 영상/성공 근거에서 제외했다. 일반 제품에는 이 보조 코드가 포함되지 않는다.
- 녹화 후 촬영 앱 제거, 자동 입력 없는 일반 Debug 앱 설치, 본인 Simulator 종료 모두 exit 0. 다른 Simulator는 종료하지 않았다.
- 실제 시선/핀치·손 추적·양안 표현 및 가루 낙하감의 최종 조정은 실기기에서 확인해야 한다. 원격 푸시·PR 발행은 이번 작업에 포함하지 않았다.
