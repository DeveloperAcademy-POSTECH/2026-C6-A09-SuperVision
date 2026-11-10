# Swift 공간 렌더링 비교 모드 (Unity 없이 실행)

`build_preview.py --native-spatial`은 별도 bundle `com.supervision.ReachNativeSpatialPreviewQA`를 만든다. 기존 Unity 앱과 기본 QA 앱을 대체하지 않는다.

- RealityKit ModelEntity의 빨간 구(지름 0.12m), SwiftUI glassBackgroundEffect Attachment의 500×250 안내/단일 단계 배지, 실제 관측 DTO의 흰 점선 메시를 표시한다.
- 진행 정도는 별도 막대 없이 glass 패널 자체가 아래에서 위로 채워지는 방식으로 표시한다. 체크 화면은 전체가 채워지며, 실제 손 기반 snapshot 진행률을 사용한다.
- 기존 ReachSession/Coordinator/Store와 Unity에도 보내는 동일한 표시 snapshot을 사용한다. 렌더러에 출발점·완료·경로 clock 판정을 복제하지 않는다. native 좌표의 -z 전방을 그대로 사용한다.
- 팔 선택·양손 인식·첫 시작 버튼은 기존 ContentView를 사용한다. Start 후 2D 창을 닫고, 정상 저장 완료 시 가동 범위 결과창은 다시 열지 않는다. 중단·저장 실패 시 복구 UI는 유지한다. run loop는 창 수명과 분리한다.
- **합성 손/머리 입력 전용 비교 앱이다.** 수동으로 팔을 선택하고 시작할 수 있지만 실제 손 추적·어깨 측정·권한 처리는 연결하지 않는다. 앱 내부에 합성 입력 표시가 유지되며 저장도 별도 synthetic 컨테이너다.
- `--flow-preview-autoplay`를 전달할 때만 첫 시작 버튼을 대행한다. 기본 실행에서는 사용자가 시작을 누른다.
- Attachment의 실제 bounds로 폭 0.42m를 맞추고, Unity와 같은 공 위 0.23m 위치에 표시한다. 사용자 머리를 따라 움직이는 UI를 추가하지 않는다. 실기기 선명도/가독성/시야 범위는 별도 확인한다.

```sh
python3 Tests/ReachFlowPreview/check_native_trail.py
python3 Tests/ReachFlowPreview/build_preview.py --native-spatial --output /tmp/ReachSwift-build
python3 Tests/ReachFlowPreview/run_preview.py --native-spatial --app-output /tmp/ReachSwift-build --output /tmp/ReachSwift-run --device <visionOS-Simulator-UDID> --record
```

직접 조작할 때는 생성된 앱을 Simulator에 설치한 후 autoplay 인수 없이 실행한다. Unity Metal CompositorSpace에 RealityView를 얹은 구현이 아니라, **독립 QA 앱의 RealityKit ImmersiveSpace**다. 제품 적용에는 native ARKit 센서 adapter와 공간 수명 통합 검증이 추가로 필요하다.

기존 Unity 선택 이유는 #75·#78에서 기존 Unity 렌더러 재사용을 명시했고, 제품의 3D 공간이 Unity Metal을 사용하기 때문이다. SwiftUI 공/공간 UI가 불가능해서가 아니다. 현재 비교 모드는 이 경계를 바꾸지 않고 native glass와 렌더링을 평가한다.

---

# Issue #78 Unity 공간 UI QA

`python3 Tests/check_reach_spatial_progress.py --output <fixtures>`는 실제 Session의 준비·관측·이탈·복귀·완료와 재측정, 좌우 배치, 건측/과거 결과 제외를 검증한다. raw/result 계산은 UI로 변경하지 않는다. 완료 진행 바는 실제 동작이 끝난 칸만 1로 채우는 3칸 구조이며 준비·이탈·복귀의 부분 진행률은 사용하지 않는다. 안내는 최초 정면 고정, 폴더·3칸은 공 영역 위쪽의 별도 앵커로 검증한다.

