# ReachMeasure — 측정과 결과 확인 (2026-10-29)

현재 작업 원본은 이 `2026-C6-A09-SuperVision` 저장소입니다.

**[변경 이력·현재 기능·Unity ↔ Xcode 개발 방법](Docs/REACHMEASURE-DEVELOPMENT-GUIDE-KO.md)**을 먼저 읽어주세요.

현재는 시작·손 선택·기준 고정·주변 공간 확인·세 동작·결과 확인까지 제공합니다. 요청에 따라 홀드 후보 계산·후보 필터링·후보 미리보기·JSON 내보내기/자동 저장·홀드 프로필 저장을 코드에서 제거했습니다. 결과는 앱 실행 중 메모리에만 유지합니다.

Unity: `DYNO unity`를 6000.3.27f1로 열고 **ReachMeasure-visionOS** 프로필을 선택합니다.
최신 내보내기: `Builds/ReachMeasure-MeasurementOnly-20261029/Unity-VisionOS.xcodeproj`.

원본 소스를 수정한 뒤 Unity에서 Build해 Xcode 프로젝트를 생성하고, Xcode에서 서명·기기 설치·실행을 합니다. 이전 Xcode 내보내기에 최신 소스가 자동 반영되지는 않습니다. 기존 클라이밍 프로필과 원본 ReachMeasure는 보존했습니다.

10월 28일 원본 전체 연결의 기록은 [당시 기능 대응표](Docs/REACHMEASURE-PARITY.md)에 보관합니다. 현재 기능 범위는 10월 29일 안내를 우선합니다.
