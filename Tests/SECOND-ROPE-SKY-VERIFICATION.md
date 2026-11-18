# Short first rope and second-rope sky transition

Base: `origin/develop` fetched on 2026-11-18, `aff859db858f53ecbc4bda8d8ec0136044b3462b`.
Branch: `feat/second-rope-sky-develop`.

The tutorial's first rope is four 20 cm steps / 0.8 m ascent. It starts the existing music fade and keeps the forest. The lower map keeps the forest and music. The second rope retains six steps / 1.2 m and drives the cloud/sky/island reveal while music continues. The upper map keeps the sky; returning to the second rope checkpoint resets the sky transition without restarting first-rope music.

`DemoRopeTraverse` uses its stage's knot count for visual segments, end grip indices, motor construction, destination placement and completion. Progress uses the actual rope length. `RopeClimbMotor.cs`, `ClimbingAudioDirector.cs` and `DevelopmentCourseController.cs` match the fetched develop byte for byte. The separate full-span experiment `118ecfa` is not merged or cherry-picked.

Evidence: `C6/output/develop-second-rope-sky-20261118/`.

- Develop production rope tests: top/bottom segments, acquisition without movement, continuous pull, partial regrab, completion limits and tracking guards passed (`rope-develop.log`).
- Unity adapter: four/six steps × regular/bottom starts, partial relaxation, top regrab, exact0.8/1.2m ascent and next-course transition passed (`four-six-adapter.log`).
- Final title185cm/+22cm full-course replay passed: first0.8m rope/music fade, lower-map forest, second1.2m rope/sky transition with music continuing, both rope checkpoint resets, island checkpoint restoration and final landing. 684,701 Y-only motion samples included22,280 purple grips (`four-six-first-music-replay.log`, exit0).
- Device build/installation results are recorded separately. Earlier `replay.log` covers the superseded equal-length/second-rope-music intermediate version.
- Actual wearing/hand behavior and Simulator visual checks are not claimed.