Unity 검증은 production `ReachSpatialProgress`, `ReachUnityPlatformBridge`, `ReachDottedTrail` 및 Resources/ReachProgress를 포함한 독립 Unity 프로젝트에서 `Tests/ReachSpatialProgressRenderingChecks.cs`를 Editor 스크립트로 컴파일한다. `REACH_SPATIAL_FIXTURES=<fixtures> REACH_SPATIAL_SCREENSHOTS=<captures> Unity -batchmode -projectPath <project> -executeMethod ReachSpatialProgressRenderingChecks.Run -logFile <log>`로 실제 한글·폴더·진행 바·상태 수신·늦은 재생성·픽셀/잘림을 확인한다. 캡처는 패널 검토용 카메라의 실제 Unity 렌더이며 실기기 또는 Unity Player 실행 결과가 아니다. 기존 센서/공/저장 회귀는 별도로 계속 실행한다.

# Issue #75 공 안내 QA

`check_reach_ball_guidance.py --output <folder>`는 production 경로·clock·첫 버튼·이후 자동 준비·추적 누락·휴식·실제 손 왕복·최종 저장을 좌우별로 검증하고 `display.json`을 생성한다. Unity Editor에서 production `ReachUnityPlatformBridge`/`ReachDottedTrail`와 `Tests/ReachBallRenderingChecks.cs`를 컴파일하고 `REACH_BALL_DISPLAY=<folder>/display.json -executeMethod ReachBallRenderingChecks.Run`으로 실제 DTO·구 분리·좌표 변환·점선 gap/reset/config를 검증한다. 실측 센서·실기기 또는 Unity Player 실행 검증은 아니다.

Full autoplay는 첫 동작의 준비 완료 후 한 번만 `startFirstMovement`를 호출한다. 후속 두 동작은 이 호출 없이 준비 조건으로 자동 시작해야 한다. 기존 #69의 격리 자동 완료 테스트는 `usesBallGuidance=false`인 self-paced API를 계속 검증한다. Figma 690:1229 패널을 영상 위에 추가했고 기존 영상은 그대로 유지한다.

# ReachMeasure flow QA (visionOS Simulator)

Issue #73 full autoplay first recognizes both hands and captures the unaffected hand
in that same pose. It saves an independent model prior, then runs the unchanged
affected three movements. The full app must build two results (one model, one graph)
with different attempts. `check_unaffected_reach.py` verifies recognition, inference,
source parameters and storage. The older #69 isolated automatic harness still tests
only the affected protocol, including its single final graph build.


Issue #69: new sessions measure only the selected affected arm's three movements.
The automatic harness independently runs both affected-side selections; each must
produce three automatic completions, two checkpoints and one final workspace.
Legacy bilateral compatibility/recovery is tested with unchanged v1 JSON fixtures
in WorkspaceChecks and ReachDataFlowChecks. Window UI QA runs two independent
attempts to retain all six existing video/layout checks; it never switches arms
inside a measurement attempt. Older six-task descriptions below are historical.


This target compiles the **production ContentView, ReachSession,
ReachMeasurementCoordinator and ReachWorkspaceStore**. The sensor input and Unity
transport are fake. It is **not the exported Unity player**, and it does not validate
real hand tracking, camera/plane sensing, Unity world markers, permissions or device accuracy.
A permanent QA/synthetic banner is visible. Production source files are never rewritten.

Requirements: Apple Silicon Mac, Xcode, installed visionOS 26.x Simulator runtime.
No packages are downloaded and no real device is required. The normal app is not replaced.
The QA bundle ID is `com.supervision.ReachFlowPreviewQA`; its synthetic files go to
its own `Documents/SyntheticPreviewRecords` container.

From the repository root:

```sh
python3 Tests/ReachFlowPreview/check_automatic_completion.py --output "$TMPDIR/ReachAutomatic-new"
python3 Tests/ReachFlowPreview/build_preview.py --output "$TMPDIR/ReachPreview-build-new"
xcrun simctl list devices available
```

Boot an available visionOS simulator if necessary (`xcrun simctl boot <device-UDID>`),
then wait with `xcrun simctl bootstatus <device-UDID> -b`. Run and record:

