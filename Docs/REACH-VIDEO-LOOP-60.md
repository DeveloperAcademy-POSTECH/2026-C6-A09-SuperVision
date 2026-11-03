# Issue #60: instruction video looping

Guidance (`calibrating`) and preparation (`movementPreview`) play the current
instruction clip repeatedly from 0 seconds. Entering measurement switches the
existing media box to its representative still frame and pauses playback.

The first complete pass still reports instruction presentation once. This preserves
the existing readiness gate: fresh stable hand input and the valid preparation
interval remain necessary before measurement. Subsequent loops reuse the same
item/token and send neither a new started event nor another completed event.
Video end never directly starts or completes a measurement or writes results.

User pause stops playback; resume continues the same pass. An end arriving during
pause rewinds but cannot resume playback until pause is cleared. Seek callbacks
check the current token, pause, still-frame and failure state before playing.
Explicit replay retains its existing behavior of starting a fresh presentation
and clearing preparation. Movement/hand changes and restart use the existing
instruction identity to dispose the old player and load the next clip from zero;
filename changes also reload the media if the view identity is retained.

Missing/failed initial playback retains the existing text fallback. A failure after
the first completed pass displays the existing fallback without revoking readiness.
The stall watchdog remains active during loops. Tracking, coordinates, measurement
completion, result computation, media assets and persistence are unchanged.

## Verification

Run the existing model checks and visionOS QA build from this Worktree:

```sh
python3 Tests/ReachFlowPreview/check_automatic_completion.py --output /tmp/reach60-auto-new
python3 Tests/ReachFlowPreview/build_preview.py --output /tmp/reach60-build-new
python3 Tests/ReachFlowPreview/run_window_ui.py \
  --app-output /tmp/reach60-build-new --output /tmp/reach60-ui-new \
  --device <booted-visionOS-simulator-UDID>
```

The media checks cover all six clips: first end rewinds and resumes, a second end
keeps one started/completed event and the same token, pause/resume works after
looping, measurement suppresses late end events, and disposal removes the item.
Existing replay, stale-item, corrupt/missing media, stall, measurement and save
failure/retry checks remain in the suite.

This QA app compiles production SwiftUI/session/store code with synthetic sensor
input. It does not build the exported Unity player or validate Vision Pro hardware,
real hand tracking or device accuracy.

Verified on 2026-11-03 (Korea time), Xcode 26.6 / visionOS 26.5 Simulator:

- Model regression: 100 checks passed, zero failures.
- Production-source visionOS simulator QA app build: passed.
- AVFoundation / window / save-retry QA: 145 checks passed, 30 screenshots.
- `git diff --check`: passed.

Local evidence: `/tmp/reach60-auto-open/automatic-cases.json`,
`/tmp/reach60-build-final/source-manifest.json`, and
`/tmp/reach60-ui-final/ui-result.json`. An initial UI run exposed a QA ordering
assumption when restoring missing media; the fixture now waits for the fresh
presentation before confirming readiness. The final full run passed.
