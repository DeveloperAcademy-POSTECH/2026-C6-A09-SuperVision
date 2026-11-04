> 이전 부분 구현의 기록입니다. 새 원본 흐름과 검증 상태는 `Docs/REACHMEASURE-PARITY.md`를 확인하세요.

Desktop integration note: identical runtime code and scene were transferred to the existing feature branch. Verification below was performed in the Documents copy, not by reopening the Desktop project. Desktop ProjectVersion and package files were preserved.

# Step 1 verification

> **Historical record:** this file preserves verification evidence for the removed POC, including `Level_Fade` and `HandPoseFollower`. It is not a current runtime or regression-test specification.

Verified in Unity 6000.3.27f1, macOS Editor, batch mode.

Passed:

- Unity Editor C# compilation and measurement scene creation.
- Serialized source/tracking space/head/origin/material references.
- Measurement → world → measurement coordinate round trip.
- Forward-axis sign (forward is negative Z in exported coordinates).
- Frozen origin remains fixed when the head moves.
- Play mode: recording start, accepted samples, rejection of invalid observations.
- Play mode: separate line segments after tracking loss and abrupt-jump rejection.
- Play mode: stopped state accepts no samples; selected hand is locked until clear; clear resets data/reference.
- Separate C# compilation with UNITY_VISIONOS and without UNITY_EDITOR: passed. This checks conditional device code but is not an IL2CPP/native link or visionOS build.
- Swift frontend syntax parsing of the changed UI and bridge files: passed. This is not visionOS Swift typechecking/linking.
- Original Level_Fade/Level_Scroll/Level_Sphere and HandPoseFollower source: byte-identical to the source project.

Successful log markers:

```
[ReachMeasurement] VERIFIED: scene wiring, coordinate roundtrip, forward sign, frozen origin.
[ReachMeasurement] PLAY VERIFIED: start, samples, gap splitting, outlier rejection, stop, hand lock, clear.
```

The headless Editor also logged a Unity SearchDatabase indexing ArgumentOutOfRangeException during startup. The measurement checks completed with exit code 0; the exception originated in UnityEditor.Search, not measurement code. If it appears during interactive use, check the Console and allow project indexing to finish; visual behavior has not been inspected in an interactive Unity window.

Not verified: visionOS export/native linkage, actual Vision Pro permission and joint tracking, device render visibility, device file retrieval, physical tracking accuracy. Only MacStandaloneSupport is installed on this machine.

The copy was opened in 6000.3.27f1 (source: 6000.3.26f1). ProjectVersion reflects this. Direct package versions in manifest.json remain the source versions. Unity regenerated transitive locks for Burst 1.8.31 and Collections 2.7.1.

Rerun coordinate/scene checks with Unity batch mode and `-executeMethod ReachMeasurementSetup.VerifyBatch -quit`.
Rerun play checks with `-executeMethod ReachMeasurementVerification.VerifyPlayBatch` (omit `-quit`; the checker exits with status 0/1).

Unity must be closed for the same project before batch execution. A normal Editor Play run uses simulated input; device input requires a visionOS Device build.


## HandPoseFollower palm-mode follow-up

Added opt-in PalmMidpoint mode to the existing follower; SingleJoint remains the default. No existing scene or prefab was changed.

Verified in the Documents test copy using identical code:
- C# compilation with editor defines and with UNITY_VISIONOS without UNITY_EDITOR.
- Play mode midpoint marker matches the average of the two world joint positions.
- Marker diameter stays correct when the hand object has a small scale.
- Missing joint-update flags invalidate IsTracked and hide markers.
- Hand switching and component disabling invalidate prior tracking.
- Existing trajectory-preview play checks still pass.

Vision Pro actual tracking and native device build remain unverified. Previous byte-identical follower statement above refers to the first implementation commit, before this follow-up.


## Manual three-movement flow follow-up

Implemented the exact ReachMeasure route order/titles/instruction/preparation text. No automatic completion, environment checks, range/candidate calculation or hold placement.

Passed in Unity 6000.3.27f1 test copy (identical code):
- Initial recognition/preparation exclude samples; invalid input resets those gates.
- Tracking loss during measuring preserves the current task and excludes samples.
- Manual task order, task boundary segments, per-task sample metadata and summaries.
- Final completion, early interruption, setup hand lock and explicit reset.
- JSON schema 2 serialization roundtrip.
- Existing free-trajectory and HandPoseFollower regression checks.
- Non-editor UNITY_VISIONOS C# compilation and Swift frontend syntax parsing.

`[ReachFlow] VERIFIED: recognition/preparation excluded, gates reset, loss retains task, manual order, task segments, JSON, interruption, reset.`

The Unity SearchDatabase startup indexing exception noted above still appears independently of the checks; the measurement verification exits 0. Vision Pro native linkage, actual tracking/rendering and SwiftUI layout remain unverified. Desktop package/version settings are not changed by this follow-up.


## Rest/resume and per-movement tracking quality follow-up

