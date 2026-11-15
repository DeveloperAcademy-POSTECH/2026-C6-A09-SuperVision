# Wrist pause HUD

The controller creates `WristPauseHUD` automatically. It observes the existing XR
Hands subsystem and renders a world-space capsule. The old native timer is retired;
the existing pause menu remains. Native cues open only for countdown/start/end.
The capsule approximates glass with transparency and
an edge highlight; it is not SwiftUI system glass or a separate window.

The compact capsule measures 7.672 × 2.8 cm (137 × 50 layout units).
Width reserves 18-unit end margins, a 16-unit icon slot, two 10-unit gaps,
a 1-unit divider and 64 units for the maximum timer `00:00`; shorter times
remain centered in that slot without resizing the capsule.
Its center is 4 cm toward the forearm, 6.5 cm toward the thumb side, and
1.5 cm off the palm side of the wrist. Position uses anatomical axes rather than
the display's tilt-clamped orientation or fixed screen-side offsets.
On device the display frame is read from the final visible glove bones, after
amplification and authored-rig retargeting. The HUD updates in LateUpdate after the
glove presenter. Raw hand joints still decide whether the palm-facing gesture is
valid; rendered coordinates never feed measurement/grip data. A hidden glove
does not fall back to a capsule at the unamplified wrist. Explicit HUD preview
continues to use its independent synthetic wrist fixture.
The neutral backing stays at 82% opacity, with a separate
30% remaining-time tint. It does not blur the background.
Digit advance is 14 layout units (previously 20); the colon uses 8. The remaining
color boundary feathers over up to 13% of the capsule width, with exact clear/full
endpoints. Confirm apparent thickness against the system hand menu on device;
the 2.8 cm thickness is a tuning value, not a measured system UI dimension.

The palm normal is `Cross(index - little, middle - wrist)` multiplied by
+1 for left, −1 for right in Unity coordinates. Palm-facing activation is now
intentional; replay and checks use palm anatomy (index above little when fingers
point inward). Both acquisition and retention reject the back-facing pose.
The 0.35-second pose/tracking-loss grace period still applies before hiding.

Numbers and pause bars use opaque white ink in their interiors, with alpha only
for antialiased edges. Both use HDR brightness 4 to compensate for the forest's
neutral tonemapping. This is a local foreground correction, not a bypass of
postprocessing: vignette and display tone mapping can still affect final white.
Check white appearance on device; the background retains its independent opacity.

On visionOS, UIKit draws the medium-weight monospaced system digits 0–9 and colon
into a 1024×128 atlas once per process. Unity loads it once per HUD instance,
generates mipmaps, then changes UVs only when the displayed second changes. Native
generation is asynchronous on the main thread. Editor and initial loading use a
high-resolution legacy-font fallback. Atlas pixels consume 512 KiB, about 683 KiB
including mipmaps; PNG/driver overhead is additional. This is not a measured
frame-time guarantee and must be profiled on device. Native font rendering does
not provide VoiceOver semantics for the Unity surface.

## Build

Rebuild the Unity visionOS export, then build/run `DYNO Development` in Xcode.
Swift-only synchronization cannot add the C# component or shader to an existing
IL2CPP export. No project settings or scene edits are required.

## Latest develop cleanup verification — 2026-11-15

Branch `feat/#203-wrist-pause-hud`, based on `c6bd020` (fetched `origin/develop`;
zero commits ahead/behind at verification). No commits, pushes or generated
Xcode export changes were made in this cleanup.

- Removed the postprocessor whitespace-only diff.
- Replaced the retired SwiftUI timer's hidden controls/animations/timer subscriptions
  with a 1×1 clear, noninteractive scene that dismisses its legacy window ID.
- Removed the recovery policy's unused environment-readiness parameter and
  UnityFramework import. Updated callers and regression checks for the retired timer.
- Updated `Artifacts/wrist-hud-states.svg` to the current 137:50 capsule proportions,
  brand tint, feathered progress and contact guidance description; rendered and
  visually inspected all three states. This is a diagram, not a device screenshot.

