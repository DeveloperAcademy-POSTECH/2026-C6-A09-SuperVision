# Game results QA

Uses the product `GameplayViews.swift`, `GameResultsView.swift`, `GameResultSummary.swift`
and `DevelopmentTitleReturn.swift`. Only the Unity framework import is omitted in the
isolated build. App.swift supplies explicit simulated end-of-game counters; it does
not implement a separate result UI. Unity audio/recovery services are stubbed, so
this target checks layout rather than Unity command acknowledgments.

Run `python3 Tests/GameResultsPreview/build_preview.py`, then install/launch the
printed .app with Xcode's visionOS Simulator. The QA bundle includes the existing
repository measurement fixture for the initial point layer; launch with `--empty`
to check the missing-data layout. No gameplay points are synthesized. Requires the installed visionOS SDK.

Scoring policy v2: used holds × 10 + successful completion 50 + full remaining seconds × 1.
Remaining time is clamped to the game’s 0–180 second timer; fractional seconds are discarded. Existing retry/title commands and recovery are retained.
The selected measured arm's observed workspace points form the initial layer.
Gameplay does not yet provide an unamplified hand recording; that layer is empty
in production. No synthesized cloud or modeled healthy-hand volume is substituted.
No game history storage or comparison is added by this UI change.

Device follow-up: window resize on pause/results, eye/pinch button interaction,
retry and acknowledged title transition, rendering with a real selected workspace.