Verified with identical code in the Unity 6000.3.27f1 test copy:
- Exact conservative gap durations: first to last invalid app observation; no extension to recovery/rest/close; isolated invalid sample duration zero.
- Independent user-rest intervals, per-task counts/times, reason accumulation and reset.
- Recognition/preparation and deliberate rest excluded from gap records.
- Pause/resume preserves movement and origin, blocks completion while paused, and splits trajectory segments.
- Schema 3 JSON includes gap/rest lists and movement summaries; roundtrip passes.
- Stop during rest closes rest and interrupts; clear removes all quality data.
- Simulated input and non-finite coordinates have distinct reasons; unknown individual-joint cause is not invented.
- Existing three-movement, free-trajectory and Follower regressions pass.
- Non-editor UNITY_VISIONOS C# compilation and Swift frontend syntax parsing pass.

`[ReachRest] VERIFIED: separate gap/rest intervals, conservative durations, prep/rest exclusion, pause/resume segments, task summaries, JSON, stop/reset.`

The combined source event does not identify which required joint failed. Gaps describe app-observed excluded intervals, not physical sensor failure instants or missing spatial positions. Device linkage/tracking/UI are still unverified. The existing Unity SearchDatabase startup indexing exception appears independently of the passing checks (exit 0).


## Observed round-trip automatic completion follow-up

Ported the actual Swift RoundTripDetector and 0.09s sampling gate. Deliberate difference: continuity loss clears the whole detector (including start/peak/began), unlike Swift which retains those three values. Session origin and prior records remain unchanged.

Passed with identical core code in Unity 6000.3.27f1 test copy:
- Swift executable comparison on the same continuous-trip input: both complete at input index 39 (0.125s interval).
- No completion from stationary input, isolated spike or a trip shorter than 3s.
- Full reset after rest, invalid tracking, raw position jump and detector time gap; no stitching partial trips.
- Automatic route advance, final automatic session completion, manual fallback while auto enabled.
- Final accepted observation remains in the completed route; schema 4 mixed auto/manual completion reasons roundtrip.
- Existing manual-flow, rest/quality, free-trajectory and Follower checks still pass.
- Non-editor UNITY_VISIONOS C# compilation and SwiftUI syntax parsing pass.

`[ReachRoundTrip] VERIFIED: Swift parity, no stationary/spike/short-trip completion, rest/loss/jump resets, manual fallback, final auto completion, reasons/JSON.`

Native Vision Pro tracking/UI/linkage remain unverified. Heuristic thresholds are prototype interaction settings, not a clinical movement/maximum-reach test. Existing unrelated Unity SearchDatabase startup exception still appears; measurement verification exits 0. No package/version changes are included.


## Observed reach bounds / typed future input (2026-10-28)

Target: Desktop `2026-C6-A09-SuperVision`, current branch `feat/#15-unity-reach-measurement`. Test runtime: matching sources copied to the existing Documents verification project; this is not a switch of development target.

- Unity 6000.3.27f1 `ReachMeasurementVerification.VerifyPlayBatch`: exit 0. Log `/tmp/reach-observed-range-unity.log` includes `[ReachObservedRange] VERIFIED` and `[ReachMeasurement] PLAY VERIFIED`.
- Checked signed X/Y/Z minima/maxima/spans, actual endpoint preservation, whole/per-movement separation and explicit missing movement rows.
- Checked noData/noUsableData/insufficientSamples/insufficientContinuity with empty axes; stationary observed zero distinguished from absence.
- Checked same movement/segment and strict time progression with <=0.4s triple windows; no sorting or bridging invalid points; preparation/rest/recognition, NaN and invalid timestamps/IDs excluded.
- Checked detached typed snapshot point/range/gap-reason/rest mutations do not change live recorder. Calculation is callable without a JSON read.
- Wrote an actual JSON file through SaveJson, decoded it and compared samples/segment/hand/reference/bounds/quality/environment notPerformed. Only that just-created test file was deleted afterwards. Checked empty summary JSON too.
- Existing recognition/preparation, manual flow, interruption, rest/quality, round-trip auto completion and HandPoseFollower checks passed in the same run. Their report assertions now target schema 5; older sections above are historical records.
- Compiled current C# runtime sources using UNITY_VISIONOS without UNITY_EDITOR/UNITY_STANDALONE defines and existing package reference assemblies: exit 0. This is a source-branch compilation check, not visionOS native linking/export.
- `xcrun swiftc -frontend -parse` on updated RehabBridgeProbeViews.swift: exit 0; no full visionOS Swift typecheck claimed.
- Existing Unity SearchDatabase startup indexing ArgumentOutOfRangeException appeared. Functional checks still completed with exit 0. Vision Pro hands, native linking, environment accuracy and actual GUI rendering remain unverified.

No scene, manifest, packages-lock, ProjectVersion, existing hand source/follower, coordinate origin, flow, tracking quality or round-trip detector changes were required. No candidates, inferred region, environment check or hold placement was added. No commit was made.
