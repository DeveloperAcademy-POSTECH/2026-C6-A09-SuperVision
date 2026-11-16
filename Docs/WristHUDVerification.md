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
Its center is 4 cm toward the forearm, 6.5 cm toward the little-finger side, and
1.5 cm off the back side of the wrist. Position uses anatomical axes rather than
the display's tilt-clamped orientation or fixed screen-side offsets.
On device the display frame is read from the final visible glove bones, after
amplification and authored-rig retargeting. The HUD updates in LateUpdate after the
glove presenter. Raw hand joints still decide whether the back-facing gesture is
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
+1 for left, −1 for right in Unity coordinates. Activation uses its opposite:
back of hand toward viewer, fingers inward (left toward 3 o'clock, right toward
9 o'clock). Replay/check fixtures put the index below the little finger in this
pose. Both acquisition and retention reject the palm-facing pose. Acquisition
requires both the back normal and inward finger direction within 35 degrees of
their targets (dot > cos 35°); retention allows 45 degrees (dot > cos 45°).
The previous 63/66-degree thresholds still overlapped climbing poses on device,
so both were narrowed. The head-to-wrist cone and distance limits are unchanged.
A 0.35-second pose-loss grace keeps the frozen capsule interactive for both pinch
and opposite-glove touch while tracked joints and the visible glove remain valid.
Actual missing tracking/hidden gloves hide it, rather than leave a visible dead
button. Samples older than 150 ms also hide it.
Every entry into Paused blocks both hands from reopening the HUD until each hand
independently supplies a tracked sample outside the retained call pose. A patient
can rearm either hand alone; there is no requirement to move both hands. Leaving
the pose while the pause menu is open counts. Tracking loss does not count as a
release. After release the original 0.15-second acquisition still applies. New
game visits clear this gate. The regular pose-loss grace remains 0.35 seconds.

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

## Input refinement — 2026-11-16

Both hands now use the back-facing pose, little-finger-side anchor and 8 mm pinch
padding. Direct touch uses a swept contact volume instead of a single front plane.
Pose grace preserves both input paths; actual tracking loss hides the capsule.
Acquisition/retention are narrowed to 35/45 degrees for both anatomical axes, and
each hand must leave the call pose once after a pause before it can call the HUD again.
Regression checks cover both angle thresholds, retained pause poses, tracking-loss
rejection, independent left/right rearming, and repeated pause cycles.

Validation: Unity Editor posture, rendered-glove, contact, pinch, proximity and
shader checks passed (354 assertions); player C# compilation passed with two
pre-existing unused-field warnings in ReachSpatialProgress. Full Unity export,
Xcode/device build and physical gesture conflict testing are not included.
System Home/Control Center gesture interception still needs device verification;
a wider app hit area cannot override system input handling.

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
0–5 seconds left back toward viewer, 5–7 seconds left palm toward viewer, 7–8 seconds lost
tracking, 8–13 seconds right watch pose, 13–16 seconds lost tracking, then repeats.
A cyan dot marks the moving synthetic wrist. The same four-joint geometry and
WatchPose gate used by real hand samples decide visibility and position; there is
no forced-visible shortcut. Console LEFT/RIGHT stage messages identify the hand;
the capsule uses the production numeric layout without a TEST label.
The synthetic joints also roll ±25 degrees and tilt ±20 degrees. The capsule
follows the hand's reading axis and back normal with smoothed rotation; its
obliqueness to the viewer is limited to 50 degrees for readability. During the
pose-loss grace period both position and rotation freeze; physical tracking loss hides it.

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
2. Right hand back faces the viewer, fingers roughly left: capsule appears beside
   the little-finger side of the wrist after about 0.15 s. Repeat with left hand, fingers roughly right.
3. Palm facing the viewer, or hands reaching up: capsule should stay hidden.
4. Look at the capsule and pinch once with either hand, including the displaying
   hand: the existing pause menu opens through controller command 4. There is no
   hold-to-confirm requirement. The invisible pinch hit area extends 8 mm beyond
   the capsule outline; looking outside that area while pinching must not pause.
   Alternatively, approach the front of the capsule with any fingertip of the
   opposite rendered glove and touch it: the same pause command/menu opens without
   pinch or dwell. This uses final glove bones, including affected-hand amplification.
   Contact uses a rounded volume with 8 mm lateral allowance and 20 mm depth,
   centered 2 mm in front of the face (front 12 mm, rear 8 mm at the middle).
   Front and side entries count without an 18 mm run-up. Swept segments catch fast
   contacts, including lateral movement across the whole capsule between frames.
   Initial overlap, rear approaches, hidden gloves, stale samples (>100 ms),
   tracking jumps (>15 cm/sample), and a stationary fingertip swept over by the
   capsule do not activate. Release at least 3 mm outside the contact volume
   before pressing again; contact jitter must not repeat.
   The displaying hand cannot directly press its own capsule. State resets on
   hide and hand switch; small pose changes keep the frozen capsule interactive
   during the 0.35 s grace. One-hand gaze/pinch remains available.
   Opposite-glove fingertips within 6 cm of the front softly brighten the capsule
   surface and rim, strongest near the front of the contact volume. A 12 mm lateral
   fade follows the rounded contact outline. Guidance continues through the volume,
   but fingers beyond its rear boundary do not highlight. Intensity eases at 14/s.
   This is proximity guidance, not gaze hover; it does not change the timer fill.
5. Pause and resume while keeping the call pose: the capsule must not reopen.
   Move one tracked hand outside the call pose and bring it back: only that hand
   needs to move, and the capsule appears after the normal 0.15 s acquisition.
   Repeat for each hand; also verify that lowering the hand while the pause menu
   is open counts, whereas briefly losing tracking alone does not.
   The timer reflects the same game remaining time. At 100%, tint covers
   the whole capsule including its rounded ends; at half, only the leading half
   is colored; at zero, only the neutral surface remains.
6. Turn the wrist slightly while selecting: the capsule freezes and remains
   interactive for up to 0.35 s if tracking is valid. Lowering the hand beyond
   that grace hides it. Obscured tracking, hidden gloves, system interruption,
   title, results, and pause hide it without a pose grace.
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
