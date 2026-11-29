# 실행·검증 가이드: Unity Editor / visionOS Simulator / Vision Pro

## 1. Clone 후 준비

1. `DYNO unity/Assets`, `DYNO unity/Packages`, `DYNO unity/ProjectSettings`가 존재하는지 확인합니다.
2. `Native/AppUI/RehabBridgeProbeViews.swift`가 저장소에 있는지 확인합니다. v2 Postprocessor의 **필수 파일**입니다.
3. `DYNO unity/Assets/Plugins/Native/`에 `GestureReachPlugin.swift`, `RehabBridgeProbePlugin.swift`, `ReachGuidanceFlow.mm`가 있는지 확인합니다.
4. Unity Hub에서 저장소 안의 `DYNO unity`를 Unity **6000.3.27f1**로 엽니다.
5. Unity가 패키지를 로드하도록 둡니다. 현재 `Packages/manifest.json`에서 확인한 핵심 버전: `com.unity.xr.visionos 3.3.1`, `com.unity.xr.hands 1.7.3`, `com.unity.xr.interaction.toolkit 3.3.2`, `com.unity.render-pipelines.universal 17.3.0`.
6. 프로젝트에서 `.meta`가 사라지거나 GUID가 바뀌지 않았는지 확인합니다.

**Scene 주의:** 기본 `EditorBuildSettings.asset`과 `ReachMeasure-visionOS` Build Profile에는 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`가 모두 등록되어 있습니다. Forest 씬은 게임 시작 시 additive로 로드됩니다.

## 2. 환경별 테스트 매트릭스

| 환경 | 검사할 내용 | 이 환경만으로 확인할 수 없는 내용 |
|---|---|---|
| Unity Editor | 측정 모의 입력, Forest 씬 참조, 런타임 코스 회귀 검사 | Swift 네이티브 계산 및 SwiftUI Window |
| visionOS Simulator | Unity Xcode 빌드, 측정 제어 창과 Forest 포함 씬 목록 | 실제 XR Hands 관절 신뢰성 및 환자의 움직임 측정 |
| Vision Pro Device | 실제 손 추적, 거리·체류 시간 Swift 판정, 공간 안정성 | 실기기에서 검증하지 않은 기능을 선제적으로 완료 표시하지 않기 |

### Unity Editor

1. `ReachMeasurementSetup.VerifyBatch`로 `ReachMeasurement_Preview`의 브리지와 카메라를 확인하고, `ReachUnityParityChecks.VerifyBatch`로 씬의 Play Mode 렌더링과 입력 변환을 확인합니다.
2. `Lv_Forest_ClimbEnvironment`를 열어 Forest 환경이 XR Origin 없이 편집 가능한지 확인합니다.
3. `DevelopmentCourseChecks`로 런타임 코스와 additive Forest 로드를 확인합니다.

현재 양팔 연속 측정은 `python3 Tests/check_reach_check_flow.py`로 확인합니다. 합성 손 입력으로 양손 인식, 왼팔에서 오른팔로 전환, 현재 팔 재측정, v4 저장과 게임의 증폭 팔 선택을 확인합니다. 저장 실패와 재시도는 `python3 Tests/check_reach_data_flow.py`로 현재 양팔 흐름에서 검증합니다. 이전 v2·v3 파일은 `python3 Tests/check_unaffected_reach.py`로 고정된 합성 기록을 읽어 검증합니다.

#### 손 관절·머리 움직임 재생

수정 중인 씬은 먼저 저장하고 아래 메뉴를 실행합니다. 별도의 테스트 씬에서 Play Mode로 진입하며, Play를 끄면 이전 씬 구성을 복원합니다.

- **DYNO > Checks > Direct Game XR Hands and Head Preview**: 시뮬레이터의 ‘바로 게임하러 가기’와 같은 빌드 설정 함수와 진입 명령으로 생성형 코스를 만듭니다. 바닥을 임의로 지정하지 않아 AR 바닥이 없는 경우의 눈 높이 1.1m fallback을 사용합니다. 현재 생성형 코스의 추천 경로를 따라 양손 관절과 머리 움직임을 재생하고, 모든 도전 홀드·정상 양손 잡기·착지·결과 화면까지 확인합니다. 높이·잡기·완료 상태를 직접 쓰거나 게임 타이머를 늘리지 않습니다. 중간에 데이터 지연과 추적 상실도 넣으며, 복구 시 실제 손을 표면 밖으로 움직였다가 다시 잡습니다. 완료 후 Play Mode가 종료됩니다. 기기의 코스 시드·더미 자료·잔디/나무 토글·카메라 위치까지 동기화하지는 않으므로, 완전히 같은 화면 비교에는 같은 조건이 필요합니다.
- **DYNO > Checks > Legacy 32-Hold XR Hands and Head Replay**: 예전 32개 홀드 코스로 전체 등반·복구를 검사합니다. 눈 높이 1.4m의 합성 바닥을 지정합니다. 시뮬레이터의 현재 생성형 코스와 지형 기준점이 달라, 이 모드의 화면을 시뮬레이터 외형 기준으로 사용하지 않습니다. 자동 등반이 끝나면 Play Mode도 종료됩니다.

- `TrackedInputReplayChecks`는 실제 녹화가 아닌 합성 손 관절과 머리 위치·회전을 사용합니다. 관절은 테스트용 `XRHandSubsystem` → 기존 `ClimbXRInput` / `GloveTrackingSource` → 잡기 판정 / 양손 글러브 경로를 통과합니다. `SetSimulatedHands`나 `SubmitSimulatedPose`로 결과를 직접 주입하지 않습니다.
- 회전·이동된 XR 원점, 양손 주먹/펴기, 한 손 추적 상실, 접촉 관절 누락, Dynamic/BeforeRender 구분을 검사합니다. 자동 등반에서는 60·90Hz 목표 주기로 관절을 공급하고 머리를 계속 움직입니다. 공급을 300ms 중단한 뒤 150ms 추적 상실과 복구도 재현합니다. 실제 전달 주기는 Editor 부하에 영향을 받습니다.
- Legacy 검사의 최종 성공 표시는 `TRACKED_INPUT_REPLAY_CHECKS_PASSED`입니다. 중간의 `TRACKED_REPLAY_SENSOR_CHECKS_PASSED`만으로 전체 통과를 판단하지 않습니다. 모든 공급자와 재생 코드는 `Assets/Editor` 안에 있어 기기 빌드에는 포함되지 않습니다.
- 분필 검사는 `SetState(Holding)`을 강제로 호출하지 않고 XR 입력으로 실제 잡힌 홀드의 마스크·강도와 렌더링 차이를 확인합니다. `DIRECT_GAME_XR_REPLAY_CHECKS_PASSED`가 현재 생성형 코스의 전체 완주 성공 표시입니다. 로그에는 실제 시드, 경로 단계 수, 분필이 찍힌 홀드 수와 도달 높이가 기록됩니다. `XR_REPLAY_ENVIRONMENT`에는 Terrain GUID와 잔디 행렬 해시, 눈–바닥 간격을 기록합니다.
- 격리된 프로젝트에서는 Unity를 `-batchmode -projectPath <프로젝트> -executeMethod TrackedInputReplayChecks.Run -logFile <로그>`로 실행할 수도 있습니다. Play Mode 검사가 스스로 종료하므로 `-quit`는 넣지 않습니다.
- 같은 명령에서 `TrackedInputReplayChecks.RunDirect`를 사용하면 현재 생성형 코스의 전체 등반·결과 화면 검사 후 자동 종료합니다.

환경은 원본 Terrain의 월드 축을 유지합니다. 네이티브 Terrain이 Transform의 회전을 따르지 않아 숲을 통째로 회전하면 잔디·강과 지형 페인트가 어긋나기 때문입니다. 숲 전체에는 바닥 높이 보정과 등반 이동을 함께 적용하고, 홀드·생성형 절벽만 사용자 방향으로 배치합니다. `ForestAppearanceChecks.Run`은 코스 방향 25/67/180도에서도 실제 Terrain 렌더링이 원본과 일치하는지 검사합니다. 미리보기 카메라에는 기기 씬과 같은 URP 추가 카메라 컴포넌트를 두어 Forest의 색 보정 적용 경로도 유지합니다.

2026-11-11 격리 프로젝트 검증: Direct Game 시드 37에서 추천 경로 20/20단계, 높이 10.584m, 분필 적용 홀드 20개와 정상 착지·결과 전환을 통과했습니다. 원본 대비 Terrain 이미지 비교는 방향별 307,200픽셀 중 색상 차이가 2를 넘는 픽셀이 3개였으며, 환경 배치와 잔디 9개 시점 회귀 검사도 통과했습니다. 다른 시드 전체나 실기기 성능을 검증한 결과는 아닙니다.

이 검사는 Unity 내부의 입력 처리와 환경 이동 회귀 검사입니다. ARKit 센서 정확도, 실제 손 모양의 리깅 품질, visionOS 머리 추적/공간 복구, Swift 브리지와 실기기 GPU 성능을 검증하지 않습니다. 특히 머리는 XR 기기 드라이버 대신 Camera Transform으로 공급합니다. 실제 기기 기록 파일을 읽는 기능은 포함하지 않습니다.

#### 부유섬 환경 및 렌더링 비용 검사

격리된 프로젝트에서 `FloatingDemoChecks.Run`을 실행하면 일반 부유섬(명령 12, 시작 방향 25도)과 긴 리치형(명령 15, 67도)을 연속 재생합니다. 기존 모의 손 입력으로 디오라마 진입·점프·로프·다음 섬·체크포인트 복원·최종 완료까지 검사합니다. `FloatingEnvironmentChecks`는 이 과정에서 Terrain의 월드 방향, 원본 재질/데이터, 환경 요소들의 상대 배치, 잔디 행렬과 등반 이동을 확인합니다. 각 모드의 바닥 이미지는 임시 폴더의 `dyno-island-12-ground.png`, `dyno-island-15-ground.png`로 저장됩니다. 두 모드 모두 `FLOATING_ENVIRONMENT_CHECKS_PASSED` 및 `FLOATING_DEMO_LANDED`를 확인해야 합니다. 2026-11-11 두 모드 모두 통과했습니다.

`ForestSubmissionBenchmark.Run`은 별도 Editor 프로젝트에서 `-batchmode -quit`로 실행합니다. 같은 시야/LOD/잔디 수를 유지하며 기존 클러스터별 제출과 묶음 제출을 ABBA 순서로 교차 측정합니다. GPU 작업은 각 샘플 뒤에 완료를 기다려 누적을 막고, 시간은 잔디 렌더링 콜백의 CPU 구간만 잽니다. Editor를 종료하는 검사이므로 작업 중인 프로젝트에서 실행하지 않습니다.

2026-11-11 Apple M5 / Metal, 640×480 단안 렌더링, 방식별 200개 샘플 결과:

| 조건 | 기존 CPU 중앙값 | 묶음 CPU 중앙값 | 감소율 |
|---|---:|---:|---:|
| 환경 정지 | 0.1708ms | 0.1009ms | 40.9% |
| 환경 이동, 같은 상대 시야 | 0.8396ms | 0.7608ms | 9.4% |

두 방식 모두 153개 클러스터·3,623개 잔디를 유지했고, 제출 횟수는 153→9회(94.1% 감소), 준비 후 관리 메모리 할당은 샘플당 0바이트였습니다. 전체 게임 프레임 시간이나 Vision Pro FPS를 뜻하지 않습니다. 이동 중에는 잔디 월드 행렬 재계산 비용이 남고, 같은 잔디 메시를 계속 그리므로 GPU 부하는 별도 측정해야 합니다.

후속 `codex/grass-transform-cache`에서는 묶음 렌더링을 유지하며, 화면 밖 클러스터의 행렬 계산을 미루고 순수 이동일 때 원본 행렬의 위치 성분만 갱신합니다. 회전/크기 변경은 전체 행렬 곱셈을 사용하며, 숨겨졌다 다시 나타나거나 체크포인트로 돌아와도 현재 부모 변환에서 복원합니다. 버퍼는 최초에 모두 확보해 재등장 시 할당을 피합니다.

동일 M5/Metal 벤치마크에서 직전 커밋 대비 등반 조건의 CPU 중앙값은 **0.7502→0.2648ms(64.7% 감소)**, p95는 0.7776→0.2975ms였습니다. 정지 조건은 0.0970→0.1023ms였고 잔디 3,623개·제출 9회·준비 후 할당 0바이트는 동일했습니다. 이전 구현과 이동/회전/크기 변경/시점 전환 6개 화면을 비교한 결과, 각 307,200픽셀 중 채널 차이 2를 넘는 픽셀은 0개였습니다. 기존 `GrassBatchingChecks`에 이동·작은 위치 변화·시점 전환·복원 시 모든 제출 행렬을 원본 곱셈과 비교하는 검사를 추가했습니다. 실기기 전체 프레임 시간 개선율은 별도 측정 대상입니다.

분필 잔상은 Renderer의 월드 행렬을 비교해 이동 시 중심만 다시 계산하고, 회전/크기 변경 시 기존 `TransformVector` 계산으로 방향·크기를 갱신합니다. 잡기와 최초 표면 투영 계산은 유지합니다. 기존 `ChalkGrabRenderingChecks`에서 부모 이동·회전·비균일 크기·모델 압축·작은 이동·정지·PropertyBlock 초기화/다른 속성 보존을 검사합니다. 2026-11-11 최종 코드의 24개 변환 검사에서 원래 계산식 대비 벡터 차이는 0이었고, 실제 잡기 후 분필 이미지 차이 10,970/262,144픽셀을 확인했습니다. Direct Game 시드 37 전체 20/20단계·분필 20홀드·높이 10.584m·정상/착지/결과 전환을 통과했고 visionOS Development 빌드도 성공했습니다.

동일 Mac의 분필 앵커 1개 CPU 비교는 기존 계산과 캐시 메서드를 ABBA 순서로 각각 20,000회 실행했습니다. 1,000회 블록의 호출당 시간 중앙값은 정지 0.6010→0.3681µs(38.8% 감소), 이동 0.6271→0.4948µs(21.1% 감소), 매번 회전 0.6173→0.7479µs였습니다. 변환 변경은 측정 구간 밖에서 수행했습니다. 회전 시 전체 계산에 캐시 검사 비용이 추가되므로 모든 조건에서 빨라지는 것은 아닙니다. 두 경로의 준비 후 호출당 관리 메모리 할당은 0바이트였으며, 새 잔상을 만들 때는 앵커별 캐시 객체를 생성합니다. 이 미세 벤치마크는 전체 프레임 개선율을 뜻하지 않습니다.

같은 날짜 별도 M5/Metal Editor의 Direct Game 시드 37, 고정 카메라 `(1, 1.4, -2)`, 회전 `(20, 25, 0)`, 단안 1280×720에서 Metal System Trace로 GPU 비용을 확인했습니다. Unity GPU Recorder는 미지원이고 FrameTiming의 GPU 값은 0이어서 해당 값은 사용하지 않았습니다. 아래 값은 대상 Unity 프로세스만 필터링한 **프레임별 최상위 Fragment 구간 실행 시간 합의 중앙값**이며, 전체 GPU 프레임 시간/FPS가 아닙니다. Vertex/Fragment는 겹쳐 실행되므로 더하지 않습니다. 각 0.9초 비교 구간에서 전환 직후 0.25초와 마지막 0.1초를 제외하고 완전히 포함된 프레임만 집계했습니다.

| 임시 비교 조건 | Fragment 합 중앙값 | 표본 프레임 |
|---|---:|---:|
| 기본 환경, 비교 사이 5회 | 6.77–7.01ms | 회당 65–73 |
| Terrain 표면 제외 | 2.61ms | 86 |
| SSAO 기능 제외 | 4.00ms | 117 |
| 잔디 제외 | 4.79ms | 97 |
| 물 Renderer 제외 | 6.85ms | 68 |

이 시점에서는 Terrain·잔디 렌더링과 SSAO 경로가 우선 조사 대상입니다. SSAO 기능 제외는 관련 깊이/노멀 패스 비용도 바꾸며, 오브젝트 제외는 가려짐도 바꾸므로 각 차이를 독립적인 최적화 효과로 합산하지 않습니다. 별도 기본 환경 추적에서 Fragment 작업 비중은 일반 SRP 메시 약 72%, SSAO 약 21%, 그림자 약 2%였습니다. 그림자 제외 구간은 집계 조건을 만족하는 표본이 없어 비교 수치를 사용하지 않았습니다. 물은 이 카메라에서 차이가 작았을 뿐 다른 시야의 비용을 보장하지 않습니다. 모든 제외는 임시 진단 프로젝트에서만 적용했고 원본 품질/외형은 유지했습니다. 연결된 Vision Pro가 사용 불가 상태여서 실기기 GPU 병목/FPS는 아직 확정하지 못했습니다.

후속 GPU 조정은 Terrain의 `CNM Hex Height` 삼선형 샘플러 이방성 8→4와 SSAO Downsample 활성화로 제한했습니다. Terrain의 텍스처·색·무늬 혼합·노멀, 잔디 5,763개의 배치·재질·5m LOD 전환, SSAO 강도 0.4/반경 0.3/노멀 소스/샘플 수/양방향 블러는 유지했습니다.

잔디 클러스터 앞→뒤 정렬도 시험했으나 Fragment 합 6.77→6.89ms로 이득이 없었고 CPU도 약 0.013–0.016ms 늘어 최종 코드에서 제외했습니다. 기존 LOD1 전환을 4.5m/4m로 앞당긴 후보도 각각 6.84/6.83ms로, 원본 6.81–7.03ms의 변동 범위에 가까웠습니다. 중간 거리 잎 형태 차이에 비해 이득이 작아 원래 5m를 유지합니다. 전체 Depth Priming은 현재 `HoldChalkSurface`의 깊이 패스 부재와 모바일 TBDR 제약 때문에 활성화하지 않았습니다([Unity 6.3 Renderer 문서](https://docs.unity.com/en-us/engine/6000.3/manual/render-pipelines/universal-render-pipeline/urp-reference/urp-universal-renderer)).

원본 Terrain 생성 셰이더를 임시 복사해 같은 프로세스에서 원본/변경본을 교차 렌더링했습니다. 1280×720, 지면 가까이·낮은 시선·높은 시선·양쪽 측면 5개 시점에서 Terrain 필터 변경만의 평균 RGB 채널 차이는 0.005–0.35/255였습니다. SSAO Downsample을 포함하면 약 0.32–1.20/255이며 얇은 경계 음영에 차이가 남습니다. 측면 두 시점은 물 애니메이션 때문에 원본 반복 렌더 자체에도 평균 0.04–0.11 차이가 있어 이를 최적화만의 차이로 보지 않습니다. 이 비교에는 이후 제외한 정렬 후보도 포함됐으나 정적 시점 및 잔디 단독 검사에서 정렬의 이미지 차이는 사실상 없었습니다. 실험용 정렬/LOD 코드와 진단 셰이더는 원본 프로젝트에 남기지 않았습니다.

최종 Terrain+SSAO 구성만 별도로 원본과 3회 교차 측정했습니다. 위와 같은 M5/Metal Direct Game 조건에서 각 구간 1.5초, 전환 후 0.25초/끝 0.1초 제외, 원본 회당 150–156프레임·변경본 166–178프레임을 집계했습니다. 원본 4개 구간의 Fragment 합 중앙값은 6.80–6.93ms, 변경본 3개 구간은 5.89–6.15ms였습니다. 구간 중앙값들의 중앙값은 **6.89→6.11ms, 약 11.3% 감소**입니다. SSAO 패스의 프레임당 평균 합은 원본 약 1.40–1.47ms, 변경본 0.55–0.61ms였습니다. 이는 짧은 고정 시점의 GPU 작업량 비교이며 Vision Pro FPS/전체 GPU 프레임 시간이나 장시간 이동 성능 개선율이 아닙니다. 실제 게임 진입 화면에서도 원본/변경본을 확인했고, 최종 5m 잔디 설정의 9개 시점·거리 조합/이동 행렬/수량/이미지와 Terrain 배치 검사, visionOS Development 빌드를 통과했습니다. 실기기의 양안·머리 이동·가느다란 풀잎 주변 SSAO 품질은 추가 확인 대상입니다.

별도 임시 진입 하네스로 같은 프로세스에서 부유섬 명령 12를 세 번 실행하고, 매 프레임 640×480 화면을 실제 렌더링한 결과입니다. 기존 Editor/에셋 캐시는 유지했으며, 디오라마는 터치 가능해지면 자동으로 터치했습니다. 각 행은 시작 명령부터 해당 단계까지의 누적 시간입니다.

| 단계 | 첫 진입 | 재진입 1 | 재진입 2 |
|---|---:|---:|---:|
| 환경 연결 완료 (`forest-bound-to-course`) | 0.427초 | 0.037초 | 0.055초 |
| 숲 전환 완료 (`forest-reveal-complete`) | 3.827초 | 3.400초 | 3.421초 |
| 디오라마 종료 후 플레이 (`game-playing`) | 12.737초 | 12.293초 | 12.310초 |

환경 준비 이후에는 약 3.35초의 덮기/숲 전환과 약 8.9초의 디오라마 진입이 포함됩니다. 최초 숲 렌더 요청과 GPU 읽기 완료 대기는 40.5ms, 재진입은 6.1/10.2ms였지만 이는 진단용 화면의 처리 시간이며 헤드셋 표시 지연이 아닙니다. 기존 시뮬레이터 로그와 실행 환경·캐시·코스가 달라 이 수치를 과거 대비 로딩 개선율로 사용하지 않습니다. 당시 연결된 Vision Pro가 사용 불가능 상태여서 실기기 FPS는 측정하지 못했습니다.

기기 비교는 같은 SDK·빌드 옵션·코스·시점·잔디/나무 설정을 유지합니다. Development Build에서 진입의 `[GameEntryTiming]`과 안정화 후 최소 10초 단위의 `[ForestPerf] avgFps/avgFrameMs/p95FrameMs`를 기록합니다. `settings grass=... trees=...`만 있는 로그로는 FPS 개선을 계산할 수 없습니다. 최초 진입과 재진입은 캐시 영향 때문에 따로 비교하고, 부유섬의 디오라마 터치 대기/연출 시간도 파일 로딩 시간과 구분합니다.

### visionOS Simulator — 기본 흐름

1. Unity `File > Build Profiles > visionOS`에서 **Simulator SDK**를 선택하고 **Development Build**를 켭니다.
2. 새 Xcode 출력 폴더로 Build합니다. `[SuperVisionPostprocess] OK: AppUI=..., SwiftCore=..., newReferences=...` 로그를 확인합니다.
3. Xcode 앱 타깃의 `RehabBridgeProbeViews.swift`, Framework 타깃의 네이티브 Swift 소스 등록을 확인합니다. **수동 파일 추가나 WindowGroup 삽입을 반복하지 않습니다.**
4. Xcode **Debug** 구성으로 Apple Vision Pro Simulator에서 Run합니다.
5. 측정 창에서 손 선택 → 시작 → 세 동작 기록/수동 완료를 확인합니다.
6. Forest 환경을 포함한 개발 export에서는 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`가 모두 포함되는지 확인합니다.

