# 실기기 평면 크래시 핫픽스 #42

## 확인한 원인

2026-11-02 실제 visionOS 27.0의 앱 `20261102.36` 종료 기록 3건에서 `objc_retain → RC_ReachPlaneExtent → ReachUnityPlatformBridge.Snapshot`의 EXC_BAD_ACCESS가 일치했습니다. 원본 로그는 기기 정보가 포함돼 로컬에만 보관합니다.

고정된 visionOS 패키지 소스의 `VisionOSPlaneSubsystem.ProcessPlaneArray`는 평면 정보를 업데이트 콜백 안에서 읽습니다. 콜백에서 빌린 nativePtr를 나중의 Update에서 ObjC 객체로 변환하던 경로를 제거했습니다. Unity 소유 provider의 `ar_plane_detection_provider_copy_all_plane_anchors`로 수명을 유지한 collection을 얻고 UUID가 같은 anchor의 pose와 extent를 한 번에 읽습니다. 새 세션/핸들러를 만들거나 패키지 캐시를 수정하지 않습니다.

## 자동 검사

- `DevelopmentLaunchRecoveryChecks`: 이전 카운트다운·명령·복귀 요청 제거, 설정/측정 보존, 같은 프로세스의 새 게임 창에서는 초기화하지 않는 검사 통과.
- `ReachPlaneSnapshotChecks.Run`: 회전되고 중심이 이동한 extent, tracking space, handedness, 잘못된 행렬 길이 검사 통과.
- `DevelopmentCourseChecks.Run`: 기본 develop의 카운트다운·등반·휴식/재개·결과·타이틀, 미니맵/장갑/초크/절벽 검사 통과. 정상 진입 #36은 별도 브랜치입니다.
- `Tests/check_reach_parity.py`: 기존 측정 상태·기하 회귀 및 변경 없는 원본 해시 검사 통과(기하/결과 1,474개).
- xros SDK에서 Objective-C++ ARC 구문 검사 통과.

소스 수준 검사와 시뮬레이터는 실기기 ARKit anchor의 수명 문제를 재현하지 못합니다. 빌드·재설치와 실제 카운트다운 재시험 결과는 별도로 기록합니다.

## 빌드 및 재설치

정상 진입 브랜치에 핫픽스 `c3a5ad9`를 병합한 `a8cee17`에서 BuildOptions.None / Device SDK export와 Xcode xros Debug·Release가 모두 통과했습니다. 별도 네이티브 ABI·AppUI 새 파일 등록도 이 출력에서 빌드했습니다. 기존 앱과 같은 설치 식별자로 build `20261102.42`를 업데이트했고 기기 앱 목록에서 버전을 확인했습니다. 실제 카운트다운/게임 진입은 사용자 재시험을 기다리는 상태입니다.
