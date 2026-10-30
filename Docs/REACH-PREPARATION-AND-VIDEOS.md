# Measurement preparation and instruction videos — 2026-10-29

## User flow

Start → affected-side selection → Mixed CompositorSpace → seated head reference → left-hand recognition → surroundings check → instruction video → “이 위치에서 준비” → 3-second preparation → self-paced outward/return measurement. Repeat three actions for each arm.

Real measurements no longer require 1.2 seconds of stillness in a 3 cm radius to set the start. The person watches the video and confirms the currently observed palm position. Fresh valid hand/head observations are still required; loss, deliberate rest, and preparation never produce measured samples.

During preparation, leaving the existing return-area radius (at least 5 cm) pauses the countdown. It does not jump back to calibration or silently move the start. Returning resumes the countdown. “지금 위치로 출발점 다시 정하기” explicitly sets a new observed start and restarts the 3 seconds. Measurement-phase round-trip thresholds and completion rules are unchanged. Demo-only automatic preparation remains available for existing simulator QA.

## Mixed measurement, original app immersion

The generated compositor supports both mixed and full styles through an observed Scene binding. Before opening/reusing the compositor, the measurement UI requests mixed passthrough. Completion, interruption, cancellation and space closure clear that request. A measurement export uses full as its non-measurement default; existing climbing export defaults remain as configured. The Unity compositor and ARKit provider ownership stay with Unity; no competing ARKit session is created.

## Video resources

The six user-supplied MP4s are copied unchanged to `Native/Assets/ReachInstructionVideos`. File names map explicitly: horizontal = 수평면, frontal = 정중면 (the current frontalArc task), sagittal = 시상면, with separate left/right videos. No automatic mirroring or renaming of measurement routes is applied. Each real action shows its video before readiness confirmation, with standard playback controls and replay. Playback pauses during deliberate rest and stops when the instruction view leaves. Decode/missing-file failures show the existing movement sketch.

Videos illustrate movement only. They do not prescribe the person's pace, set world targets, change the frozen head coordinate frame, or determine completion.

## Re-export and current Xcode export

Canonical sources are in `Native/AppUI/ReachMeasure`, videos in `Native/Assets/ReachInstructionVideos`, and resource/compositor integration in `DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs`. Unity automatically reapplies them on export. An existing current IL2CPP export can also be refreshed through the existing Apply SwiftUI menu. Xcode-only edits are not the source of truth.

Updated export: `Builds/ReachMeasure-AssumedRegion-20261029-Verified/Unity-VisionOS.xcodeproj`. Signing Team and Bundle Identifier are preserved when refreshing it.

## Validation

- Swift state/geometry regressions include readiness confirmation, preparation drift without calibration reset, missing-hand refusal, explicit recentering, recovery, rest and automatic round trips.
- Bilateral flow/store regression exercises the explicit readiness action and existing coordinate, JSON and storage contracts.
- Unity Editor compiles export integration and applies it twice to verify idempotent registration; six MP4s are included as an app bundle folder resource.
- visionOS Release compilation is checked separately. Real Vision Pro passthrough, live hand tracking, UI layout, playback and dynamic full/mixed transitions require device validation and are not established by a build.
