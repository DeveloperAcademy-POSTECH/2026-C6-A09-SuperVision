# 시스템 이탈·창 닫기 복구 검증 (#97)

날짜: 2026-11-05. 소스 기준: develop `e3a6abb` + `fix/#97-immersive-session-recovery`.

## 사용자 관찰과 코드 근거

사용자는 크라운/홈 이탈 때 네이티브 창이 흐려지고 홈 앱 아이콘이 나타나며, 복귀 시 Unity 몰입 화면 없이 창만 남는다고 보고했다. 창 X 닫기 뒤 소프트락도 보고했다. 이번 작업에서 Unity 프로세스가 종료됐다는 실기기 로그는 확보하지 않았다.

기존 게임 메뉴는 재개 명령만 전송하고, 창 캐시는 실제 닫힘을 반영하지 않았다. 시작 복구는 프로세스당1회였으며 Unity 갱신이 멈추면 타이틀 정리 ACK도 받을 수 없었다. Unity3.3.1 scene delegate는 개별 창의 비활성화를 Unity 앱 전체 통지로 직접 전달하고 있었다.

## 완료한 자동 검사

- `DevelopmentSessionRecoveryChecks.swift`: **142 assertions 통과**. 모든 게임 phase의 시스템 이탈/복귀·같은 프로세스 재진입·Unity 프레임 중단·준비 유예·중복 복구 방지·최종 창 background 복구·여러 창/몰입 공간 활성 합산·시작 명령보다 우선하는 복구 정리·늦은 UUID ACK를 검사했다. UIKit/Unity를 실행한 실기기 입력 검사가 아니다.
- `DevelopmentTitleReturnChecks.swift`: 기존 UUID/오래된 ACK/지연/취소/재시도와 실제 transport 정지 검사를 통과했다. 복구 뒤 오류가 다음 게임의 다시하기를 막지 않는 검사도 포함했다.
- `DevelopmentLaunchRecoveryChecks.swift`: 기존 설정·측정 데이터 보존과 최초1회 시작 복구 검사 통과.
- `check_session_recovery_export.py`: **실제 후처리 함수**를 추출·컴파일·실행하여 타이틀/제어 창의 고정 값, 기존 출력 업그레이드, 알 수 없는 delegate 거부, 반복 적용 동일성 및 Unity 중단 전 네이티브 이탈 통지 연결을 확인했다.
- Xcode27.1 / xrsimulator27 SDK 타입 검사: 복구/게임 메뉴 및 실제 transport/mailbox/네이티브 plugin 문법·타입 검사 통과. visionOS 최소 타깃2.0을 유지했다.

## 네이티브 통합 빌드

기존 일반 Unity Simulator 출력 `arrow68-normal-export`의 **별도 사본**에 최신 AppUI/SwiftCore/변경 plugin을 반영했다. Unity의 실제 PBX/Plist 라이브러리와 실제 `SuperVisionVisionOSPostprocessor.Apply`를 사용하고, Editor 컨텍스트만 검증용으로 제공해 두 번 적용한 결과가 동일함을 확인했다. 생성 delegate와 창 등록 및 모든 대상 Swift 파일의 원본 일치도 확인했다. 원래 출력/DerivedData는 수정하지 않았다.

이 검증의 Unity/IL2CPP 콘텐츠는 이전 #68 출력에서 재사용했다. 이번 변경은 Swift·Editor 후처리이며 게임 C#과 기존 C ABI를 바꾸지 않았지만, 이를 최신 develop 전체 콘텐츠의 새 빌드로 설명하지 않는다.

- [x] 최종 원본 동기화 후 Debug 전체 Xcode 빌드 — exit0 / BUILD SUCCEEDED
- [x] 최종 원본 동기화 후 Release 전체 Xcode 빌드 — exit0 / BUILD SUCCEEDED

로그: `.local-work/recovery97-native-{Debug,Release}-verified.log`, `recovery97-native-sync-verified.log`.

최신 develop 전체 일반 export도 시도했으나 숲/지형 셰이더 처리 중 본인 프로세스만 종료했다(exit143). 변경된 네이티브 소스 검증은 위 별도 출력으로 수행했다. 새 일반 Unity export 성공으로 기록하지 않는다. 빌드가 옮기거나 변경한 XR 설정·SDK 설정은 복원하고 본인이 생성한 임시 에셋은 정리했다.

## 실행·녹화 및 남은 확인

최초 전용 `DYNO Recovery 97` 부팅은 `launchd failed to respond` / NSPOSIXError60으로 실패했다. 2026-11-05 재시도에서는 CLI 부팅에 `Invalid connectionUUID specified`/22, Device Hub에 화면 연결 시간 초과/4002 및 display identifier 없음/19가 기록됐다. 이 단계는 앱 실행 전 환경 실패다.

새 전용 `DYNO Recovery 97 Retry`(visionOS27.0)에서는 초기 화면 연결 시간 초과 뒤 compact 뷰로 전환하여 홈 화면을 확인했다. 최종 네이티브 Debug 앱 설치(exit0)·실행(PID24755)·스플래시→타이틀 표시, Device Hub의 실제 Home 버튼으로 타이틀이 흐려지고 앱 아이콘이 나오는 동작은 **직접 관찰하고 녹화했다**. Unity/IL2CPP 콘텐츠는 위 #68 재사용 빌드라는 제한이 동일하다.

**게임 진입·게임 도중 홈 복귀·X 닫기 복구는 검증 미완료**다. 화면 내 타이틀 버튼과 홈 앱 아이콘 모두 클릭으로 전환되지 않았다. 콘텐츠 입력 모드 선택·반복/긴 클릭·포인터 캡처도 시도했으나 해결되지 않아 앱 코드의 원인으로 확정하지 않는다. 새 기기만 재시작한 뒤에도 화면 연결 시간 초과가 재발했다. 뷰어를 재연결하여 앱 재실행(PID27918)·타이틀을 다시 확인했으나 시작 버튼 입력 문제는 동일했다. 다른 작업의 기기나 공용 CoreSimulator 서비스는 종료하지 않았다.

로컬 재녹화: `.local-work/recovery97-title-home-confirmed.mp4`(H.264,3840×2160,약39초,정상 종료 및 전체 디코딩 검사), 보기용 `.local-work/recovery97-title-home-review.mp4`. 최초 녹화는 기기 종료와 겹쳐 파일이 손상되어 근거에서 제외했다. **타이틀/홈 표시 및 입력 시도 영상이며 소프트락 해결 성공 영상이 아니다.**

Vision Pro에서 크라운/홈 이탈→복귀→타이틀→새 게임, HUD/큰 메뉴/결과 X 닫기와 실제 렌더러 재생성이 남은 확인 항목이다. UIKit/Unity 실제 생명주기 순서와 기기 부하에서의 유예시간 적합성을 자동 검사 성공으로 대체하지 않는다. 실기기 설치/실행·해결 확인, 원격 코드 푸시/PR/병합은 수행하지 않았다.

## 재실행

```sh
xcrun swiftc Native/AppUI/DevelopmentSessionPolicy.swift Native/SwiftCore/DevelopmentTitleMailbox.swift Tests/DevelopmentSessionRecoveryChecks.swift -o /tmp/dyno-session-checks
/tmp/dyno-session-checks
python3 Tests/check_session_recovery_export.py
```
