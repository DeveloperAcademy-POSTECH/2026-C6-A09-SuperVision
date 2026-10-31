# #27 가상 글로브 검증

환경: Unity 6000.3.27f1, XR Hands 1.7.3, visionOS XR 3.3.1, Xcode 27.1 / visionOS 27 Simulator.

## 자동 검사
`DevelopmentCourseChecks.Run`에 실제 샘플 리그를 이용한 `VirtualGloveChecks.Verify`를 연결했습니다.

- 이동·회전된 게임 기준에서 관절 world 위치·회전의 1:1 일치
- 왼손만 유효할 때 오른손 숨김, Palm 관절 미제공 허용
- 표시용 변환을 교체해도 입력 원본이 바뀌지 않음
- 샘플 자동 드라이버 비활성화, 표시 리그에 충돌체 없음
- scenery를 내려도 손 위치는 유지
- 0.15초 초과 갱신 중단·유실·비정상/불완전 관절 숨김, 유효 입력 복구
- 타이틀 복귀 시 제거, 재진입 시 정확히 양손 2개 생성
- 기존 카운트다운·32홀드 완등·일시정지/재개·재시작·종료·결과·타이틀 회귀

`VIRTUAL_GLOVE_CHECKS_PASSED`, `DEVELOPMENT_COURSE_CHECKS_PASSED`, `CLIMB_UI_INTEGRATION_CHECKS_PASSED` 및 정상 종료를 확인했습니다. 로그는 로컬 `.local-work/glove-play.log`입니다. Unity QuickSearch 인덱싱 예외는 기존 환경 문제로 관찰됐으나 검사는 통과했습니다.

실제 Vision Pro 손 관절·표시 정렬·지연·가림·시스템 실제 손과의 겹침 및 임상 효과는 이 자동 검사의 검증 범위가 아닙니다.


## 빌드와 화면 검증

- 최종 URP Lit 재질을 적용한 일반 Export의 Simulator Debug/Release 빌드가 모두 성공했습니다. 로그: `.local-work/glove-lit-normal-export-Debug.log`, `.local-work/glove-lit-normal-export-Release.log`.
- Device Hub에서 양손의 위치/손가락 자세 변화, 왼손만 유실, 양손 유실 중 시간 진행, 복구, 일시정지 중 손 표시 갱신, 재시작, 타이틀 복귀를 모의 관절·자동 UI 명령으로 확인했습니다. 초기 단색 재질은 입체감이 부족해 전용 URP Lit 재질로 교체하고 다시 촬영했습니다.
- 원본 녹화 `.local-work/gloves-final-raw.mp4`, 1배속 약 48초 리뷰 `.local-work/gloves-review.mp4`. 실제 손 입력이나 실제 버튼 클릭을 검증한 영상은 아닙니다. 모의 입력은 손 시각화에만 연결했으며 이 영상으로 글로브와 실제 잡기 판정의 정렬을 검증했다고 주장하지 않습니다.
- 일반 앱 `DYNO Gloves 27`을 별도 로컬 bundle에 설치했습니다. 일반 IL2CPP 출력과 SwiftUI에는 녹화 전용 입력/자동 명령이 없으며 녹화 앱은 제거했습니다. 팀 Bundle ID/서명 설정은 변경하지 않았습니다.
- 실기기 빌드·설치·실제 손 추종과 시스템 손 표시 겹침은 아직 확인하지 않았습니다. #27은 이 검증이 남아 있으므로 종료하지 않습니다.


## 등반 연동 영상 추가 확인

- 독립 visionOS 27 Simulator에서 같은 모의 손 접점을 글로브와 기존 등반 입력 어댑터에 전달했습니다. 홀드 10개 획득, 약 1.57m 상승, 일시정지 시 시간 유지, 재개와 타이틀 복귀를 확인했습니다. 상승량/완료를 직접 설정하지 않았습니다.
- 34초 1배속 영상은 PR #28에 첨부했습니다. 손 관절은 모의 리그이며 손가락의 실제 접촉 정확도를 증명하지 않습니다. 촬영용 카메라 하향 25도와 자동 명령은 로컬 녹화 빌드에만 적용했습니다.
- 첫 촬영은 초기 입력 불연속 보호로 획득이 막혀 폐기했고, 녹화용 입력에 이탈 후 재접근을 추가했습니다. 게임의 보호 규칙은 변경하지 않았습니다.