```sh
python3 Tests/ReachFlowPreview/run_preview.py \
  --app-output "$TMPDIR/ReachPreview-build-new" \
  --output "$TMPDIR/ReachPreview-recording-new" \
  --device <visionOS-device-UDID> --record
```

Each output directory must be new. To open the Simulator UI, use the Simulator app.
The runner waits up to 180 seconds and writes a screenshot/trace if the flow stalls.
It uses `simctl io recordVideo`: the movie contains actual rendered Simulator frames,
not an animation assembled from mock screenshots.

The autoplay adds an opt-in task to a **temporary copy** of ContentView to show welcome,
setup/affected-side selection, then call the existing `start(demo:true)` action.
The production `ReachSession.run()` demo gates automatically lock the head and prepare the next movement.
This is scripted QA, not a UI gesture automation or physical sensor test. The original
completion detector, six-task order and checkpoint/final callbacks are unchanged.
The QA driver now executes production `run()` and its fixed-blue-start demo generator, rather than a separate corrected trajectory.
It does not use `--demo-still` or call manual completion for the six-task replay.

The QA App has a transparent mixed `CompositorSpace` (RealityKit) so the production
Window's original open-space action can execute. It has no Unity compositor or real
sensor providers. Consequently a successful QA run is **not** evidence that hand tracking
works in Shared Space or with ImmersiveSpace removed.

Outputs: `preview-result.json`, `preview-trace.json`, `final-result.png`, and (with
`--record`) `reach-flow-simulator.mp4`. Result assertions require six automaticRoundTrip
reasons, six completion requests, final saved, and one final workspace build.
Raw/schema-compatible files remain in the QA application's separate data container:

```sh
xcrun simctl get_app_container <device-UDID> com.supervision.ReachFlowPreviewQA data
```

To pin production sources without changing branches, use `--ref <commit>` on build
and automatic checks. The selected revision must contain both #30 policy and the #32 `demoPalmPosition` fix; old `6bfcd28` is a historical pre-fix baseline, not a supported source for this QA version. The UI builder's
media/color assets come from the working tree; `source-manifest.json` records all Swift
source hashes and the pin. If #30 APIs are absent, the tools stop with a clear diagnostic.
Do not silently run this flow against the older 2-second-save implementation.

Optional inspection/compression of the actual recording:

```sh
xcrun swiftc -parse-as-library Tests/ReachFlowPreview/inspect_video.swift -o "$TMPDIR/reach-video-inspect"
"$TMPDIR/reach-video-inspect" <recording.mp4> <new-output-directory>
```

`inspect_video.swift` extracts actual video frames/metadata and exports a 1080p copy.
The automatic checks retain the old 40–45cm offset formula as a negative control,
then require the actual production demo generator to start/end at the fixed blue
start and complete all six tasks. Missing planes, short dwell, tracking/head loss,
slow polling, and a one-tick environment interruption remain explicit regressions.
The old window-flow report is historical evidence. Current changes and device checks
are documented in `Docs/REACH-AUTO-COMPLETION-STEP1.md`.

For a Debug device build, enable the launch argument `--reach-auto-diagnostics`.
Filter Xcode console for `[ReachAuto]`. At most one periodic record per second
(and a forced completion record) reports tracking validity/source age, actual tick
interval, environment blocker, fixed world start and detector interval/peak/radius/
return/dwell/elapsed. Diagnostics are bounded in memory and are not appended to
patient JSON. No extra periodic disk checkpoint is introduced.

## Step 3 Window/media exception QA

The actual Window uses a dark glass palette, centered SF Pro headings, a six-step
left-to-right arm progress indicator and fixed bottom actions. The six original
instruction MP4 files are unchanged; mirroring was explicitly declined. All six
contain moving demonstrations. Frame-accurate extraction uses zero time tolerance;
approximate keyframe extraction had initially made the left clips look stationary.

