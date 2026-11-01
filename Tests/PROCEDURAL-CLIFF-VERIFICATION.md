# #25 절벽·정상·표시량 검증

기준: PR #26 `f811b19` 위의 `feat/#25-procedural-cliff`. Unity 6000.3.27f1 / visionOS 27 Simulator.

## 자동 검사

`DevelopmentCourseChecks.Run`을 실행해 다음을 확인했다.

- 100개 시드에서 모든 그룹이 2–3개 홀드를 포함하고 같은 평면과 회전을 공유하며 최대 12도 기울기·기존 깊이 제한을 지킨다.
- 10개 시드에서 실제 생성 삼각형에 홀드 뒷면 부착점과 그 위아래 4.5cm 지점이 놓인다. 면적이 0이거나 비유한 삼각형이 없고 정상에는 수평 면이 있다.
- 0%에서는 면이 꺼지고 홀드·윤곽선이 남는다. 50%는 면과 선이 함께 보이며 100%는 선이 사라진다. 표시 변경으로 등반 높이가 변하지 않는다.
- 이동/회전한 게임 좌표계에서 팀 홀드 모델·회전된 로컬 접촉 영역과 모의 손 입력으로 31개 홀드를 당겨 5.292m 완등했다. 절벽과 홀드는 같은 이동 부모를 유지한다.
- 회전된 접촉 상자 바깥 점의 거리를 확인했다. 5.292m 상승 전후 원경의 월드 위치가 같은지도 검사했다.
- 카운트다운, 일시정지/재개, 반복 재시작, 중도 종료/시간 종료, 완등/결과/타이틀 정리 회귀 검사를 통과했다.

최종 로그: `.local-work/grouped-play-final.log`. `CLIFF_GEOMETRY_CHECKS_PASSED seeds=10`과 `CLIMB_UI_INTEGRATION_CHECKS_PASSED`, 종료 코드 0을 확인했다. Unity QuickSearch 인덱싱 예외는 기존 Editor 환경 문제로 관찰됐고 제품 검사 결과와 구분한다.

## 빌드·Simulator 확인

- 일반 Export `grouped-normal-export`의 Xcode Simulator Debug/Release 빌드 성공. 로그는 `.local-work/grouped-normal-export-Debug.log`, `.local-work/grouped-normal-export-Release.log`다.
- 모의 손 입력과 자동 네이티브 설정/명령으로 100%→50%→0%, 일시정지 메뉴의 설정 반영, 재개, 31개 홀드 당기기/5.292m 완등과 정상·바위·결과를 화면에서 확인했다. 산 능선 배경과 그룹 면/기울어진 홀드도 확인했다. 높이·완료값을 주입하지 않았다. 실제 마우스/시선·핀치 성공을 의미하지 않는다.
- `.local-work/mountain-facets-review.mp4`는 51초 요약이다. 표시량/메뉴와 마지막 정상은 1배속, 중간 등반은 4배속이며 모의 입력을 화면에 표시했다. 원본은 `.local-work/mountain-visible-raw.mp4`, 실행 로그는 `.local-work/mountain-visible-runtime.log`다.
- 첫 실행에서는 기본 방만 보여 화면 확인에 실패했다. 같은 Simulator에 검증 앱을 다시 설치/실행한 뒤 몰입 공간과 전체 흐름을 확인했으며, 성공한 실행만 요약 영상에 사용했다.
- 녹화 전용 자동 시작/손 입력은 로컬 생성 출력에만 포함했다. 일반 출력의 C++/Swift에 해당 클래스/함수가 없음을 확인하고, Simulator의 `DYNO Cliff 25`를 일반 앱으로 교체했다.

## 2026-11-01 좌우 마감 후속

- `edges2-play.log`에서 기존 100개 시드/전체 게임 흐름과 10개 메시 검사 통과. 홀드 부착 삼각형 유지, 모든 메시 모서리가 정확히 두 삼각형에 공유되는지, 정상 면이 위를 향하는지, 좌우 윤곽이 높이에 따라 변하며 좁은 그룹 경계에서도 깊이가 갑자기 튀지 않는지 추가 확인했다.
- 일반 `edges2-normal-export` Simulator Debug/Release 빌드 성공. 해당 이름의 `.local-work/*-Debug.log`, `*-Release.log`에 결과가 있다. 일반 출력에 `CliffEdgeReview`/`cliffReview`가 없음을 확인하고 일반 앱을 다시 설치/실행했다.
- 시뮬레이터에서 좌우 옆면·정상 연결과 100%→50%→0% 전환을 확인했다. `.local-work/cliff-edges-review.mp4`는 32초 외형 확인 영상이며 원본은 `edges2-raw.mp4`다. 촬영용 출력에서 절벽을 멀리 배치하고 좌우로 회전시켰으며, 실제 플레이 시점이나 실제 손 입력 검증이 아니다. 먼 촬영 거리에서는 2mm 선이 가늘게 보이므로 실기기 시인성은 별도 확인 대상이다. 이 촬영 배치는 일반 플레이에 포함하지 않는다.

