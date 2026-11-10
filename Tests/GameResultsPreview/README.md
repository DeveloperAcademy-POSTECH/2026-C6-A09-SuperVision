# Game results QA

Uses the product `GameplayViews.swift`, `GameResultsView.swift`, `GameResultSummary.swift`
and `DevelopmentTitleReturn.swift`. Only the Unity framework import is omitted in the
isolated build. App.swift supplies explicit simulated end-of-game counters; it does
not implement a separate result UI. Unity audio/recovery services are stubbed, so
this target checks layout rather than Unity command acknowledgments.

Run `python3 Tests/GameResultsPreview/build_preview.py`, then install/launch the
printed .app with Xcode's visionOS Simulator. The QA bundle includes the existing
repository measurement fixture for the initial point layer; launch with `--empty`
to check the missing-data layout. An explicit `--gameplay-fixture` argument adds a mock second layer to inspect overlapping colors; it never enters product capture. Requires the installed visionOS SDK.

Scoring policy v2: used holds × 10 + successful completion 50 + full remaining seconds × 1.
Remaining time is clamped to the selected course duration (180 seconds for the existing course, 300 seconds for the floating course); fractional seconds are discarded. Existing retry/title commands and recovery are retained.
The selected measured arm's observed workspace points form the initial layer.
Gameplay uses the existing Unity sensor packets, selected affected hand only, at up to
10 Hz. Only Playing-phase, fresh, valid observations are included. Tracking loss,
pause, or wrist/palm source changes split segments; retry starts an independent record.
Coordinates are aligned to a frozen horizontal head frame at the first valid gameplay
observation, matching the game's head-relative convention. This assumes the same seated
posture and is approximate alignment, not verified persistent world registration.
No amplification, ball, glove, course movement, or modeled healthy-side data is recorded.
The result is retained in memory for the current result view only; workspace files are
unchanged. The results-only QA target stubs capture and explicitly labels its fixtures.
No game history storage or comparison is added by this UI change.

Device follow-up: window resize on pause/results, eye/pinch button interaction,
retry and acknowledged title transition, rendering with a real selected workspace.

Run `swiftc -module-cache-path /private/tmp/game-results-host-cache Native/AppUI/GameMovementRecord.swift Tests/GameResultsPreview/MovementChecks.swift -o /private/tmp/game-movement-checks && /private/tmp/game-movement-checks` for coordinate and observation checks.

The result chart is an orbitable orthographic 3D scatter projection inside the SwiftUI
window, with a floor grid, rear coordinate frame, and direction labels. Both layers
share metre scale and bounds. Purple hollow diamonds = initial measurement, cyan filled circles = gameplay.
Occupied 2cm cells retain a real observation as their representative dot; repeated
visits increase its size. No trajectory lines, interpolation, hull, or volume fill is
added. Drag changes yaw/pitch; the slider changes yaw. Grid edges are display axes,
not measured reachable-space boundaries. `--gameplay-fixture` uses explicit synthetic
3D loops to inspect this layout; these are never included in product capture.

Plot checks: compile GameResultSummary.swift + GameMovementPlotGeometry.swift +
Tests/GameResultsPreview/PlotGeometryChecks.swift with swiftc, then run the binary.
