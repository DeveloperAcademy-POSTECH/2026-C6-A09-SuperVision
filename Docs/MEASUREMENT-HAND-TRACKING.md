# Affected-hand observation reference

The unaffected forward-reach capture keeps the existing strict, simultaneous wrist + middle-finger-knuckle midpoint. The affected movement adapter no longer requires both joints on every update.

For each affected tracking run, `ReachMeasurementHandResolver` selects the first finite tracked wrist, or the middle-finger knuckle if wrist is unavailable. This actual joint remains the reference through all three movements. The resolver resets on tracker stop/start, including retakes. It never switches from midpoint to wrist or between joints during an attempt.

Both-valid observations can calibrate the wrist-minus-knuckle vector (a 1–25 cm engineering plausibility interval). For at most 0.25 seconds after this calibration, the other tracked joint can provide a translated **display-only estimate** of the original reference. This estimate assumes unchanged hand orientation during the brief interruption; it is neither an observed wrist nor an anatomical palm measurement. Both missing, no valid calibration, stale source or expired calibration produces no coordinate.

New optional `HandTrackingState.positionSource` is `wrist` or `middleFingerKnuckle`; `positionEstimated` explicitly distinguishes fallback. Historical missing metadata retains its original midpoint meaning. Raw `jointMethod` must match the actual selected source; estimates are excluded from actual workspace, start capture and automatic completion. Sensor joint-validity flags retain their original values; no missing joint is marked tracked.

The 0.25-second fallback and calibration interval are adjustable engineering assumptions, not clinically validated tolerances. Wrist-based and historical midpoint-based spaces represent different anatomical proxies and should not be interpreted as interchangeable clinical quantities.

`Tests/check_reach_adapter.py` exercises the production transport/adapter: independent strict recognition, one-joint startup, source locking, finite-value and freshness guards, estimated offset expiry, old metadata decoding, stop/restart and bounded diagnostics.

## Actual-motion progress and feedback

`ReachSession.motionProgress` is presentation-only evidence of the current actual hand excursion and return, not ball travel or a percentage of the patient's maximum range. Supported excursion fills the first half, an observed return fills to 90%, and valid return dwell fills the remainder. It stays below 100% until the existing real-motion completion condition succeeds. Missing/estimated samples do not advance it. It resets for each motion and retake. The legacy three completion booleans remain separate for consumers; the visible glass panel fills vertically from bottom to top with the current-motion progress; there is no separate bar or folder tab.

Product `usesSpatialCheckFeedback` adds configurable 0.9-second non-recording check feedback after stable start recognition and actual movement completion. It does not change the detector's excursion, return region, minimum measurement duration or dwell thresholds. Final movement-save notification occurs only after the completed report is built. The first Start still requires a click; later motions use the existing readiness gate. Figma 690:1372 supplies the single glass check panel; the requested actual-motion progress fills that whole rounded panel from bottom to top, with a flat rising edge and subtle green glow. Check feedback fills the entire panel. No extra control Window or click-to-confirm stage is added.

Native both-hand recognition plays a short quiet earcon once per captured recognition ID. Spatial start/route checks use the existing Unity snapshot channel (`feedbackID`, `feedbackKind`) and a configurable quiet procedural spatial sound at the guide. Duplicate/stale snapshots, tracking recovery, late panel creation and historical events do not replay the cue. Sound is feedback only; it cannot complete a measurement. Device loudness, perceptual localization and live hand-loss behavior require Vision Pro verification.
