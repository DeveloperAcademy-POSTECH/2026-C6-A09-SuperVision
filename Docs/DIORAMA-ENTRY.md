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

`DioramaEntrySequence` owns only a visual rock proxy, temporary material clones, and the existing minimap's temporary pose. It does not resize live contact geometry, alter the XR origin, or instantiate a second minimap. The proxy reuses the exact tutorial mesh and material and ends at its exact world transform. Live geometry replaces it in the same frame; the existing holds then fade in. Normal input resumes after the hand history is cleared.

`MountainMapPublisher` explicitly permits the single map to be visible during the opening. Its head-facing rotation and progress label are suspended only during the intro, then returned to their existing behavior. The diagnostic amplification text is hidden during the opening and restored afterward. Forest ambience starts in the opening; music still begins at the existing rope ascent. No new audio assets were added.

Return-to-title, lost immersive space, preparation retry and controller destruction dispose of temporary assets and release the map. Missing/stale/untracked hand samples cannot trigger the model. No automatic departure timeout is added.

Build 23 tuning values (updated after the build 22 device feedback; build 23 comfort confirmation pending): desk width 1.20 m, depth .78 m, top .52 m below initial head height; model base .59 m forward, original minimap scale ×1.30. Approach within18 cm of model bounds starts a1.1 s rotation, touch within2.2 cm starts departure. Flight .85 s with a16 cm vertical arc, shrink1.15 s, growth3.6 s after .08 s at the point, hold fade .45 s. These are implementation defaults, not separately confirmed design requirements.

## Validation entry points

- `DioramaEntryChecks.Run`: invalid/stale samples, approach without touch, title cancellation during wait/flight, system interruption during growth, left/right touch with short/long reach, exact rock/minimap handoff, unchanged camera/timer, single map, legacy switch.
- `FloatingDemoChecks.Run`: the existing short/long20 m synthetic climb now touches the intro before starting its ordinary route checks.
- `DYNO_INTRO_CAPTURE=<absolute-directory>` enables Editor Metal frame capture in `DioramaEntryChecks`. The proof camera has a fixed20° downward head pose to show the tabletop; the product never moves the head. It is Editor synthetic input, not a Vision Pro recording.

## Export after merge preparation

Set `DYNO_FLOATING_DEMO=1` on the Unity export process to preserve this separate demo app identity. Without it, the shared exporter now uses the official DYNO identity and preserves Unity’s build number. This flag does not change gameplay routing. See [integration boundaries](FLOATING-DEVELOP-INTEGRATION.md).
