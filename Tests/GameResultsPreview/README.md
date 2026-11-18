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
Gameplay uses the existing Unity sensor packets, the game-designated hand only, at up to
10 Hz. Capture starts for game-only launches too; no initial measurement is required. Only Playing-phase, fresh, valid observations are included. Tracking loss,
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

Run `swiftc -module-cache-path /private/tmp/game-results-host-cache Native/AppUI/GameResultSummary.swift Native/AppUI/GameMovementRecord.swift Tests/GameResultsPreview/MovementChecks.swift -o /private/tmp/game-movement-checks && /private/tmp/game-movement-checks` for coordinate and observation checks.

The result chart uses actual RealityKit stereo meshes inside the existing result
window, with a floor grid, rear coordinate frame, and direction labels. Both layers
share metre scale and bounds. Purple wire diamonds = initial measurement, shaded cyan spheres = gameplay.
Occupied 2cm cells retain a real observation as their representative dot; repeated
visits increase its size. No trajectory lines, interpolation, hull, or volume fill is
added. Drag changes yaw/pitch; the slider changes yaw. The scene rebuilds only when
point data changes, reusing merged meshes during rotation. Baked sphere shading and
unlit materials keep the chart readable independently of Unity's environment lights.
The entire scene sits in front of the glass card and keeps uniform XYZ scale.
Grid edges are display axes,
not measured reachable-space boundaries. `--gameplay-fixture` uses explicit synthetic
3D loops to inspect this layout; these are never included in product capture.

Plot checks: compile GameResultSummary.swift + GameMovementPlotGeometry.swift +
Tests/GameResultsPreview/PlotGeometryChecks.swift with swiftc, then run the binary.
The main check script also runs `SpatialMeshChecks.swift` against the product mesh
builder, including actual depth, face winding, materials, and valid indices.
For a dense XYZ cloud launch with `--gameplay-cloud` (explicit QA data only), plus
`--game-only` for no measurement layer. `--check-spatial-scene` exercises actual
RealityKit mesh creation, rotation without rebuilding, uniform scale and placement;
its success marker is `Documents/spatial-scene-checks.txt` in the QA app container.

## Game-only results (#265)

Run `python3 Tests/check_game_movement.py` for actual capture/transport/hand-adapter
checks as well as coordinate, pause/retry, score and plot checks. The harness exposes
the recorder polling method only in a temporary QA copy; it uses no second capture
implementation. Host checks may need permission to run Swift Observation macros.

Unity publishes `RC_DevelopmentPublishMovementHand(int)` (0 left, 1 right) into
`DYNO.Development.movementHand` before its phase snapshot. A selected personal
measurement takes precedence; direct floating courses use `ReachPlan.Hand`, and
legacy direct launches without an assigned arm default to right. This is recording
metadata only: the input, amplification and scoring behavior are unchanged.

Measured records remain schema 1 with their measurement IDs. Game-only records use
schema 2, omit both measurement IDs, and declare `game-start-horizontal-head`
coordinates. They never insert the built-in course profile's points as the player's
initial measurement. Results are still session-memory-only.

For UI QA, launch the preview with `--gameplay-fixture --game-only`: only gameplay
dots and the designated-hand legend appear. `--empty --game-only` checks the honest
no-tracking-data state. These fixtures do not enter product capture. The Results
window observes final capture publication, so points arriving after phase 8 refresh
the view. Retry clears the prior session; explicit Title stops polling, while a
brief Title phase during retry is tolerated.