Passed on this baseline:

- Unity Editor HUD posture/rendered-glove/direct-touch/proximity/shader checks: 269 assertions.
- Player C# compilation using Unity's visionOS development response file (two
  existing unused-field warnings in ReachSpatialProgress).
- Native recovery policy checks: 186 assertions.
- `check_pause_window_readiness.py`: retired timer suppression, cue open/close,
  duplicate prevention, restart, pause, results and title behavior.
- `check_pause_policy_modules.py`: standalone policy typecheck for macOS,
  visionOS device and simulator SDKs.
- `check_session_recovery_export.py`: actual postprocessor source transformations.
- `Tests/GameResultsPreview/build_preview.py`: actual GameplayViews and result UI
  compiled into an isolated simulator app with Unity-service stubs.
- `git diff --check`.

Not covered: a fresh complete Unity IL2CPP/Xcode app build, device installation,
or final physical-hand touch/proximity checks. The isolated preview build does
not establish full app linking or real-device behavior.

## Simulator design/input fixture

In Xcode: Product > Scheme > Edit Scheme > Run > Arguments > Arguments Passed On
Launch, add `--wrist-hud-preview`. Use Debug and a visionOS Simulator destination.
Enter the forest using the normal development launcher. The fixture is visible
even before the diorama touch, so physical hands are unnecessary.

The replay runs after the forest is ready, even during diorama touch waiting:
0–5 seconds left palm toward viewer, 5–7 seconds left back toward viewer, 7–8 seconds lost
tracking, 8–13 seconds right watch pose, 13–16 seconds lost tracking, then repeats.
A cyan dot marks the moving synthetic wrist. The same four-joint geometry and
WatchPose gate used by real hand samples decide visibility and position; there is
no forced-visible shortcut. Console LEFT/RIGHT stage messages identify the hand;
the capsule uses the production numeric layout without a TEST label.
The synthetic joints also roll ±25 degrees and tilt ±20 degrees. The capsule
follows the hand's reading axis and palm normal with smoothed rotation; its
obliqueness to the viewer is limited to 50 degrees for readability. During the
tracking-loss grace period both position and rotation freeze.

Click a visible capsule with the simulator spatial interaction tool. This calls
the real controller pause command (4), opens the actual SwiftUI pause menu, and
hides the capsule. Choose 이어하기 in that menu to resume. Time is the actual game
time, so it stays at 5:00 while the game waits for diorama contact. Synthetic poses
are confined to the HUD and do not grab holds, complete the intro, or modify
measurement data. Remove the argument for normal testing. Release builds and
physical devices ignore it.

For automatic selection/menu smoke checks, replace the argument with
`--wrist-hud-autotest`. Once for each hand it tests a missing ray and a ray aimed
at the capsule, invokes the real pause command, checks the resulting Paused state,
and resumes after two seconds. Look for `[WristHUD Replay]` in the Xcode console.
This verifies controller wiring with synthetic selection, not OS pinch recognition.
Check visually that the native menu actually appears; the state assertion alone
cannot verify compositor/window rendering.
In Unity Editor Play mode, `WristPauseHUD.previewInEditor` enables the same fixture;
click the capsule in the Game view.

## Physical-device acceptance checks

1. Start climbing. Both hands lowered: no wrist capsule, empty central panel, or old timer.
2. Right hand palm faces the viewer, fingers roughly left: capsule appears beside
   the wrist after about 0.15 s. Repeat with left hand, fingers roughly right.
