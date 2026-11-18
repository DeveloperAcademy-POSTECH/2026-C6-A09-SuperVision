# Bilateral hold feedback (#256)

Built on rope PR #255 without updating that PR's branch. Cross holds observe the union of the ordinary and jump controllers' actual hand grips after their updates. Long holds use their existing SummitTopOut grip state, including one-hand tutorial contact before launcher ownership. Contact sounds are independent of wrist height / charge visibility.

A first hand waits150ms. The second hand within that window replaces the pending single with TwoHands; otherwise OneHand plays and a later second hand adds only SecondHandClick. Maintaining contact does not repeat. Full release cancels pending contact and pause resets the state. Original cross feedback audio is suppressed to avoid duplicate full contact/release sounds; its dust/color logic is retained.

Charge cues follow the existing .4/.9/1.4-second thresholds, once per reached tier. Cancelling charge resets cue progress. The existing grip rules, charge threshold rules and jump movement are unchanged.

Audio: one-hand contact calls the same HoldFeedbackController.PlayStandardGripSound method as ordinary holds, preserving the original clip/fallback, prefab gain and pitch variation. Cross holds use their own controller; long holds use the existing ordinary-hold feedback template. A separate AudioSource prevents later clicks/charge sounds from changing the one-hand pitch. The old OneHand preview asset is not used for runtime one-hand playback; TwoHands is that source shifted down4semitones with duration correction/RMS matching. SecondHandClick is its .25–.405-second tail with short fades. Three synthesized cues retain the approved preview timbre at392/494/587Hz. Clip RMS matching is not measured physical loudness equivalence.

BilateralAudioChecks.Run covers paired/staggered input (including a missed deadline frame), no repetition, release/pause cancellation, charge tiers/reset, and imported assets. Device build and actual wearing/listening evidence are tracked separately in C6/output/bilateral-audio-256-20261118. No real-hand behavior verification is claimed by these tests.
