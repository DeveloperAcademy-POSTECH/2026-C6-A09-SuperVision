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

The title waits for startup authorization and the saved-measurement lookup. With
no valid measurement it enters measurement directly, without flashing the main
menu. A permission denial keeps the permission screen visible. A storage read
error shows Retry and is never treated as an empty store.

With saved data, “게임하기” reuses the most recent committed, non-synthetic,
completed measurement with a usable game boundary, including the bilateral continuous
measurement flow. It is revalidated before
every launch. “측정하기 (MM.dd 측정 사용중)” shows that same record's date and starts
a fresh measurement. A new valid completed result takes over automatically;
interrupted, insufficient, or synthetic results leave the previous valid one in
use. Data is refreshed on entry and app activation. The production title no
longer offers a history picker or record deletion; existing stored files remain.
The legacy picker is retained for isolated component previews.

The title uses 500 × 64 pt buttons, 20 pt gaps, 64 pt help/settings circles,
and a larger diorama with its original orientation and gentle 5-second floating cycle. Title buttons use `.bordered` with capsule/circle
shapes and `glassBackgroundEffect`, without a custom black tint. The icon–text
gap is 12 pt; the 64 pt height is applied outside the system button style.
Titles use `.title` (Title 1), buttons `.title3`.
The help button reuses the existing checkpoint tutorial artwork/pages, with a
Close action that does not mark an in-game checkpoint as completed. The gear
opens the existing music/effects settings panel.

After a permission denial, the launcher replaces all menu panels with a centered
permission explanation, the unchanged title diorama, and a single “설정으로 이동”
button. Returning from system Settings refreshes authorization and restores the
menu (or initial measurement) when access is granted. The diorama keeps the main menu's size, orientation,
materials, and floating animation.
The explanation uses Title 1 and the button uses Title 3. The explanation,
diorama, and button have 40pt layout gaps. No bottom content padding is added
between the button and the system window bar.

## Verification

```sh
python3 Tests/check_reach_workspace.py
python3 Tests/check_reach_check_flow.py
python3 Tests/check_app_store_mode.py
python3 Tests/check_app_store_configuration.py --export '/path/to/Unity export'
python3 Tests/AppStoreTitlePreview/build_preview.py --diorama '/path/to/Unity export/SuperVision/Resources/TitleDiorama.json'
python3 Tests/AppStoreTitlePreview/capture_preview.py --app '/path/printed/by/build/AppStoreTitlePreview.app' --device '<simulator UUID>'
python3 Tests/AppStoreTitlePreview/check_flow.py --app '/path/printed/by/build/AppStoreTitlePreview.app' --device '<simulator UUID>'
```

The workspace check covers storage integrity and legacy data compatibility.
The continuous-flow check completes a real bilateral coordinator attempt and covers empty, insufficient, valid, synthetic and checkpoint
records, latest-valid ordering after relaunch, repeated reuse, interrupted remeasurement,
valid loading, targeted deletion, deletion outside the root, and stale selection after deletion. The mode check compiles the real SwiftCore bridge with
and without the flag. The configuration check uses Unity's actual PBXProject
library on an in-memory copy and checks idempotence, flags, excluded folders,
scheme generation, and preservation of Release settings.

The preview compiles the actual ProductionTitleView, picker, diorama, and tutorial
with isolated service stubs. Its bundle ID is `com.supervision.AppStoreTitlePreviewQA`.
Arguments: `--empty` verifies direct entry into a clearly labeled QA measurement
placeholder; no arguments show the menu with the latest valid date;
`--picker` for unselected records; `--picker --selected` for the selected state;
`--tutorial` for help. Add `--delete-menu` or `--delete-confirm` to
`--picker --selected` to capture the actual management popover or shared
confirmation alert. Auto-presentation exists only in this isolated QA target.
Preview deletion callbacks do not delete data. Preview rows are QA fixtures in Tests only; they do not
enter the product bundle or measurement store.

Use `--permission-denied` for the permission-only screen, optionally with
`--large-type` to check text wrapping. The audit capture case
`16-title-permission-denied` renders this state using the production view.

Actual visionOS Simulator captures are in `Tests/Artifacts/AppStoreTitlePreview`.
These verify layout, not physical hand tracking or end-to-end Unity gameplay.
A signed device build/archive and real tracking still need device verification.

`check_flow.py` checks the actual production title with isolated services: empty
and slow stores, permission denial with/without data, read failure, latest-result
play/repeat play, explicit remeasurement, and a record invalidated at launch.
Only the QA source copy injects action triggers and menu-appearance observations.
`--play`, `--repeat-play`, `--remeasure`, `--slow-store`, `--store-error`, and
`--invalid-at-launch` are preview-only flags. Real measurement and Unity gameplay
are not run by this target.

The permission and latest-measurement flow uses the same `DynoLanguage` selection
as the title settings. Capture either language with `capture_preview.py --audit
--case 14-title-compact --case 16-title-permission-denied --language ko` (or `en`).
Direct QA launches accept `--korean` and `--english`; these only change the QA
bundle's preferences. With neither flag, the preview uses the system default.