3. Back facing the viewer, or hands reaching up: capsule should stay hidden.
4. Look at the capsule and pinch once with either hand, including the displaying
   hand: the existing pause menu opens through controller command 4. There is no
   hold-to-confirm requirement. Looking elsewhere while pinching must not pause.
   Alternatively, approach the front of the capsule with any fingertip of the
   opposite rendered glove and touch it: the same pause command/menu opens without
   pinch or dwell. This uses final glove bones, including affected-hand amplification.
   The fingertip must approach from at least 18 mm in front and cross a 6 mm contact
   plane; a 4 mm lateral allowance follows the rounded capsule outline. It tests
   the swept segment so fast contacts between frames count. Initial overlap,
   back-side approaches, hidden gloves, stale samples (>100 ms), tracking jumps
   (>15 cm/sample), and the capsule moving over a stationary finger do not activate.
   The displaying hand cannot directly press its own capsule. All touch state
   resets on hide, hand switch and pose-loss grace. Existing one-hand gaze/pinch
   remains available; direct touch does not become a requirement.
   Opposite-glove fingertips within 6 cm of the front softly brighten the capsule
   surface and rim (strongest near the 6 mm contact plane). A 12 mm lateral fade
   follows the rounded contact outline. The nearest finger controls intensity;
   rear-side fingers do not highlight. Intensity eases in/out at 14/s and resets
   on hide, hand switch or pose loss. This is proximity guidance, not gaze hover,
   and changes neither the timer fill nor the press acceptance rules.
5. Resume: the timer reflects the same game remaining time. At 100%, tint covers
   the whole capsule including its rounded ends; at half, only the leading half
   is colored; at zero, only the neutral surface remains.
6. Lower the hand or obscure tracking: capsule disappears after a 0.35 s grace
   period. System interruption, title, results, and pause hide it immediately.
7. Check glove overlap, text contrast in bright forest scenes, and pose comfort
   on both hands. Pose dot thresholds and placement are engineering starting
   values and require device testing, especially the anatomical palm normal.

The spatial pointer start ray performs selection at pinch onset; head direction
is used only for pose gating and presentation. Simulator testing cannot establish
hand tracking quality, gesture conflicts, or physical comfort.

## Gaze hover capability

No gaze-hover effect is currently installed. The installed Unity visionOS Metal
provider supplies a spatial pointer ray at gesture onset, not a pre-pinch gaze
stream, and exposes no tracking-area render integration. visionOS 26 supports
system-rendered hover via Compositor Services tracking areas and an ID texture:
https://developer.apple.com/documentation/compositorservices/rendering_hover_effects_in_metal_immersive_apps
Adding that renderer integration is required for true gaze hover on this Unity
capsule. A head-forward ray or cached pinch ray must not impersonate gaze hover.

### Capability audit — 2026-11-15

Checked Unity 6000.3.27f1, visionOS XR Plugin 3.3.1, URP 17.3.0 and Xcode XROS27.0
SDK. A standalone Swift typecheck targeting arm64-apple-xros26.0 passed for
`trackingAreasFormat`, `trackingAreasUsage`, `Drawable.addTrackingArea`,
`TrackingArea.addHoverEffect(.automatic)`, `renderValue` and `trackingAreasTextures`.
This establishes SDK availability only, not an in-game/device hover test.

The installed package's UnityCompositorServicesConfiguration.swift configures
color/depth/layout/foveation but no tracking-area texture. UnityCompositorSpace.swift
hands LayerRenderer to the native Unity renderer; it does not own the per-frame
Drawable. The shipped libUnityVisionOS.a symbol table imports drawable color/depth
and frame-query/presentation APIs, but contains no hover/tracking-area imports.
Its global symbols expose Get/SetLayerRenderer, not a supported current-Drawable
callback. The editor's IUnityGraphicsMetalV2 interface exposes command buffers,
encoders and render-pass descriptors, not the Compositor Services Drawable or its
tracking-area texture. Merely enabling trackingAreasFormat or adding a shader
therefore does not complete the required per-frame ID registration and rendering.

Unity staff also identified Metal hover as an unimplemented new feature in their
2026-02-03 response (historical context; installed 3.3.1 was inspected separately):
https://discussions.unity.com/t/visionos-release-notes-1-3-13-and-2-4-3/1688296/26

Conclusion: no supported drop-in integration was found for this installed Metal
renderer. A custom renderer/provider path would need its own feasibility prototype;
this audit does not prove all custom integrations impossible. No rendering mode,
package version or production scene was changed. System gaze hover remains absent.