## 2026-11-01 가상 글로브 PR #28 통합

- `feat/#25-procedural-cliff`에 PR #28의 `6a19553`을 병합했다. Export의 산 배경/정상 바위 설정과 글로브 설정을 모두 유지하고, 타이틀 복귀 시 글로브와 배경 참조를 함께 정리했다.
- 통합 소스의 `DevelopmentCourseChecks.Run`이 종료 코드 0으로 끝났다. `.local-work/hands28-play.log`에서 100개 시드, 글로브 1:1 좌표/매핑/추적 유실·복구/이동 절벽과의 분리, 31개 홀드 당기기·5.292m 완등, 전체 게임 흐름, 10개 절벽 메시 검사를 모두 통과했다.
- 일반 `hands28-normal-export`의 Xcode Simulator Debug/Release 빌드가 모두 성공했다. 로그: `.local-work/hands28-normal-export-Debug.log`, `.local-work/hands28-normal-export-Release.log`. 일반 IL2CPP/Swift 출력에는 촬영용 `GloveRecordingPilot`, `RecordingCourseReplay`, `handsCliffReview`가 없다.
- 초기 시도에서는 통합 화면/녹화 확인이 미완료였다. 여러 visionOS Simulator가 열린 환경에서 `recordVideo`가 `Host recording is already in progress`를 반환했고, 설치가 성공한 앱의 실행은 `SFBSystemService NotFound (Launch Transaction error)`로 두 차례 거부됐다. Device Hub에서 대상 기기 선택·재설치·직접 실행을 시도했으나 게임 화면에 도달하지 못했다. 다른 검증 작업의 녹화/기기는 종료하지 않았다. 당시에는 사용할 수 있는 통합 영상이 생성되지 않았다.
- 촬영용 앱을 자동 입력 없는 `hands28-normal-app/DYNOtest.app`으로 다시 설치했다(설치 종료 코드 0). 설치 성공은 실행 화면 검증 성공을 뜻하지 않는다.
- 기존 Editor QuickSearch 인덱싱 예외는 이번에도 관찰됐으며, 위 제품 검사 통과와 구분한다. 실제 손 입력·실기기 정렬과 지연은 이 자동 검사에 포함되지 않는다.

## 2026-11-01 단독 Simulator 녹화 완료

- 사용자 승인으로 실행 중인 검증용 Simulator들을 종료하고 전용 기기 하나만 부팅했다. 기존 준비된 앱과 콘솔 로그 수집을 사용했으며 새 빌드나 제품 코드 변경은 없다. 앞선 실패의 단일 원인은 확정하지 않는다.
- 모의 손 입력으로 가상 글로브의 잡기·당김·상승과 절벽 100%→50%→0%, 배경·외곽선 유지를 직접 화면에서 확인했다. 좌우 손을 각각 확인했으며 높이/완료값을 직접 주입하지 않았다.
- `.local-work/hands-cliff-review.mp4`: 32.03초, 1920×1080, 961프레임 전체 디코딩 확인. 원본 `hands28-final-raw.mp4`, 실행 로그 `hands28-final-runtime.log`, 녹화 로그 `hands28-final-record.log`. 캡처 작업의 `RECORD_EXIT 0`을 확인했다. 영상에는 모의 입력·1배속·촬영용 카메라 기울기를 표시했다. 실제 손 추적·시선/핀치·실기기 검증은 아니다.
- 녹화 후 앱 종료, 자동 입력 없는 일반 앱 재설치, 전용 Simulator 종료가 모두 종료 코드 0이었다. 다른 검증 기기는 승인 범위에서 종료했으며 임의로 다시 실행하지 않았다.

## 수동 확인 절차

1. 개발 게임 진입 후 일시정지 → ‘절벽 표시’를 100%, 50%, 0%로 변경한다.
2. 50%는 반투명 면+얇은 선, 0%는 선+홀드, 100%는 전체 면인지 확인한다. 가장자리가 시야 밖에 있어도 두 주요 굴곡선이 보이는지 살핀다.
3. 재개/재시작/앱 재실행 뒤 설정을 확인한다. 홀드 위치·잡기 규칙·남은 시간 정책은 표시량과 무관해야 한다.
4. 정상에서 마지막 홀드 위의 수평 지형과 장식 바위를 살핀다. 실제 보행/기립 또는 자동 올라타기는 이번 구현 범위가 아니다.

