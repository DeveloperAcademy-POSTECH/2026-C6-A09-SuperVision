# Diorama entry bridge — local prototype

User-confirmed 2026-11-09: fill the interval between Game Start and the existing tutorial start. The desk-sized rock supports the existing progress diorama. Its light pulses; a nearby hand starts one turn; either hand touching sends that same model to the existing minimap anchor. The rock shrinks to a floor point, then grows into the current tutorial rock. The endpoint, course, camera and first-hold timer rule are preserved. New design decisions require asking the user before proceeding.

## Local isolation and rollback

- Work branch: `local/diorama-entry-demo`.
- Previous source: `local/floating-island-demo`, `0a33dc2` (build 21). No remote push.
- Preserved signed device app: `.local-work/rollback-build21/DYNOtest.app`, identity `dev.supervision.floatingdemo`, build 21. Signature verified before build 22.
- Pre-existing `Assets/Settings/PC_RPAsset.asset` edit is untouched and excluded from the feature commit. Its original working-tree diff is also saved in `.local-work/rollback-build21/preexisting-changes.patch`.
- For a quick source comparison, turn off `DevelopmentCourseController.dioramaEntryEnabled` before starting a new game. This restores the old .8 s floating-demo reveal. Normal/generated courses and the transparent-cliff comparison do not enter the diorama sequence.
- For a complete return on the headset, reinstall the saved build 21 app. For source work, save unrelated edits before switching back to the prior local branch. Do not reset/clean the shared checkout.

## Implementation boundaries

`DioramaEntrySequence` owns only a visual rock proxy, entry presentation, and the existing minimap's temporary pose. It does not resize live contact geometry, alter the XR origin, or instantiate a second minimap. The proxy reuses the exact tutorial mesh and material and ends at its exact world transform. Live geometry replaces it in the same frame; the existing holds then fade in. Normal input resumes after the hand history is cleared.

### Entry guidance update — 2026-11-12

- The first jump instruction changes as soon as the tutorial bar is held with both hands: **게이지가 가득 차면 아래로 당겨 점프!** It replaces a pending earlier hint immediately, without its 0.85 s exit; the existing 0.14 s opening is retained. One-hand contact does not unlock it. Jump charge, movement and launch rules are unchanged.
- After the diorama has arrived and is touchable, wait 5 s, then fade in **디오라마를 터치하세요** over 0.6 s. These two timings are initial tuning values. The hint remains visible until touch and hides immediately on departure or cancellation. Preparation and the arrival animation do not consume the wait.
- `DioramaEntryPresentation` replaces the full-surface brightness animation with two lime silhouette bands whose opacity and width breathe every 1.5 s. Breathing starts only after one second without a nearby hand or an active spin. During approach/spin the breathing phase stops, and the current light smoothly decays rather than snapping off. Idle time restarts after the interaction ends. Touch hides the help immediately while the remaining outline eases out during flight. Model materials, map bounds, touch distances and hand-driven rotation are unchanged.
- A cosine target and a 0.18 s `SmoothDamp` response preserve brightness/velocity through interruptions. The 1 s idle delay is user-confirmed; the 1.5 s breathing cycle and smoothing speed are initial tuning values. Visual objects are still disposed immediately when the whole entry is cancelled or its space is lost.
- The two outline layers share the single baked `Resources/DioramaEntryOutline.asset` mesh. They have no colliders, shadows, scene lights or full-screen post-processing. `DioramaEntryPresentationSetup.Bake` regenerates it from the current diorama prefab and smooths coincident normals. Re-bake if the prefab geometry/transforms change; runtime FBX Read/Write is not required.
- Run `swift Tools/generate-course-entry-hints.swift <repository-absolute-path>` to regenerate the two Korean cards. Keep the existing jump texture GUID and include the new touch texture's `.meta`.

See [verification results](../Tests/TUTORIAL-ENTRY-GUIDANCE.md) for Editor checks, device builds and wearer feedback.

`MountainMapPublisher` explicitly permits the single map to be visible during the opening. Its head-facing rotation and progress label are suspended only during the intro, then returned to their existing behavior. The diagnostic amplification text is hidden during the opening and restored afterward. Forest ambience starts in the opening; music still begins at the existing rope ascent. No new audio assets were added.

Return-to-title, lost immersive space, preparation retry and controller destruction dispose of temporary assets and release the map. Missing/stale/untracked hand samples cannot trigger the model. No automatic departure timeout is added.

Build 23 tuning values (updated after the build 22 device feedback; build 23 comfort confirmation pending): desk width 1.20 m, depth .78 m, top .52 m below initial head height; model base .59 m forward, original minimap scale ×1.30. Approach within18 cm of model bounds starts a1.1 s rotation, touch within2.2 cm starts departure. Flight .85 s with a16 cm vertical arc, shrink1.15 s, growth3.6 s after .08 s at the point, hold fade .45 s. These are implementation defaults, not separately confirmed design requirements.

## Validation entry points

- `DioramaEntryChecks.Run`: invalid/stale samples, approach without touch, title cancellation during wait/flight, system interruption during growth, left/right touch with short/long reach, exact rock/minimap handoff, unchanged camera/timer, single map, legacy switch.
- `FloatingDemoChecks.Run`: the existing short/long20 m synthetic climb now touches the intro before starting its ordinary route checks.
- `DYNO_INTRO_CAPTURE=<absolute-directory>` enables Editor Metal frame capture in `DioramaEntryChecks`. The proof camera has a fixed20° downward head pose to show the tabletop; the product never moves the head. It is Editor synthetic input, not a Vision Pro recording.

