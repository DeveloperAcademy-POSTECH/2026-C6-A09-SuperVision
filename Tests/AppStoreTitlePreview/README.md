# App Store title flow

The canonical SwiftUI title keeps the existing Release demo and adds a separate
AppStore configuration. Unity export / **Tools → SuperVision → Apply SwiftUI to
Existing visionOS Export…** generates the **DYNO App Store** scheme. Both Run and
Archive use `AppStore`, cloned from Release for every Xcode target.

| Configuration | Behavior |
| --- | --- |
| Debug | Existing development launcher (`DYNO_DEVELOPMENT_LAUNCHER`) |
| Release / Experiment | Existing height-profile demonstration |
| AppStore | `DYNO_APP_STORE`; new measurement or valid saved measurement only |

The AppStore flag is set on **Unity-VisionOS and UnityFramework**. This disables
bundled-profile reads and direct launches without a selected measurement.
`DebugGameFixtures` and `ReleaseGameProfiles` are excluded from AppStore resources.
Use the generated scheme rather than defining the flag on only one target.

New Game enters the existing measurement flow. Load starts disabled until the
private `ReachMeasurements/v1` store contains a committed, non-synthetic,
completed affected-side result with a usable boundary. History is refreshed on
entry and app activation and revalidated immediately before launch. It is sorted
newest first. The recent-use badge follows the last successfully started measured
game, including starts from newly measured results.

The picker matches the supplied reference proportions: 750 × 660 pt, 30 pt
panel insets, 80 pt single-line rows with 24 pt content padding and 12 pt corners,
and a 64 pt capsule action. Rows and the bottom action both use `.bordered`.
The row label overlays the system button with hit testing disabled, preserving
exact content insets without adding the system style’s implicit label padding.
Selection and badge text are sRGB #B8FF00; the badge background is opaque
sRGB #2F3030 with 10 pt horizontal / 6 pt vertical padding and an 8 pt radius.
The title uses 500 × 64 pt buttons, 20 pt gaps, 64 pt help/settings circles,
and a larger diorama with its original orientation and gentle 5-second floating cycle. Title buttons use `.bordered` with capsule/circle
shapes and `glassBackgroundEffect`, without a custom black tint. The icon–text
gap is 12 pt; the 64 pt height is applied outside the system button style.
Titles use `.title` (Title 1), buttons `.title3`.
Time and hand remain available to VoiceOver without adding a visual subtitle. The ellipsis menu
opens a system popover containing the selected-record deletion action, followed
by a system confirmation alert before deleting the attempt and its revisions.
Deleting the last eligible record disables Load again. No migration or deletion
of existing user data happens during export or initial launch.

The help button reuses the existing checkpoint tutorial artwork/pages, with a
Close action that does not mark an in-game checkpoint as completed. The gear
opens the existing music/effects settings panel.

## Verification

```sh
python3 Tests/check_reach_workspace.py
python3 Tests/check_app_store_mode.py
python3 Tests/check_app_store_configuration.py --export '/path/to/Unity export'
python3 Tests/AppStoreTitlePreview/build_preview.py --diorama '/path/to/Unity export/SuperVision/Resources/TitleDiorama.json'
python3 Tests/AppStoreTitlePreview/capture_preview.py --app '/path/printed/by/build/AppStoreTitlePreview.app' --device '<simulator UUID>'
```

The first check covers empty, insufficient, valid, synthetic and checkpoint
records, valid loading, targeted deletion, deletion outside the root, and stale
selection after deletion. The mode check compiles the real SwiftCore bridge with
and without the flag. The configuration check uses Unity's actual PBXProject
library on an in-memory copy and checks idempotence, flags, excluded folders,
scheme generation, and preservation of Release settings.

The preview compiles the actual ProductionTitleView, picker, diorama, and tutorial
with isolated service stubs. Its bundle ID is `com.supervision.AppStoreTitlePreviewQA`.
Arguments: `--empty` for initial disabled Load; no arguments for enabled Load;
`--picker` for unselected records; `--picker --selected` for the selected state;
`--tutorial` for help. Add `--delete-menu` or `--delete-confirm` to
`--picker --selected` to capture the actual management popover or shared
confirmation alert. Auto-presentation exists only in this isolated QA target.
Preview deletion callbacks do not delete data. Preview rows are QA fixtures in Tests only; they do not
enter the product bundle or measurement store.

Actual visionOS Simulator captures are in `Tests/Artifacts/AppStoreTitlePreview`.
These verify layout, not physical hand tracking or end-to-end Unity gameplay.
A signed device build/archive and real tracking still need device verification.
