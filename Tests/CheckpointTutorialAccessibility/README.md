# Checkpoint tutorial accessibility QA

This isolated visionOS host compiles `Native/AppUI/CheckpointTutorialView.swift`
and the three production SVG assets. It does not initialize Unity, write game
progress, or change the production project. The completion callback displays a
test marker instead of closing the QA window.

Generate the disposable project:

```sh
python3 Tests/CheckpointTutorialAccessibility/make_project.py
```

Use the printed directory as `QA_DIR`, and an **idle, dedicated** visionOS
Simulator identifier as `QA_DEVICE`. Concurrent apps in the same simulator can
cover the tutorial and invalidate input tests.

```sh
xcodebuild test -project "$QA_DIR/TutorialQA.xcodeproj" \
  -scheme TutorialQA \
  -destination "platform=visionOS Simulator,id=$QA_DEVICE" \
  -derivedDataPath "$QA_DIR/DerivedData" \
  -resultBundlePath "$QA_DIR/Results.xcresult" \
  -parallel-testing-enabled NO ONLY_ACTIVE_ARCH=YES

xcrun xcresulttool export attachments \
  --path "$QA_DIR/Results.xcresult" --output-path "$QA_DIR/attachments"

python3 Tests/CheckpointTutorialAccessibility/capture_simulator.py \
  "$QA_DEVICE" Tests/Artifacts/CheckpointTutorialAccessibility
```

Coverage:

- Swipe paging, skip-to-last, completion callback, and reward accessibility label.
- No visible previous/next buttons; bidirectional swiping, page values, and a
  60×60pt accessibility target for the adjustable indicator.
- Largest Dynamic Type size (`accessibility5`), scrolling, and reachable controls.
- System `performAccessibilityAudit()` on all three pages at normal and largest text sizes.
- Native screenshot and accessibility-tree attachments for visual review.

The QA host injects Dynamic Type and accessibility-tree availability, not actual
VoiceOver speech. Headset gaze/pinch, spoken focus order, Reduce Motion under the
device setting, and readability against different immersive environments still
require device validation. The UI audit does not certify those interactions or
the Unity checkpoint/window lifecycle.

## Verified 2026-11-17

- Xcode 27.1 / visionOS Simulator 27.0 (24M362), dedicated device.
- Five tests passed, zero failures. Both audit tests inspect all three pages.
- An initial audit found the adjustable page indicator's hit area too small.
  Its accessibility/control frame is now 60×60pt while the visible dots retain
  their original dimensions. The audit passed after this change.
- The original visual layout has been restored: no arrow buttons, an 8pt dot
  row, and 18pt from the dots to the footer. The invisible accessibility target
  extends upward into empty content space instead of reserving a 60pt row.
- Accessibility snapshots confirm default heading y=30, indicator target
  y=529–589, footer y=607–670, and a 30pt bottom inset in a 750×700pt card.
- Largest-text snapshot: content ScrollView is 690×528.5pt; footer is
  690×85.5pt and remains outside the scroll area.
- Production source SHA-256:
  `1bd2b95a11fda98a5bc094cd8621f069cfde5c327e654bc14166e84db66be210`.
- Test results and generated captures are local artifacts and are not included
  in the feature commit. Reproduce them using the commands above. The result
  bundle contains accessibility-tree attachments for layout inspection.
- PNGs from `capture_simulator.py` are full simulator compositor frames; this
  runtime's XCTest app screenshots were incorrectly cropped, so use compositor
  captures for visual comparison.
