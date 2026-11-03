# #18 개인화 실험 검증 — 2026-11-03

기준: develop `e5cfec4`, 로컬 `feat/#18-personalized-course`. 원격 푸시·PR 없음.

## 확인한 것

- `PersonalizedCourseChecks.Run`: Unity 실제 JSON reader로 합성 예제를 읽어 **153개 통과**. 동일 seed 재현, 좌우 권장 분리, 명치 끝점의 A/B 좌표 관계, 홀드 겹침 배제, 한 손 미완료/영역 부족 거절, B 선획득/뒤 B 선획득, 재획득 상한, 초과 이동 버림, 해제 후 새 이동만 반영.
- `PersonalizedPlayChecks.Run`: **통과**. 팀 홀드 실제 모델의 크기 맞춤·접점 장착, 절벽 생성, 권장 표시 생성, 양쪽 B 획득, 매 홀드 사이 휴식/재획득, 약1.979m 코스의 실제 motor 완료. 모의 입력을 공개 입력 어댑터로 넣으며 높이/성공 플래그를 직접 쓰지 않는다. 화면 녹화/실제 손 검사가 아니다.
- `PersonalizedWorkspaceChecks.swift`: **통과**. 최신 비합성 revision 하나 선택, 미완료 최신 자료를 이전 완료본으로 대체하지 않음, 합성 파일 제외, 잘못된 버퍼 처리, 동일 JSON 증폭 모델 설치, frame 불일치 거절 및 이전 모델 제거.
- 기존 `check_reach_amplification.py`: **통과**. 경계/증폭 공식, 오프셋·해제, 저장 모델/브리지 회귀.
- 기존 `check_summit_chest.py`: **449개 통과**. 기존 양손 정상 진입/가슴 기준 규칙 회귀.
- Unity Simulator Export: `TITLE_ENTRY_ORDINARY_EXPORT_PASSED`, Development Build 꺼진 측정 Scene·타이틀 통합. 최종 출력은 실험 Info.plist 플래그가 켜져 있다.
- Xcode Simulator Debug 컴파일 성공. 처음에 명령행 Bundle ID가 Framework에도 적용되어 설치가 거절되어, 앱 타깃만 별도 Bundle ID로 설정하도록 Export 원본을 수정했다.
- Xcode Simulator Release: 저장 공간 부족으로 패키징 중 한 번 실패. 이번 작업의 오래된 Debug 산출물을 정리한 뒤 빌드/설치 성공. 촬영용 SwiftUI 자동 명령은 생성된 Export에만 임시 삽입했고 최종 일반 앱에서는 제거했다. 원본/Export의 TitleView 일치를 확인했다. 이후 준비 단계에서 기존 타이틀 창을 중복 open하던 부분도 원본에서 제거하고 최종 Release를 재빌드했다.
- Unity Device Export: 일반 빌드 및 개인화 153개 검사 통과. Xcode `Debug / generic visionOS / xros 27.0` **BUILD SUCCEEDED**, 서명 비활성화. 앱/Framework의 Bundle ID 분리, 실험 플래그, 원본/Export TitleView 일치, 촬영 자동 명령 미포함을 확인했다. 실제 기기 설치·실행은 하지 않았다. Release 검증은 위 Simulator 대상이며 Device Release를 실행한 것으로 간주하지 않는다.

## Simulator 화면 확인

전용 `DYNO Personalized 18`에서 실험 앱 `com.dyno.personalized18`을 설치했다. 합성 예제·자동 UI 명령으로 게임 진입, 권장 손 표시, 일시정지, 증폭 OFF의 `AMP OFF · 1:1`/꺼진 스위치, ON 복원, 동일 홀드 위치와 재개를 화면/영상에서 확인했다. 촬영 후 앱을 지우고 자동 명령 없는 최종 일반 Release 앱을 다시 설치·실행했다.

핵심 영상: `.local-work/personalized-amplification-review.mp4` (19초). 실제 시선·핀치·손 움직임 검증은 아니다. 전체 촬영의 준비 화면에는 수정 전 중복 창이 포함되어 있어 검증용 핵심 영상은 증폭 비교 구간만 제공한다. 기준선 자체의 착용 시 가독성/몸 높이 정렬은 미검증이다.

최종 Simulator 앱: `.local-work/Builds/Simulator/DYNO-AB-18.app`.

기기용 프로젝트: `.local-work/device-export/Unity-VisionOS.xcodeproj` (`Unity-VisionOS` scheme). 기기용 서명 전 앱: `.local-work/Builds/Device/DYNO-AB-18.app`. 실제 Vision Pro 설치에는 Xcode에서 개발 팀/기기 서명을 설정한 빌드가 필요하다. 별도 앱 `DYNO A-B 18`이므로 기존 앱의 측정 저장소를 자동 공유하지 않는다.

## 검사 중 발견한 테스트 환경 문제

Editor 초기 전체 재생은 `EditorApplication.update`에서 프레임 delta를 반복 사용하여 모의 손의 이동/관측 시각이 어긋났다. 테스트를 프레임당 한 번·실제 표본 간 시간차로 수정하고 통과했다. 주변 홀드의 의도치 않은 선획득을 피하도록 테스트 손은 벽 앞에서 위치를 맞춘 다음 접근한다. 게임의 속도·추적 판정은 완화하지 않았다.

Editor 시작의 기존 Unity SearchDatabase 인덱싱 예외는 별도 로그에 남는다. 개인화 검사 예외와 구분한다.

## 실제 손에서 남은 확인

명치 기준선의 편안함, 초기 자세 재등록 오차, 손바닥 측정과 손가락 접점 차이, 실제 권장 손 사용, 증폭 on/off의 실제 난도, 느린 뻗기/5초 종료, 좌우 비대칭·피로·반복 사용, 안경 착용 가독성과 실제 시선/핀치. 측정의 지원 영역 포함을 안전·최대 신전·치료 효과 보장으로 해석하지 않는다.
