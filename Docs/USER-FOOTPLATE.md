# User MiniDeck footplate

The provided MiniDeck FBX, base colour and normal textures are kept under Assets/Models/MiniDeck. MiniDeckAssetSetup bakes a URP Lit material and a collider-free Resources/PlayerMiniDeck prefab; use Tools/SuperVision/Bake user MiniDeck to regenerate.

PlaceholderCourseView owns one plate under the fixed course content root, outside the descending scenery and forest roots. Its top is centred under the initial captured head XZ at GroundWorldY + 2 cm. Width defaults to 1.2 m (depth preserves the model aspect); width and surface offset are configurable. GroundWorldY uses the existing detected floor or existing eye-clearance fallback. This is a fixed entry reference, not tracked feet or a walking floor. It appears with the forest floor reveal, survives gameplay/sky ascent/pause and is retired with the course on exit/retry. Diorama floating and rotation, physics, grip and measurement rules are unchanged.

Tools/SuperVision/Verify and preview user MiniDeck checks normalized footprint/top, entry visibility, floor placement, independence from descending scenery, and absence of colliders; it renders a standalone asset preview to /private/tmp/dyno-minideck-preview.png. This check was run in the Unity Editor. Full visionOS build and headset appearance/comfort remain unverified.

## Long-hold landing fade

Runtime-only URP transparent material clones preserve the source material and textures. Only a real cliff with SummitHold can hide the plate: positive top-out Pull, automatic ascent, summit jump or landing fades opacity out over 0.6 seconds. Merely holding the edge at zero pull keeps it visible. TutorialHold jump launchers never hide it. A released/cancelled top-out or the next active ordinary/rope ascent fades back in over the same duration; resting after a confirmed real cliff landing keeps it hidden. Nested rope courses read their active child run. Pause freezes the fade; no grip/landing/jump or locomotion rules change. Fade duration is configurable on UserFootplate.