## Export after merge preparation

Set `DYNO_FLOATING_DEMO=1` on the Unity export process to preserve this separate demo app identity. Without it, the shared exporter now uses the official DYNO identity and preserves Unity’s build number. This flag does not change gameplay routing. See [integration boundaries](FLOATING-DEVELOP-INTEGRATION.md).

## Floating entry update (2026-11-12)

The opening miniature has no visible pedestal. It bobs vertically by ±12 mm with a 2.8-second period during arrival and touch waiting; both values are configurable on `DioramaEntrySequence`. The separate cliff growth mesh stays hidden until growth begins after the miniature flies away. The existing touch-to-flight, cliff growth and minimap handoff remain unchanged. Rotation uses the head-facing proxy selected by the user, not eye tracking: within a configurable 12-degree cone for 0.35 seconds, a 1.1-second turn followed by a configurable 1.5-second rest. Continuous head-facing repeats the turn after each rest; looking away prevents a new turn while an already-started turn finishes. Hand proximity no longer triggers rotation; touch still starts flight. This Metal/Compositor app cannot read continuous eye gaze.

## Floating hum

The floating amplitude is 12 mm. DioramaFloatingHum plays a quiet spatial mono loop around the model during arrival and touch waiting, fading out over 0.35 seconds on departure. It follows the existing effect volume, pauses with the course, and stops on entry disposal. Gain (.14), fade duration (.35 s), and AudioSource distance range (.25–2.5 m) can be adjusted. DioramaHum.wav is an original synthetic four-second PCM loop (96 Hz plus 144/192 Hz harmonics, smooth 0.5 Hz amplitude modulation); no third-party recording is used. Actual headset balance and comfort remain unverified.

## Touch at a floating boundary (2026-11-13)

A fresh hand entering 18 cm starts one turn again, alongside the repeating head-facing trigger. Fresh contact within 2.2 cm latches departure once, prevents new turns, and waits for the nearest future crest/trough of the 2.8-second bob (at most 1.4 seconds of active presentation time). Rotation is allowed to continue but need not finish. The bob clock clamps exactly to the boundary even after a slow frame; flight captures that position, rotation and scale. Hand removal after accepted contact does not cancel the queued departure. Pause freezes the presentation through the existing preparation coroutine.

## Outline visibility with repeated head-facing turns (2026-11-13)

The silhouette shader, mesh, width and pulse were retained from 066457f. The current colour is fixed white (#FFFFFF); the previous coral selection is retained below as history. Rotation used to reset the one-second idle gate; repeated head-facing turns left insufficient time for the 1.5-second pulse to reach its peak. Only actual nearby hands now suppress the idle glow, so the existing pulse remains visible during head-only rotations. Touch/departure still fade it out. The removed dark pedestal is not restored; contrast against grass can still be lower than in the older pedestal video.

## Fixed coral outline (2026-11-13)

The selected-colour swatch in IMG_0087.PNG was sampled as RGB (227,104,85), #E36855. Runtime and shader defaults now use this fixed coral. The temporary colour picker, preset UI, local colour persistence, native bridge exports and Unity polling have been removed. Old saved tuning values are no longer read. Rotation/pulse continuity and hand/touch dimming are preserved. Screenshot sampling is a visual reference; headset colour appearance still needs confirmation.

## Fixed white outline (2026-11-15)

Changed the runtime silhouette/halo and shader default from coral #E36855 to white #FFFFFF. Pulse timing, opacity, outline widths, hand/touch dimming, floating and rotation behavior are unchanged. No colour picker was added.

## Colour-only pulse restored (2026-11-15)

Removed the later solid-core experiment. Both white layers again follow the original pulse: inner alpha 0.90 × PulseStrength and width 1.2–2.5 mm; outer alpha 0.18 × PulseStrength and width 3–5 mm. The 1.5-second pulse, one-second idle gate, smoothing, hand/departure dimming, floating and rotation are unchanged from the coral version. The exported `1115(디오라마 흰색2)` contains the superseded solid-core implementation and must be re-exported to include this restoration.

## Brighter white colour output (2026-11-15)

The runtime colour and shader default now use neutral HDR RGB (3,3,3), alpha unchanged. This raises only the outline/halo colour output to reduce the dull white appearance against the forest. It does not reinstate the solid core: both layers retain the original pulse, alpha, widths and hand/departure fades. No scene, exposure, tone mapping, bloom, rotation or floating settings were changed. The previous isolated preview is a visual reference, not a device colour guarantee; re-export and on-device confirmation are required.

## Inner white silhouette only (2026-11-15)

Removed the outer halo renderer and material completely, including their per-frame colour/width updates and disposal. Only the bright HDR-white inner silhouette remains. Its original 1.5-second pulse, 0.90 × PulseStrength opacity, 1.2–2.5 mm width, idle delay and hand/departure fade are unchanged. The regression check requires exactly one outline renderer and no outer halo. On-device appearance still requires re-export and confirmation.

## Nearby hands retain the glow (2026-11-15)

Hand proximity no longer resets the idle timer or dims the silhouette. The existing proximity argument remains compatible with entry/checkpoint callers, but pulse state depends only on waiting for touch. Constant or repeated approach/withdrawal must produce the same pulse samples as no nearby hand. The single HDR-white inner outline, 1.5-second cycle, original alpha/width animation and one-second initial delay remain unchanged. An accepted touch still ends waiting and fades the glow for departure. This does not change contact distance, rotation or departure timing.