실제 손·실기기 시선/핀치·양안 선 두께·프레임 성능과 멀미 감소 효과는 미검증이다.


## 2026-11-01 최신 선행 리뷰 수정 통합

- PR #26 `bb007c8`을 가져와 PR #21의 임시 출력 폴더 보호, PR #24의 UUID 타이틀 정리 응답, PR #26의 일시정지 재획득/이동 기준 초기화와 UUID 종료 시 손 추적 중지를 함께 반영했다. 기존 PR #28 가상 손·절벽·정상·배경·표시량은 유지한다.
- 충돌은 `DevelopmentCourseChecks`의 검사 단계에서 발생했다. 타이틀 응답 검사를 먼저 수행한 후 절벽 10개 시드 검사를 이어서 실행하도록 합쳤으며, 응답 시 절벽·가상 손·배경 객체까지 실제 제거됐는지 추가 검사했다. 출력 정리 회귀의 Editor 대역에는 절벽·글로브 설정 필드만 추가했다.
- `.local-work/upstream-climb-checks.log`: 등반 검사 44개와 100개 시드 통과, exit 0. `.local-work/upstream-integration-checks.log`: 가상 손 좌표/유실/복구, 전체 모의 등반 32홀드/5.292m, 휴식/재시작/종료/결과/타이틀 응답, 10개 절벽 메시 검사 통과, exit 0. 기존 Editor SearchDatabase 인덱싱 예외는 별도 환경 경고로 남아 있다.
- 실제 `ReachUnityTransport`를 포함한 Swift UUID/기존 명령/추적 중지 검사와 임시 폴더 보호 8개 검사 통과. 새 Unity 출력 `.local-work/upstream-normal-export` 생성 성공 및 원본 Swift 사본 일치 확인.
- 통합된 새 출력의 visionOS 27 Simulator SDK Debug/Release 모두 `BUILD SUCCEEDED` 및 exit 0. 로그는 `.local-work/upstream-Debug.log`, `.local-work/upstream-Release.log`이며 원본과 일치하는 일반 출력으로 빌드했다. 이번 통합에서는 새 Simulator 화면 실행·녹화·실손·실기기 검증을 수행하지 않았다. 이전 영상은 통합 전 시각 검증 기록이다.


## 2026-11-01 최신 통합 화면과 Draft PR #33

- 통합 커밋 `de0d687`에서 별도 촬영 앱을 새로 출력·빌드하고 visionOS 27 Simulator에서 실행했다. 일반 제품 소스에는 촬영 자동화를 포함하지 않았다. 촬영 앱은 모의 손 입력과 자동 UI 명령, 한 번만 적용하는 아래쪽 25° 카메라 기울기를 사용한다.
- 100%→50%→0%→100% 절벽 표시, 휴식/재개, 가상 글로브 등반, 정상 지형과 완등 결과, 타이틀 복귀를 화면에서 확인했다. 실행 로그의 완료 높이는 5.292m이며 높이/완료값을 직접 주입하지 않았다. 실제 시선/핀치·실손 검증은 아니다.
- 원본 `fresh-raw.mp4`에서 타이틀 복귀가 104초와 110초 프레임에 보인다. 보조 자동화의 `TITLE_RETURNED`/`DONE` 로그는 남지 않아 캡처 대기를 수동 중단했다(wrapper exit 130). 녹화 프로세스 자체는 `RECORD_EXIT 0`으로 정상 마무리됐으며, 화면 성공과 보조 스크립트 종료 상태를 구분한다.
- 편집본 `.local-work/cliff-pr33-review.mp4`: 69.87초, 1920×1080, 30fps, 8,988,921 bytes. 전체 디코딩과 주요 프레임을 확인했다. UI/결과는 1배속, 중간 등반은 4배속이며 모의 입력·카메라 설정·배속을 영상에 표시했다.
- [GitHub 영상](https://github.com/user-attachments/assets/2d753c79-f549-4b81-9fc7-2afe23304e60)을 [Draft PR #33](https://github.com/DeveloperAcademy-POSTECH/2026-C6-A09-SuperVision/pull/33)에 첨부했다. Development에 이슈 #25를 연결했다. 현재 base는 선행 가상 손 브랜치이며 기본 브랜치로 변경할 때 자동 종료 조건을 다시 확인한다.
- 실제 Vision Pro의 손 정렬·양안 선 두께·성능·편안함은 미검증이다.