### v2 새 Swift 파일 자동 등록 smoke test

1. `Native/AppUI/TestAdditionalView.swift`를 임시로 만들고 간단한 SwiftUI View를 정의합니다. Xcode 앱 타깃 `Compile Sources`에 등록되는지 확인합니다.
2. `Native/SwiftCore/SwiftCoreSmokeTest.swift`를 임시로 만들어 `public func smokeTestValue() -> Int { 1 }` 정도의 독립 Swift 함수만 작성합니다. UnityFramework 타깃 등록을 확인합니다.
3. 새 Unity Build 또는 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...`를 실행합니다.
4. Xcode Build가 성공하는지 확인합니다. 이 단계만으로 앱 타깃에서 Framework SwiftCore의 타입을 직접 참조할 수 있다고 가정하지 않습니다.
5. 임시 파일을 제거하고 **새 출력 폴더로 재빌드**합니다. 기존 Export는 삭제된 Swift 파일의 과거 Xcode 참조를 자동 정리하지 않습니다.

### Vision Pro Device

1. Unity **Device SDK**로 별도의 Xcode 출력을 생성하고 Signing/Bundle Identifier/기기 연결을 확인합니다.
2. 실제 기기에서 측정 제어 창, XR Hands 관절 추적, 세 동작 기록과 Forest 환경 로드를 순서대로 점검합니다.
3. **아직 전체 실기기 검증 완료라고 기록하지 않습니다.**

## 3. Xcode 및 공간 관리 주의사항

- **이미 Immersive Space가 연결되거나 opening 중**이라면 `openImmersiveSpace(id: "CompositorSpace")`를 다시 호출하지 않도록 관리해야 합니다. 최근 Simulator 로그에는 `Unable to present another Immersive Space when one is already requested or connected`가 발생했습니다.
- 현재 SwiftUI 코드의 `isOpening`은 **해당 View 내부의 중복 탭**을 막을 뿐, 앱 전체의 space 상태를 완전하게 동기화하는 해결책은 아닙니다.
- Forest 씬은 XR Origin 없이 additive로 로드됩니다. 측정 씬의 XR/AR 구성과 중복하지 않도록 유지하세요.
- Xcode에서 변경한 내용은 `Native/` 또는 `DYNO unity/Assets/Plugins/Native/` 원본에도 반영하세요. 빌드 산출물은 Git에 올리지 않습니다.

## 4. 로그 메시지별 대응

| 로그/증상 | 해석/조치 |
|---|---|
| `[SuperVisionPostprocess] OK` | 소스 등록/WindowGroup 삽입 완료. **Xcode 컴파일·실행은 별도 확인** |
| `[SwiftBridge] Ping result = 12345` | 해당 네이티브 C ABI 연결 성공 |
| `Authorization requests cannot be performed on Simulator` | 시뮬레이터의 권한 제한. Device 손 추적과 구분 |
| `Unable to present another Immersive Space` | SwiftUI 중복 open 요청. 앱 상태 전이 점검 |
| `SwiftUI View not in scope` | Xcode `Unity-VisionOS` 앱 타깃의 Compile Sources 확인 |
| `EntryPointNotFound` 또는 linker 오류 | `.swift` 플러그인 타깃/심볼, `@_cdecl` / `DllImport` 일치 확인 |
| `Scene missing from Build Profile` | 활성 Profile의 Scene List 확인 |
| `2 URP assets included in build` | 현재 두 RPAsset 포함 안내; 그 자체로 빌드 실패 원인이 아님 |
| `TestRunBuilder`가 `PerformanceTestRun*.json` 생성 | Performance Testing 패키지 산출물. 의도하지 않았다면 Git Stage 제외/ignore 여부 확인 |




## 5. 측정 검증

측정 전용 Scene의 점·궤적과 세 동작 플로우를 구분해 확인합니다. 자유 궤적 기반 검사와 세 동작 검사를 혼동하지 않습니다.

### 1번: 측정 전용 Scene

1. `Tools > SuperVision > Measurement > Open Step 1 Preview`로 `ReachMeasurement_Preview`를 엽니다.
2. 기존 자유 궤적 검사에서는 Play 전에 `Use Three Movement Flow`를 끕니다. 손 선택 → 시작 → WASDQE 이동 → 종료 → JSON 저장을 확인합니다. 기본값은 세 동작 모드입니다.
3. T를 눌러 누락시키면 점이 숨겨지고, 복구 후 선이 새 구간으로 이어져야 합니다. 종료 후 관찰점 수는 증가하지 않아야 합니다.
4. 좌표 왕복 변환·−Z 앞 부호·고정 기준 검사는 `ReachMeasurementSetup.VerifyBatch`가 담당합니다.

Editor 가상 손은 실제 관절 유효성과 기기 추적을 검증하지 않습니다. 위 자동 검사는 동일 코드의 별도 복사본에서 통과했으며, 자세한 기록은 [검증 기록](../Tests/STEP1-VERIFICATION.md)에 있습니다. 현재 Desktop 프로젝트의 실제 기기 검증 완료를 뜻하지 않습니다.

### Vision Pro에서 남은 확인

- 측정 후 게임 시작까지 확인할 Device 빌드는 `ReachMeasurement_Preview`와 `Lv_Forest_ClimbEnvironment`를 포함하는 `ReachMeasure-visionOS` profile로 빌드합니다. 순수 측정 검증은 별도 복제 profile을 사용합니다.
- 선택 손의 파랑 손목·노랑 관절·초록 중간점이 실제 손을 따라가는지 확인합니다.
- 손을 가리거나 관절 입력을 잃으면 점과 유효 입력이 중단되는지 확인합니다.
- 1번에서는 머리를 돌려도 기록 궤적이 실공간에 유지되고, 누락 구간이 선으로 연결되지 않는지 확인합니다.
- SwiftUI 제어 창, JSON 저장·컨테이너 추출, 네이티브 링크와 렌더링을 확인합니다.

visionOS Build Support 설치와 서명이 필요합니다. Simulator에는 이 구현의 Editor 키보드 모의 입력이 없습니다. 세 동작 텍스트 안내·수동 완료는 구현되어 있으며, 왕복 자동 완료는 추가되었으며 주변 장애물 검사·전체 가동범위/후보 생성은 포함되지 않습니다. 실제 손 추종 완료 기준은 Vision Pro 검사 전까지 대기입니다.


## 6. 세 동작 수동 대체 경로 검증

기존 측정 Scene의 `Use Three Movement Flow`를 켜고 수동 경로만 검사할 때는 `Automatic Movement Completion`을 끕니다. Editor Inspector 또는 기기 SwiftUI에서 준비→손 선택→시작(머리 기준 고정)→손 인식 2초→동작별 준비 3초→측정→수동 완료(N/버튼)를 세 번 수행합니다.

- 인식/준비 중 관찰점 수가 증가하지 않는지 확인합니다. 무효 입력 후 카운트다운이 다시 시작되어야 합니다.
- Measuring에서 손을 잃어도 phase/index가 유지되고 무효 좌표를 기록하지 않아야 합니다.
- 자동 모드를 끈 이 검사에서는 N/수동 완료 외에 다음 동작으로 넘어가지 않아야 합니다.
- 다음 동작의 첫 점은 이전 동작과 다른 segment이며, JSON의 movementId 순서는 horizontalSweep/frontalArc/sagittalArc입니다.
- 마지막 수동 완료는 Completed, 전체 종료/앱 중단은 Interrupted입니다. 준비 중 전체 종료도 가능하며 시작 전으로 자동 돌아가지 않습니다.
- schema 5(기존 schema 2/3/4의 확장)의 동작별 개수·수동 완료 여부와 JSON 직렬화 왕복을 확인합니다. 빈 동작을 가짜 관찰점으로 채우지 않습니다.
- UI에 주변 공간 검사·홀드 후보 계산·추정 영역·홀드 배치 미구현 안내가 표시되어야 합니다.

`ReachMeasurementVerification.VerifyPlayBatch`에 이 항목의 자동 검사를 추가했습니다. 별도 복사본에서 동일 코드의 Play 검사와 기존 궤적/Follower 회귀 검사 통과, 기기 분기 C# 컴파일과 Swift 문법 검사를 확인했습니다. Vision Pro 네이티브 링크·실제 추적·화면 배치는 아직 미검증입니다. 수동 플로우 사용법은 [실행 안내](MEASUREMENT-STEP1-KO.md)입니다.


## 7. 휴식·재개 / 동작별 추적 품질 검사

- Measuring에서 P/휴식 버튼 → 움직이거나 T로 손을 잃어도 좌표 수와 누락 구간 수가 늘지 않아야 합니다.
- 같은 동작 재개 후 동작 인덱스/고정 원점이 같고 첫 점은 다른 segment여야 합니다. N/수동 완료는 휴식 중 무효입니다.
- 인식·준비의 누락은 trackingGaps에 포함하지 않습니다. 측정 재개 후 손을 못 찾는 기간만 무효 관측으로 기록합니다.
- gap은 처음/마지막 무효 관측 사이로 계산하며, 복구가 늦었다는 이유로 마지막 관측 이후 시간을 더하지 않아야 합니다. 한 번의 무효 관측은 duration=0입니다.
- 사용자 휴식 구간과 누락 구간을 별도로 저장하고, 동작별 missingTrackingSeconds와 userRestSeconds가 서로 섞이지 않아야 합니다.
- 종료/동작 전환에서 열린 gap, 휴식 중 전체 종료에서 열린 rest를 닫고, 초기화에서 모두 지웁니다.
- schema 5의 JSON roundtrip, 동작별 요약, 모의 입력/비정상 좌표 원인 구분을 검사합니다. 개별 관절 실패나 가림 등 원인을 합쳐진 bool에서 추정하지 않습니다.

`ReachMeasurementVerification.VerifyPlayBatch`에 위 자동 검사를 추가했습니다. 동일 코드의 별도 복사본에서 휴식/품질과 기존 세 동작·궤적·Follower 회귀 검사 통과를 확인했습니다. 기기 분기 C# 컴파일 및 Swift 문법 검사도 통과했습니다. native 링크·기기 추적·기기 UI 배치는 여전히 Vision Pro 검증 대기입니다.


## 8. 왕복 자동 완료 회귀 검사

Play 전에 Automatic Movement Completion을 켭니다. 손을 잠깐 두고 출발 위치를 정한 다음 연속으로 나갔다 돌아와 머무르는 입력을 사용합니다. 정지 입력만으로는 넘어가지 않아야 하고, 자동 감지가 어려우면 기존 수동 버튼을 사용할 수 있어야 합니다.

검증용 복사본에서 아래 항목이 통과했습니다.

- 실제 Swift 원본 RoundTripDetector를 추출해 같은 연속 입력을 실행: 0.125초 간격의 입력에서 Swift/Unity 모두 index 39에 완료.
- 정지·단일 스파이크·3초 미만 입력으로 완료되지 않음.
- 출발/지지된 최대 거리 이후 휴식·추적 누락·좌표 점프에서 감지 상태 전체 초기화. 복구 후 복귀/정지만으로 이전 이동과 합쳐 완료하지 않음.
- 유효 연속 왕복의 자동 다음 준비 전환, 마지막 동작 자동 전체 완료.
- 자동 활성 상태의 수동 대체 완료, 마지막 점의 원래 동작 라벨 보존.
- schema 5의 자동/수동 원인과 JSON 직렬화 왕복, 기존 세 동작·휴식·품질·Follower 검사 유지.
- 기기 분기 C# 컴파일, 변경 SwiftUI 문법 검사.

`[ReachRoundTrip] VERIFIED: Swift parity, no stationary/spike/short-trip completion, rest/loss/jump resets, manual fallback, final auto completion, reasons/JSON.`

실기기 검증은 아직 대기입니다. 위 결과는 해당 합성 입력의 코드 동작 확인이며 실제 센서 오차·사용자별 왕복 검출 성능을 보장하지 않습니다. 원본과 다른 초기화 정책/개발 임계값은 [실행 안내](MEASUREMENT-STEP1-KO.md)를 참고하세요.


관찰된 도달 범위의 데이터 계약·자료 부족 기준·Inspector 사용법은 [관찰 범위 요약](OBSERVED-REACH-RANGE-KO.md)을 참고하세요. 새 저장분은 두 모드 모두 schemaVersion=5 / inputContractVersion=1이며, 이전 JSON을 읽어 계산하지 않습니다.


## 9. 관찰 범위 요약 검사

`ReachMeasurementVerification.VerifyPlayBatch`에서 signed X/Y/Z min/max/span, 동작별 분리, 빈 기록/전부 무효/1~2점/구간·시간 연속성 부족, 정지 폭 0, 준비·휴식·비유한 좌표·시간 제외, C# 스냅샷 독립성, 실제 JSON 파일 저장·역직렬화·환경 미실시를 검사합니다. 기존 플로우/휴식/품질/왕복/Follower 회귀도 함께 실행합니다. 검증용 복사본의 Unity 6000.3.27f1 Play 검사 exit 0, UNITY_VISIONOS C# 분기 컴파일 및 SwiftUI 문법 검사 통과를 확인했습니다. 네이티브 링크/실기기 추적/Inspector의 시각적 배치는 자동 검사 범위 밖입니다. 실행 중 Unity SearchDatabase 인덱싱 예외는 기존 환경 문제로 별도 기록했습니다. [검증 기록](../Tests/STEP1-VERIFICATION.md)과 [수동 확인 절차](OBSERVED-REACH-RANGE-KO.md)를 참고하세요.