During measurement/preparation the UI renders a generated UIImage representative
frame, not a playing VideoPlayer. Requested/actual poster time is checked for all clips. Playback, frame-generation failure and replay have
no movement completion/save callbacks. After one full playback (from 0s for all six
clips), the UI reports instruction presentation to the session. Failed/stalled media
uses a three-second text fallback. Fresh stable tracking, not this callback alone,
fixes the start; a further three valid preparation seconds precede measurement.
Sagittal clips already show low → forward/up → low, so originals remain unchanged.
Manual preparation/reset remains under More. Report guidePolicy identifies protocol
ReachMeasure/three-plane-v2 without adding JSON fields.

Run the additional QA against a built Step 3 app:

```sh
python3 Tests/ReachFlowPreview/run_window_ui.py \
  --app-output <build-output> --output <new-ui-output> --device <simulator-UDID>
```

`WindowUICases.swift` uses real session actions, synthetic ticks and the existing
store fault hook. It verifies AVFoundation playback, freeze/pause/disposal for all
six clips, missing/corrupt media, tracking loss, rest, manual completion and final
save failure/retry without raw loss or a second workspace build. It captures 14 real
SwiftUI screenshots, with an acknowledgement handshake to prevent phase changes
before capture. These are state/action tests, not UI gesture automation and not a
headset test. The QA banner remains visible. No production logic is patched for
failure injection. Build outputs and captures stay outside Git.

The builder checks actual compiled Assets.car colors against source color tokens
and verifies the two Figma images exist in the catalog. Use decimal color component
strings (`1.000000`), since actool interprets the integer string `1` as 1/255.
Source manifests now include image/color/video resource hashes as well as Swift hashes.

## Step 3 measurement Window refinement (2026-11-01)

QA now uses the production measurement Window default, 880×750pt, with the synthetic
banner in a QA-only ornament outside the Window's layout. The production ContentView
contains no QA banner or geometry probe. The builder injects read-only geometry observers
into temporary compiler copies and records them in `ui-layout.json`.

`run_window_ui.py` now captures 30 real SwiftUI screens, including guidance, preparation
and measurement for all six movements. The suite retains the earlier 51 checks and adds
6 native-video aspect checks plus 42 layout/accessibility-target assertions (99 layout/media checks, plus six one-playback completion checks).
The captured media/heading/status/actions frames must match within 1pt across the three
phases. Each measuring media box must preserve 16:9, exceed the old 330pt height cap,
remain above actions, and retain a visible pause target at least 44pt tall. Window width
must be the production 880pt. These checks validate rendered frames and real model actions;
they do not simulate eye tracking, pinch gestures or test menus on a real headset.

The source videos are all 1920×1080. The live player uses AVPlayerLayer.resizeAspect
without transport controls covering the demonstrated hand; the existing replay action,
preview playback and generated UIImage still-frame policy are unchanged. No video is
mirrored or rewritten. The regular footer reserves the same height for Checkpoint status;
a storage error can expand the footer to keep the existing error details/retry accessible.

See `Docs/REACH-WINDOW-UI-REFINEMENT.md` for the Figma comparison, actual captures and
Vision Pro limitations. No Step 4 measurement definition or automatic preparation change
is included.

### Re-entry regression

Launch with `--demo --flow-preview-reentry` to close the QA immersive space after
bilateral capture and before affected-side selection, discard the unconfirmed pose, and reset the same
SwiftUI window. The product entry request must run again and reach the affected
protocol with a new attempt. Success is written to Documents/reentry-result.json;
no Unity or real hand input is used. A missing success file is a failed run.

### Bilateral capture before selection

Launch `--demo --flow-preview-select-left` or `--demo --flow-preview-select-right`
to demonstrate the product flow with synthetic bilateral observations. The QA driver
highlights a side after 2 seconds on the selection screen and confirms after 3 seconds.
Production still requires a user selection and confirmation. Both reach observations
are captured once, held in memory before selection, and saved via the existing
unaffected record after confirmation. Leaving before selection does not save a guessed
side. The affected introduction then uses the existing 5-second automatic guidance delay.
The old sequential API remains covered as a compatibility path; it is not the product entry.
