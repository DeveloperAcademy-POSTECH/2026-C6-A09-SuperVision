# Floating demo feedback revision — build 21

2026-11-09, local/floating-island-demo. No push or device installation.

## Changes

- A single hand brushing the summit edge no longer suspends ordinary hold input. Both hands enter the summit action; releasing both before automatic landing returns to ordinary climbing at the attained height. Ordinary contacts remain active at the stage goal height.
- Rope segment/green step scaling and next-knot/first-hold flashes removed. Only brown rope fibres within 5.5 cm of the current contact receive a soft shadow. Rope brush/tension audio disabled pending later Audio Studio creation; landing audio preserved.
- Departure panels use one analytical silhouette for both outline and filled states. Independent 0.15 s in / 0.25 s out cross-dissolves; actual simultaneous contacts trigger departure, not residual opacity.
- Restricted colour holds interpolate between 60% idle, 100% correct-hand proximity, and 30% wrong-hand proximity. Correct hand wins simultaneous proximity and holding remains 100%. Visual scaling is anchored at the wall; fitted contact geometry stays fixed. Proximity starts within 13 cm of the fitted contact bounds.

## Verified

- Unity 6000.3.27f1 Editor synthetic input, short and long reach, complete 20 m route, exit 0. Includes existing weak/full jumps, rope alternation/restart, island landing/checkpoint return and timer checks.
- Both reach modes report `COLOUR_APPROACH_PASS` and `SUMMIT_BRUSH_REGRAB_PASS`: idle/wrong/both/withdrawal size states, no distant acquisition; one-hand edge brush, ordinary final-hold regrab, two-hand edge release and regrab at the height cap.
- Editor Metal render of both panel states visually inspected. Filled fingertips match the outline. Both changed shaders report no compiler errors. This is a static Editor render, not a simulator or device capture.
- Device Unity export, Xcode Release build, development signing and signature verification succeeded. App Info.plist reports build 21.

Evidence in `.local-work`: `feedback21-checks-retry.log`, `feedback21-visual-final.log`, `feedback21-panels.png`, `feedback21-export.log`, `feedback21-xcode.log`.
App: `.local-work/DerivedData/Build/Products/Release-xros/DYNOtest.app`.

## Limits / earlier attempts

- No new Vision Pro installation, real-hand check, stereo/comfort check or device performance measurement. Rope shading strength and proximity animation feel need device feedback.
- Initial sandbox invocation could not start Package Manager; the next licensing connection required restarting the invocation-owned processes. A fresh test copy initially lacked scene settings, then exposed a MaterialPropertyBlock constructor initialization error. These were corrected before the final passing run.
- Two initial static render attempts had no SRP assigned and produced a blank image. The final render explicitly uses the existing PC URP asset in the test copy. Product render settings were not changed.
- The unrelated existing `PC_RPAsset.asset` working-tree change is excluded from this change.
