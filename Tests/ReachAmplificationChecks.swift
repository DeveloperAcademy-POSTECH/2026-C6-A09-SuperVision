//
//  ReachAmplificationChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/14/26.
//

import Foundation
import simd

// Mac checks for Native/SwiftCore/ReachAmplification and its workspace.json integration.
// Synthetic geometry only; no Vision Pro tracking, rendering or Unity call path.

func check(_ condition: Bool, _ message: String) {
    if !condition { print("FAIL: \(message)"); exit(1) }
}
func near(_ a: Float, _ b: Float, _ tolerance: Float) -> Bool { abs(a - b) <= tolerance }

/// Directions of the three task planes around a center (measurement frame, −z forward).
func arcSamples(center c: SIMD3<Float>, horizontal: Float, frontal: Float, sagittal: Float, inner: Float? = nil) -> [SIMD3<Float>] {
    var samples: [SIMD3<Float>] = []
    for i in 0...180 {
        let a = Float(i) * .pi / 180
        // Horizontal sweep (XZ plane): side → front → other side.
        samples.append(c + horizontal * SIMD3<Float>(cos(a), 0, -sin(a)))
        // Frontal arc (XY plane): side → up → other side.
        samples.append(c + frontal * SIMD3<Float>(cos(a), sin(a), 0))
        // Sagittal (YZ plane): up → front → down.
        samples.append(c + sagittal * SIMD3<Float>(0, cos(a), -sin(a)))
        if let inner { samples.append(c + inner * SIMD3<Float>(cos(a), 0, -sin(a))) }
    }
    return samples
}

/// Moves the hand from `from` to `to` in `seconds` at 90 Hz and records every output.
func move(_ amp: inout ReachBoundaryAmplifier, from: SIMD3<Float>, to: SIMD3<Float>, start time: inout Double, seconds: Double,
          onFrame: (inout ReachBoundaryAmplifier, ReachBoundaryAmplifier.Output) -> Void = { _, _ in }) -> [ReachBoundaryAmplifier.Output] {
    var outputs: [ReachBoundaryAmplifier.Output] = []
    let frames = max(1, Int(seconds * 90))
    for i in 1...frames {
        let u = Float(i) / Float(frames)
        let s = u * u * (3 - 2 * u) // smooth human-like velocity profile
        time += 1.0 / 90
        let output = amp.update(hand: from + (to - from) * s, time: time)
        outputs.append(output)
        onFrame(&amp, output)
    }
    return outputs
}
func rest(_ amp: inout ReachBoundaryAmplifier, at p: SIMD3<Float>, start time: inout Double, seconds: Double) -> [ReachBoundaryAmplifier.Output] {
    move(&amp, from: p, to: p, start: &time, seconds: seconds)
}
/// The paretic hand just let go of a hold where it rests: a reach may start here.
func letGo(_ amp: inout ReachBoundaryAmplifier) {
    amp.beginHold(); amp.endHold()
}
/// Climbing wall in front of `c`: holds 0.2 m apart vertically from −0.6 to +0.6 m, sides alternating.
func climbingWall(center c: SIMD3<Float>, holdRadius: Float) -> [ReachBoundaryAmplifier.Hold] {
    (-3...3).map { i in
        let side: Float = i % 2 == 0 ? 0.12 : -0.12
        return ReachBoundaryAmplifier.Hold(center: SIMD3<Float>(c.x + side, c.y + 0.2 * Float(i), c.z - 0.35), radius: holdRadius)
    }
}
/// Virtual position may move at most (1 + rate) × the filtered real hand each frame.
func checkContinuity(_ outputs: [ReachBoundaryAmplifier.Output], rate: Float, _ label: String) {
    for (a, b) in zip(outputs, outputs.dropFirst()) {
        let real = simd_distance(a.realHand, b.realHand), virtual = simd_distance(a.virtualHand, b.virtualHand)
        check(virtual <= (1 + rate) * real + 1e-4, "\(label): virtual hand jumped (\(virtual) vs real \(real))")
    }
}

@main
struct ReachAmplificationChecks {
    static func main() async throws {
        let key = "DYNO.Development.disableAmplification"
        let saved = UserDefaults.standard.object(forKey: key)
        defer {
            if let saved { UserDefaults.standard.set(saved, forKey: key) }
            else { UserDefaults.standard.removeObject(forKey: key) }
        }
        UserDefaults.standard.removeObject(forKey: key)
        check(rcReachAmpDevelopmentDisabled() == 0, "Title override defaults to off")
        UserDefaults.standard.set(true, forKey: key)
#if DYNO_DEVELOPMENT_LAUNCHER
        check(rcReachAmpDevelopmentDisabled() == 1, "Development title preference crosses native bridge")
#else
        check(rcReachAmpDevelopmentDisabled() == 0, "Production ignores stored development preference")
#endif
        UserDefaults.standard.set(false, forKey: key)
        check(rcReachAmpDevelopmentDisabled() == 0, "Title can restore amplification")
        print("PASS title preference default/off/on and compilation gate")
        let repo = URL(fileURLWithPath: CommandLine.arguments[1])
        let temp = URL(fileURLWithPath: CommandLine.arguments[2])

        // MARK: Paper equations (1)–(4)
        let start = SIMD3<Float>(0.1, -0.2, -0.1), target = SIMD3<Float>(0.3, 0.2, -0.5)
        for (hand, gain) in [(SIMD3<Float>(0.15, -0.05, -0.25), Float(1.4)), (SIMD3<Float>(0.25, 0.1, -0.2), 1.2), (SIMD3<Float>(0.0, -0.1, -0.3), 2.0)] {
            let m = hand - start, t = target - start, tHat = simd_normalize(t)
            let me = m * gain
            let mp = simd_dot(tHat, me) * tHat
            let alpha = min(1, max(0, simd_length(mp) / (simd_length(t) * gain)))
            let expected = start + alpha * mp + (1 - alpha) * me
            check(simd_distance(ReachPaperAmplifier.amplify(start: start, hand: hand, target: target, gain: gain), expected) < 1e-6, "paper equations (1)–(4)")
        }
        check(ReachPaperAmplifier.amplify(start: start, hand: [0.2, 0.0, -0.3], target: target, gain: 1) == [0.2, 0.0, -0.3], "G = 1 leaves the hand unchanged")
        // Along the target line the accuracy blend is neutral: ma = m·G.
        let onLine = start + 0.1 * simd_normalize(target - start)
        check(simd_distance(ReachPaperAmplifier.amplify(start: start, hand: onLine, target: target, gain: 1.4), start + (onLine - start) * 1.4) < 1e-6, "on-line extent")

        // MARK: G during a reach: the paper's constant
        check(ReachPaperAmplifier.reachGain(progress: 0, reach: 0.4, maxGain: 1.4) == 1, "G = 1 before moving toward the target")
        for i in 1...100 {
            check(ReachPaperAmplifier.reachGain(progress: Float(i) * 0.005, reach: 0.4, maxGain: 1.4) == 1.4, "G is the constant Gmax during the reach")
        }
        check(ReachPaperAmplifier.reachGain(progress: 0.28, reach: 0.4, maxGain: 1.4, onsetFraction: 0.75) == 1, "onset fraction keeps G = 1 inside")
        check(ReachPaperAmplifier.reachGain(progress: 0.31, reach: 0.4, maxGain: 1.4, onsetFraction: 0.75) == 1.4, "Gmax past the onset")
        check(ReachPaperAmplifier.reachGain(progress: 0.2, reach: 0.4, maxGain: 1) == 1, "Gmax 1 (start of the grab ramp): no amplification")

        // MARK: Boundary model from three arcs with different radii
        let c = SIMD3<Float>(0.2, -0.25, -0.1)
        let model = try ReachBoundaryModel.build(hand: "right", frameID: "frame", center: c, centerSource: "test",
                                                 samples: arcSamples(center: c, horizontal: 0.6, frontal: 0.45, sagittal: 0.5, inner: 0.3))
        try model.validate()
        check(model.isUsable && model.observedBinCount >= 6 && model.inferredBinCount > 0, "usable model with observed and inferred bins")
        func dir(azimuthDegrees az: Float, elevationDegrees el: Float) -> SIMD3<Float> {
            let a = az * .pi / 180, e = el * .pi / 180
            return [sin(a) * cos(e), sin(e), -cos(a) * cos(e)]
        }
        // Inner points prove reach, not the boundary: the farthest sample wins.
        check(near(model.radius(toward: dir(azimuthDegrees: 45, elevationDegrees: 0))!.radius, 0.6, 0.015), "horizontal arc radius")
        check(near(model.radius(toward: dir(azimuthDegrees: 90, elevationDegrees: 50))!.radius, 0.45, 0.02), "frontal arc radius")
        check(near(model.radius(toward: dir(azimuthDegrees: 0, elevationDegrees: -50))!.radius, 0.5, 0.02), "sagittal arc radius")
        check(model.radius(toward: dir(azimuthDegrees: 45, elevationDegrees: 0))!.confidence > 0.9, "observed direction is confident")
        if let diagonal = model.radius(toward: dir(azimuthDegrees: 45, elevationDegrees: 45)) {
            check(diagonal.radius <= 0.5 + 0.01, "untested diagonal is never larger than its smaller neighbors")
            check(diagonal.confidence < 0.9, "inferred direction has lower confidence")
        }
        check(model.radius(toward: [0, 0, 1]) == nil, "behind the body is unknown")
        check(model.radius(toward: [0, -1, 0.0001]) != nil, "straight down is on the sagittal arc")
        var previous = model.radius(toward: dir(azimuthDegrees: 0, elevationDegrees: 10))!.radius
        for i in 1...160 {
            let r = model.radius(toward: dir(azimuthDegrees: Float(i) * 0.5, elevationDegrees: 10))!.radius
            check(abs(r - previous) < 0.01, "radius changes smoothly with direction"); previous = r
        }
        // Ray from the center along an observed direction returns that radius.
        check(near(model.rayDistance(from: c, direction: dir(azimuthDegrees: 45, elevationDegrees: 0))!.distance, 0.6, 0.015), "ray from center")
        let forwardHit = model.rayDistance(from: c + [0, 0, -0.2], direction: [0, 0, -1])!
        check(forwardHit.distance > 0.28 && forwardHit.distance < 0.41, "ray from an offset start")
        check(model.rayDistance(from: c + [0, 0, -0.2], direction: [0, 0, 1]) == nil, "ray into unknown space")
        check(model.rayDistance(from: c + [0, 0, -0.9], direction: [0, 0, -1])!.distance == 0, "start outside the boundary")
        let decoded = try JSONDecoder().decode(ReachBoundaryModel.self, from: JSONEncoder().encode(model))
        check(decoded == model, "model JSON roundtrip")
        let sparse = try ReachBoundaryModel.build(hand: "left", frameID: "f", center: c, centerSource: "test", samples: [c + [0, 0, -0.5], c + [0.5, 0, 0]])
        try sparse.validate()
        check(!sparse.isUsable && sparse.radius(toward: [0, 0, -1]) == nil, "too few bins: insufficient, no radius")
        var tampered = model; tampered.bins[0].radius = -1
        check((try? tampered.validate()) == nil, "validation rejects invalid bins")

        // MARK: Amplifier scenarios on a uniform 0.5 m boundary
        let gmax = ReachBoundaryAmplifier.Configuration().maxGain
        check(gmax == 1.3, "default Gmax is 1.3 (#280; the paper used 1.4)")
        let uniform = try ReachBoundaryModel.build(hand: "right", frameID: "frame", center: c, centerSource: "test",
                                                   samples: arcSamples(center: c, horizontal: 0.5, frontal: 0.5, sagittal: 0.5))
        let rest0 = c + SIMD3<Float>(0, -0.15, -0.15)          // hand resting below/in front of the shoulder
        let forward = SIMD3<Float>(0, 0, -1)
        let R = uniform.rayDistance(from: rest0, direction: forward)!.distance
        check(near(R, 0.327, 0.02), "boundary distance from the resting hand")
        let holdRadius: Float = 0.04

        // (a) Hold on the boundary: G starts at 1, grows toward the boundary, the glove pulls ahead.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            let hold = rest0 + forward * (R + holdRadius)
            amp.setHolds([.init(center: hold, radius: holdRadius)])
            var time = 0.0
            var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            letGo(&amp)
            var touched = false, touchedRealProgress: Float = 0
            outputs += move(&amp, from: rest0, to: rest0 + forward * (0.9 * R), start: &time, seconds: 1.0) { amp, out in
                if !touched, simd_dot(out.virtualHand - rest0, forward) >= R {
                    touched = true; touchedRealProgress = simd_dot(out.realHand - rest0, forward); amp.endReach()
                }
            }
            // After the touch the hand keeps moving forward, which may start a new reach (demo behavior).
            check(touched, "boundary hold is touched")
            check(touchedRealProgress < 0.9 * R && touchedRealProgress > 0.6 * R, "glove reaches the boundary hold before the real hand")
            let reaching = outputs.filter { $0.phase == .reaching }
            check(!reaching.isEmpty && near(reaching.first!.gain, gmax, 1e-4), "G = Gmax from departure (paper's constant G)")
            check(simd_length(reaching.first!.offset) < 0.003, "no jump at departure")
            checkContinuity(outputs, rate: 0.8, "boundary hold")
            outputs = move(&amp, from: rest0 + forward * (0.9 * R), to: rest0, start: &time, seconds: 1.0)
            outputs += rest(&amp, at: rest0, start: &time, seconds: 0.5)
            check(simd_length(outputs.last!.offset) < 0.001, "offset fades back onto the hand")
            checkContinuity(outputs, rate: 1.0, "release")
        }
        // (a2) Grab with the virtual hand: offset frozen while holding/pulling, fades after release.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            amp.setHolds([.init(center: rest0 + forward * (R + holdRadius), radius: holdRadius)])
            var time = 0.0
            _ = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            letGo(&amp)
            var grabbed: ReachBoundaryAmplifier.Output?
            var outputs = move(&amp, from: rest0, to: rest0 + forward * (0.85 * R), start: &time, seconds: 1.0) { amp, out in
                if grabbed == nil, simd_dot(out.virtualHand - rest0, forward) >= R { grabbed = out; amp.beginHold() }
            }
            check(grabbed != nil && amp.isHolding, "virtual hand grabs the boundary hold")
            let frozen = outputs.last!.offset
            check(simd_length(frozen) > 0.03, "grab keeps a visible offset")
            let grabPoint = outputs.last!.realHand
            // Pull down and slightly back while holding: offset must not change, no new reach.
            let pulled = move(&amp, from: grabPoint, to: grabPoint + SIMD3<Float>(0, -0.12, 0.03), start: &time, seconds: 0.8)
            check(pulled.allSatisfy { simd_distance($0.offset, frozen) < 1e-5 && $0.phase != .reaching }, "offset frozen while holding")
            amp.endHold()
            check(!amp.isHolding, "hold released")
            outputs = move(&amp, from: grabPoint + SIMD3<Float>(0, -0.12, 0.03), to: rest0, start: &time, seconds: 1.0)
            outputs += rest(&amp, at: rest0, start: &time, seconds: 0.5)
            check(simd_length(outputs.first!.offset - frozen) < 0.01, "no jump at release")
            check(simd_length(outputs.last!.offset) < 0.001, "offset fades after release")
            checkContinuity(outputs, rate: 1.0, "after release")
            amp.beginHold(); amp.reset()
            check(!amp.isHolding, "reset clears holding")
        }
        // (b) Hold well inside the boundary: never amplified.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            amp.setHolds([.init(center: rest0 + forward * (0.2 + holdRadius), radius: holdRadius)])
            var time = 0.0
            var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            letGo(&amp)
            outputs += move(&amp, from: rest0, to: rest0 + forward * 0.2, start: &time, seconds: 1.0)
            check(outputs.contains { $0.phase == .reaching }, "inside reach departs")
            check(amp.currentTargets.allSatisfy { !$0.isAmplifiable }, "inside hold is not amplifiable")
            check(outputs.allSatisfy { simd_length($0.offset) < 1e-6 && $0.gain == 1 }, "inside hold: virtual = real, G = 1")
        }
        // (c) Inside and boundary holds together: reaching the inside one stays 1:1.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            let up = simd_normalize(SIMD3<Float>(0, 0.8, -0.6))
            let boundaryUp = uniform.rayDistance(from: rest0, direction: up)!.distance
            amp.setHolds([.init(center: rest0 + forward * (0.2 + holdRadius), radius: holdRadius),
                          .init(center: rest0 + up * (boundaryUp + holdRadius), radius: holdRadius)])
            var time = 0.0
            var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            letGo(&amp)
            outputs += move(&amp, from: rest0, to: rest0 + forward * 0.2, start: &time, seconds: 1.0)
            check(amp.currentTargets.filter(\.isAmplifiable).count == 1, "exactly the boundary hold is amplifiable")
            check(outputs.allSatisfy { simd_length($0.offset) < 0.003 }, "reach toward the inside hold is not pulled to the far one")
        }
        // (d) No holds yet: the boundary crossing along the departure direction is the target.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            var time = 0.0
            var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            outputs += move(&amp, from: rest0, to: rest0 + forward * (0.9 * R), start: &time, seconds: 1.0)
            check(amp.currentTargets.count == 1 && amp.currentTargets[0].holdIndex == nil, "boundary target without holds")
            check(near(simd_distance(amp.currentTargets[0].position, rest0), R, 0.03), "boundary target lies on the measured boundary")
            check(outputs.last!.gain > gmax - 0.01 && simd_dot(outputs.last!.offset, forward) > 0.03, "amplified toward the boundary without holds")
            checkContinuity(outputs, rate: 0.8, "no holds")
            var off = ReachBoundaryAmplifier(model: uniform)
            off.configuration.useBoundaryTargetWithoutHolds = false
            time = 0
            var plain = rest(&off, at: rest0, start: &time, seconds: 0.5)
            plain += move(&off, from: rest0, to: rest0 + forward * (0.9 * R), start: &time, seconds: 1.0)
            check(plain.allSatisfy { simd_length($0.offset) < 1e-6 }, "boundary target can be disabled")
        }
        // (e) Hold in an unknown direction (behind the shoulder): never amplified.
        do {
            var amp = ReachBoundaryAmplifier(model: uniform)
            let back = simd_normalize(SIMD3<Float>(0, 0.3, 1))
            amp.setHolds([.init(center: c + back * 0.7, radius: holdRadius)])
            var time = 0.0
            var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
            letGo(&amp)
            outputs += move(&amp, from: rest0, to: rest0 + simd_normalize(c + back * 0.7 - rest0) * 0.3, start: &time, seconds: 1.0)
            check(amp.currentTargets.allSatisfy { $0.reach == nil && !$0.isAmplifiable }, "unknown direction: no reach, gain 1")
            check(outputs.allSatisfy { simd_length($0.offset) < 1e-6 }, "unknown direction: virtual = real")
        }
        // (f) Without a model nothing is amplified; with the limiter off the output is exactly the paper's equations.
        do {
            var none = ReachBoundaryAmplifier()
            var time = 0.0
            var outputs = rest(&none, at: rest0, start: &time, seconds: 0.5)
            outputs += move(&none, from: rest0, to: rest0 + forward * 0.3, start: &time, seconds: 1.0)
            check(outputs.allSatisfy { simd_length($0.offset) < 1e-6 && $0.phase != .reaching }, "no model: pass-through")

            var exact = ReachBoundaryAmplifier(model: uniform)
            exact.configuration.maxOffsetChangeRate = nil
            let hold = rest0 + forward * (R + holdRadius)
            exact.setHolds([.init(center: hold, radius: holdRadius)])
            time = 0
            _ = rest(&exact, at: rest0, start: &time, seconds: 0.5)
            letGo(&exact)
            let path = move(&exact, from: rest0, to: rest0 + forward * (0.8 * R), start: &time, seconds: 1.0)
            let targetPoint = exact.currentTargets[0].position, reach = exact.currentTargets[0].reach!
            let departure = path.firstIndex { $0.phase == .reaching }!
            let startPoint = exact.currentStart!
            check(simd_distance(startPoint, rest0) < 0.02, "start point is where the hand rested")
            for output in path[departure...] {
                let progress = simd_dot(output.realHand - startPoint, simd_normalize(targetPoint - startPoint))
                let g = ReachPaperAmplifier.reachGain(progress: progress, reach: reach, maxGain: gmax)
                let expected = ReachPaperAmplifier.amplify(start: startPoint, hand: output.realHand, target: targetPoint, gain: g)
                check(simd_distance(output.virtualHand, expected) < 0.002, "single-target output matches equations (1)–(4) with constant G")
            }
        }
        // (g) Mid-wall: holds above AND below the hand, as while climbing. Their middle is level
        //     with the hand, so a reach up never came closer to it and never started.
        //     All holds stay within maximumHoldDistance during the reach, so the middle cannot
        //     shift as holds enter or leave that range.
        let wall = climbingWall(center: c, holdRadius: holdRadius)
        let released = 3, next = 5                              // same-side holds, 0.4 m apart
        let wallPalm = wall[released].center + [0, 0, 0.06]     // just let go: palm in front of the hold
        let wallGoal = wall[next].center + [0, 0, 0.06]
        do {
            let palm = wallPalm, goal = wallGoal
            let middle = wall.map(\.center).reduce(SIMD3<Float>.zero, +) / Float(wall.count)
            check(abs(middle.y - palm.y) < 0.01, "mid-wall setup: the holds' middle is level with the hand")
            check(wall.allSatisfy { simd_distance($0.center, palm) < 1.1 && simd_distance($0.center, goal) < 1.1 }, "mid-wall setup: every hold stays in range")

            var amp = ReachBoundaryAmplifier(model: uniform)
            amp.setHolds(wall)
            var time = 0.0
            var outputs = rest(&amp, at: palm, start: &time, seconds: 0.5)
            letGo(&amp)
            outputs += move(&amp, from: palm, to: goal, start: &time, seconds: 1.0)
            check(outputs.contains { $0.phase == .reaching }, "mid-wall reach up departs")
            check(amp.currentTargets.contains { $0.holdIndex == next && $0.isAmplifiable }, "next hold beyond the boundary is amplifiable")
            check(outputs.map(\.gain).max()! > gmax - 0.01 && outputs.map { simd_length($0.offset) }.max()! > 0.03, "mid-wall reach is amplified")
            checkContinuity(outputs, rate: 0.8, "mid-wall reach")

            // Two-hand hold: the unaffected palm's height is a ceiling for the virtual palm.
            // Level hands → level gloves; a lower paretic hand is lifted no higher than the other.
            for (ceiling, label) in [(goal.y, "unaffected hand at the goal height"), (palm.y + 0.2, "unaffected hand halfway")] {
                var capped = ReachBoundaryAmplifier(model: uniform)
                capped.setHolds(wall)
                capped.virtualCeilingY = ceiling
                time = 0
                var limited = rest(&capped, at: palm, start: &time, seconds: 0.5)
                letGo(&capped)
                limited += move(&capped, from: palm, to: goal, start: &time, seconds: 1.0)
                check(limited.contains { $0.phase == .reaching }, "\(label): the reach still departs")
                check(limited.allSatisfy { $0.virtualHand.y <= max($0.realHand.y, ceiling) + 1e-4 }, "\(label): glove never above the unaffected palm")
                check(limited.last!.virtualHand.y <= limited.last!.realHand.y + 1e-4 || ceiling > limited.last!.realHand.y, "\(label): level hands show level gloves")
                checkContinuity(limited, rate: 0.8, label)
            }
            // Setting the ceiling under an existing offset brings the glove down without a jump.
            do {
                var late = ReachBoundaryAmplifier(model: uniform)
                late.setHolds(wall)
                time = 0
                var path = rest(&late, at: palm, start: &time, seconds: 0.5)
                letGo(&late)
                let halfway = palm + (goal - palm) * 0.5
                path += move(&late, from: palm, to: halfway, start: &time, seconds: 0.6)
                check(path.last!.offset.y > 0.02, "ceiling setup: the glove is above the real palm")
                late.virtualCeilingY = halfway.y
                path += move(&late, from: halfway, to: goal, start: &time, seconds: 0.6)
                checkContinuity(path, rate: 0.8, "ceiling set mid-reach")
                check(path.last!.virtualHand.y <= path.last!.realHand.y + 1e-3, "ceiling set mid-reach: the glove comes down to the real palm")
            }

            // The unaffected hand is still low (ceiling under the paretic palm) while the glove carries
            // an offset: the glove must keep rising with the hand, never hang in place.
            do {
                var low = ReachBoundaryAmplifier(model: uniform)
                low.setHolds(wall)
                time = 0
                var path = rest(&low, at: palm, start: &time, seconds: 0.5)
                letGo(&low)
                let halfway = palm + (goal - palm) * 0.5
                path += move(&low, from: palm, to: halfway, start: &time, seconds: 0.6)
                check(path.last!.offset.y > 0.02, "low ceiling setup: the glove is above the real palm")
                low.virtualCeilingY = palm.y - 0.3
                let rising = move(&low, from: halfway, to: goal, start: &time, seconds: 0.6)
                for (a, b) in zip(rising, rising.dropFirst()) where b.realHand.y - a.realHand.y > 1e-4 {
                    check(b.virtualHand.y > a.virtualHand.y, "low ceiling: the glove keeps rising with the hand")
                }
                check(rising.last!.virtualHand.y >= rising.last!.realHand.y - 1e-4, "low ceiling: the glove is never below the real palm")
            }

            // Two-hand lift: the paretic glove is shown at the unaffected palm's height even with
            // no gain at all (Gmax 1, as at the start of the time ramp), and returns without a drop.
            do {
                var lift = ReachBoundaryAmplifier(model: uniform)
                lift.configuration.maxGain = 1
                lift.setHolds(wall)
                time = 0
                var path = rest(&lift, at: palm, start: &time, seconds: 0.5)
                letGo(&lift)
                let stop = palm + (goal - palm) * 0.7
                lift.setTwoHandHeight(goal.y, matches: true)
                path += move(&lift, from: palm, to: stop, start: &time, seconds: 1.0)
                check(path.last!.virtualHand.y > path.last!.realHand.y + 0.05, "two-hand lift: the glove is above the real palm without gain")
                check(abs(path.last!.virtualHand.y - goal.y) < 0.01, "two-hand lift: the glove reaches the unaffected palm's height (\(path.last!.virtualHand.y) vs \(goal.y))")
                check(path.allSatisfy { $0.virtualHand.y <= max($0.realHand.y, goal.y) + 1e-4 }, "two-hand lift: never above the unaffected palm")
                checkContinuity(path, rate: 0.8, "two-hand lift")
                let still = rest(&lift, at: stop, start: &time, seconds: 0.3)
                check(abs(still.last!.virtualHand.y - path.last!.virtualHand.y) < 1e-3, "two-hand lift: a still hand is not moved")
                lift.setTwoHandHeight(nil, matches: false)
                var back = rest(&lift, at: stop, start: &time, seconds: 0.1)
                check(abs(back.last!.virtualHand.y - still.last!.virtualHand.y) < 1e-3, "two-hand lift off: no drop while the hand is still")
                back += move(&lift, from: stop, to: palm, start: &time, seconds: 1.0)
                checkContinuity(back, rate: 1.0, "two-hand lift off")
                check(simd_length(back.last!.offset) < 0.005, "two-hand lift off: the glove returns to the real hand")
            }

            // Both hands extended for a long hold (#280): the unaffected palm rises with the paretic
            // one and its height is sent every frame. Without the limit the amplified glove leads it;
            // with it the glove never passes the unaffected palm and never jumps.
            do {
                let unaffectedTop = goal.y - 0.03
                func unaffectedY(_ u: Float) -> Float { palm.y + (unaffectedTop - palm.y) * u * u * (3 - 2 * u) }
                func bothHands(limited: Bool) -> (outputs: [ReachBoundaryAmplifier.Output], ceilings: [Float]) {
                    var amp = ReachBoundaryAmplifier(model: uniform)
                    amp.setHolds(wall)
                    var t = 0.0
                    var outputs = rest(&amp, at: palm, start: &t, seconds: 0.5)
                    var ceilings = [Float](repeating: palm.y, count: outputs.count)
                    letGo(&amp)
                    for i in 1...90 {
                        let u = Float(i) / 90, s = u * u * (3 - 2 * u)
                        if limited { amp.setTwoHandHeight(unaffectedY(u), matches: false) }
                        t += 1.0 / 90
                        outputs.append(amp.update(hand: palm + (goal - palm) * s, time: t))
                        ceilings.append(unaffectedY(u))
                    }
                    return (outputs, ceilings)
                }
                let free = bothHands(limited: false)
                let lead = zip(free.outputs, free.ceilings).map { $0.virtualHand.y - $1 }.max()!
                check(lead > 0.03, "both hands extended, no limit: the paretic glove leads the unaffected palm (\(lead * 100) cm)")
                let together = bothHands(limited: true)
                check(together.outputs.contains { $0.phase == .reaching }, "both hands extended: the paretic reach still departs")
                check(zip(together.outputs, together.ceilings).allSatisfy { $0.virtualHand.y <= max($0.realHand.y, $1) + 1e-4 },
                      "both hands extended: the paretic glove never passes the unaffected palm")
                checkContinuity(together.outputs, rate: 0.8, "both hands extended")
            }

            // Removing the two-hand limit while the glove fades never moves the glove by itself (#280).
            do {
                var fade = ReachBoundaryAmplifier(model: uniform)
                fade.setHolds(wall)
                time = 0
                _ = rest(&fade, at: palm, start: &time, seconds: 0.5)
                letGo(&fade)
                let reached = move(&fade, from: palm, to: goal, start: &time, seconds: 1.0)
                fade.beginHold(); fade.endHold()
                let lifted = reached.last!.offset.y
                check(lifted > 0.03, "limit removal setup: the glove lets go with an upward offset")
                fade.setTwoHandHeight(goal.y - 0.2, matches: false)
                let side = goal + SIMD3<Float>(lifted, 0, 0)
                var path = move(&fade, from: goal, to: side, start: &time, seconds: 0.5)
                path += rest(&fade, at: side, start: &time, seconds: 0.2)
                fade.setTwoHandHeight(nil, matches: false)
                let after = rest(&fade, at: side, start: &time, seconds: 0.2)
                check(simd_distance(after.first!.virtualHand, path.last!.virtualHand) < 1e-3,
                      "limit removed while still: no jump (\(simd_distance(after.first!.virtualHand, path.last!.virtualHand) * 100) cm)")
                // Back toward the body: closer to no hold, so no new reach starts while it fades.
                path += after + move(&fade, from: side, to: side + SIMD3<Float>(0, 0, 0.2), start: &time, seconds: 1.0)
                check(path.allSatisfy { $0.phase != .reaching }, "limit removal: no new reach during the check")
                checkContinuity(path, rate: 1.0, "limit removed during the fade")
                check(simd_length(path.last!.offset) < 0.005, "limit removed: the glove returns to the real hand")
            }

            // Pulling the hand back toward the body comes closer to no hold: no reach.
            var back = ReachBoundaryAmplifier(model: uniform)
            back.setHolds(wall)
            time = 0
            var pulled = rest(&back, at: palm, start: &time, seconds: 0.5)
            letGo(&back)
            pulled += move(&back, from: palm, to: palm + [0, 0, 0.15], start: &time, seconds: 0.6)
            check(pulled.allSatisfy { $0.phase != .reaching }, "pulling the hand back does not start a reach")

            // Holds moving with the scenery (the other hand pulls) never start a reach by themselves.
            var still = ReachBoundaryAmplifier(model: uniform)
            still.setHolds(wall)
            time = 0
            var resting = rest(&still, at: palm, start: &time, seconds: 0.5)
            letGo(&still)
            for k in 1...30 {
                let drop = SIMD3<Float>(0, 0.01 * Float(k), 0)
                still.setHolds(wall.map { ReachBoundaryAmplifier.Hold(center: $0.center - drop, radius: $0.radius) })
                resting += rest(&still, at: palm, start: &time, seconds: 0.03)
            }
            check(resting.allSatisfy { $0.phase != .reaching }, "moving holds alone do not start a reach")
        }
        // (h) Where a reach may start. Raising the hand from the lap (outside the measured boundary)
        //     used to be amplified from there: R = 0, so G jumped to Gmax and the glove ran far ahead.
        //     Now the start point follows the hand until it is inside the boundary (or near the start
        //     anchor), so the reach starts there with G = 1. The start point is never moved.
        do {
            let lap = c + SIMD3<Float>(0.05, -0.5, 0.15)
            check(uniform.rayDistance(from: lap, direction: wallGoal - lap)?.distance == 0, "lap setup: the lap is outside the measured boundary")
            let margin = ReachBoundaryAmplifier.Configuration().insideStartMargin
            func isInside(_ p: SIMD3<Float>) -> Bool {
                guard let r = uniform.radius(toward: p - c) else { return false }
                return simd_distance(p, c) <= r.radius - margin + 1e-4
            }
            func raise(_ amp: inout ReachBoundaryAmplifier, time: inout Double) -> [ReachBoundaryAmplifier.Output] {
                rest(&amp, at: lap, start: &time, seconds: 0.5) + move(&amp, from: lap, to: wallGoal, start: &time, seconds: 1.0)
            }
            /// Starts inside the boundary with no jump, 1:1 until then.
            func checkStartsInside(_ amp: ReachBoundaryAmplifier, _ outputs: [ReachBoundaryAmplifier.Output], _ label: String,
                                   hold: Int = next, minimumGain: Float = 1.25, start: SIMD3<Float>? = nil, targets: [ReachBoundaryAmplifier.Target]? = nil) {
                guard let departure = outputs.firstIndex(where: { $0.phase == .reaching }), let s = start ?? amp.currentStart else {
                    check(false, "\(label): reach departs"); return
                }
                check(isInside(s), "\(label): start point is inside the boundary")
                check(outputs.contains { simd_distance($0.realHand, s) < 1e-5 }, "\(label): start point is a real hand position")
                check(outputs[..<departure].allSatisfy { simd_length($0.offset) < 1e-6 }, "\(label): 1:1 before the reach starts")
                // Constant G wants (G − 1)·m at once; the offset may grow only 0.8 × the hand's step.
                let step = departure > 0 ? simd_distance(outputs[departure - 1].realHand, outputs[departure].realHand) : 0
                check(simd_length(outputs[departure].offset) <= 0.8 * step + 1e-4, "\(label): no jump at departure (\(simd_length(outputs[departure].offset)) m vs step \(step) m)")
                check((targets ?? amp.currentTargets).contains { $0.holdIndex == hold && $0.isAmplifiable }, "\(label): the hold beyond the boundary is amplifiable")
                check(outputs.map(\.gain).max()! > minimumGain, "\(label): amplified toward the boundary (G \(outputs.map(\.gain).max()!))")
                checkContinuity(outputs, rate: 0.8, label)
            }

            var anywhere = ReachBoundaryAmplifier(model: uniform)
            anywhere.configuration.limitsReachStart = false
            anywhere.setHolds(wall)
            var time = 0.0
            let unlimited = raise(&anywhere, time: &time)
            let unlimitedEarly = unlimited.firstIndex { $0.gain > gmax - 0.01 }!
            check(simd_distance(unlimited[unlimitedEarly].realHand, lap) < 0.1, "without the start rule G reaches Gmax within 10 cm of the lap")

            var amp = ReachBoundaryAmplifier(model: uniform)
            amp.setHolds(wall)
            time = 0
            let raised = raise(&amp, time: &time)
            checkStartsInside(amp, raised, "raise from the lap")
            check(raised[...unlimitedEarly].allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }, "raise from the lap: still 1:1 where it used to be Gmax")
            // Just outside the boundary (next to a hold) a reach needs the start anchor, and resting
            // at the hold sets it: the next reach starts there and is amplified.
            let highPalm = wall[6].center + [0, 0, 0.06]
            check(!isInside(wallGoal) && !isInside(highPalm), "anchor setup: both palms are outside the boundary")
            var outside = ReachBoundaryAmplifier(model: uniform)
            outside.setHolds(wall)
            time = 0
            let noRest = move(&outside, from: wallGoal, to: highPalm, start: &time, seconds: 1.0)
            check(noRest.allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }, "outside the boundary without an anchor: 1:1")
            outside.reset()
            time += 1
            let rested = rest(&outside, at: wallGoal, start: &time, seconds: 0.5)
            let reach = move(&outside, from: wallGoal, to: highPalm, start: &time, seconds: 1.0)
            check(reach.contains { $0.phase == .reaching } && reach.map { simd_length($0.offset) }.max()! > 0.02, "after resting at a hold the next reach is amplified")
            check(outside.currentStart.map { s in (rested + reach).contains { simd_distance($0.realHand, s) < 1e-5 } } == true, "the start point is a real hand position")
            checkContinuity(rested + reach, rate: 0.8, "reach after resting at a hold")

            // Let go of a hold and lower the hand to the lap in view (passing the lower holds), then
            // raise it again right away: lowering is not a reach, the raise is amplified from where
            // the hand comes inside the boundary.
            for from in [wallPalm, highPalm] {
                var lowered = ReachBoundaryAmplifier(model: uniform)
                lowered.setHolds(wall)
                time = 0
                _ = rest(&lowered, at: from, start: &time, seconds: 0.5)
                letGo(&lowered)
                let lowering = move(&lowered, from: from, to: lap, start: &time, seconds: 1.0)
                check(lowering.allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }, "lowering the hand past the lower holds is not a reach")
                let raisedAgain = raise(&lowered, time: &time)
                checkStartsInside(lowered, raisedAgain, "raise right after lowering the hand to the lap")
            }
            // A reach for a hold well below never starts; a sideways reach for a hold a little lower does.
            var down = ReachBoundaryAmplifier(model: uniform)
            down.setHolds([wall[1], wall[3]])                   // straight below, and the one let go of
            time = 0
            _ = rest(&down, at: wallPalm, start: &time, seconds: 0.5)
            letGo(&down)
            check(move(&down, from: wallPalm, to: wall[1].center + [0, 0, 0.06], start: &time, seconds: 1.0).allSatisfy { $0.phase != .reaching },
                  "reaching down for a lower hold is not a reach")
            var side = ReachBoundaryAmplifier(model: uniform)
            let sideHold = ReachBoundaryAmplifier.Hold(center: wallPalm + SIMD3<Float>(-0.45, -0.1, -0.06), radius: holdRadius)
            side.setHolds([sideHold])
            time = 0
            _ = rest(&side, at: wallPalm, start: &time, seconds: 0.5)
            letGo(&side)
            check(move(&side, from: wallPalm, to: sideHold.center + [0.06, 0, 0], start: &time, seconds: 1.0).contains { $0.phase == .reaching },
                  "a sideways reach for a slightly lower hold still starts")

            // Alternating hands: the paretic hand grabs and lets go, is lowered out of view, the
            // other hand climbs (the wall moves down), then the paretic hand comes back into view
            // and reaches for a hold beyond the boundary. The reach must be amplified again.
            let climbed = wall.map { ReachBoundaryAmplifier.Hold(center: $0.center - [0, 0.2, 0], radius: $0.radius) }
            let goalHold = climbed[6]
            check(simd_distance(goalHold.center, c) - goalHold.radius > 0.5, "alternating setup: the next hold is beyond the boundary")
            let reentry = c + SIMD3<Float>(-0.05, -0.4, -0.15)   // where the hand comes back into view
            check(isInside(reentry), "alternating setup: the hand comes back into view inside the boundary")
            var lost = ReachBoundaryAmplifier(model: uniform)
            lost.setHolds(wall)
            time = 0
            _ = rest(&lost, at: wallPalm, start: &time, seconds: 0.5)
            lost.beginHold()
            _ = rest(&lost, at: wallPalm, start: &time, seconds: 0.5)
            lost.endHold()
            let lowering = move(&lost, from: wallPalm, to: wallPalm + [0, -0.15, 0.2], start: &time, seconds: 0.5)
            check(lowering.allSatisfy { $0.phase != .reaching }, "alternating: lowering the paretic hand is not a reach")
            time += 1.5                                           // out of view while the other hand climbs
            lost.handNotTracked(time: time)
            check(lost.setHolds(climbed), "holds update while the paretic hand is out of view")
            // Grab as the game does: the amplified glove within contact padding (2.5 cm) of the hold.
            var grab: (realGap: Float, frame: Int, start: SIMD3<Float>?, targets: [ReachBoundaryAmplifier.Target])?
            var frame = 0
            let back = move(&lost, from: reentry, to: goalHold.center + [0, 0, 0.06], start: &time, seconds: 1.2) { amp, out in
                frame += 1
                if grab == nil, simd_distance(out.virtualHand, goalHold.center) <= goalHold.radius + 0.025 {
                    grab = (simd_distance(out.realHand, goalHold.center) - goalHold.radius, frame, amp.currentStart, amp.currentTargets)
                    amp.beginHold()
                }
            }
            check(simd_length(back[0].offset) < 1e-6, "back into view: the glove is on the real hand")
            check(grab != nil, "back into view: the glove grabs the far hold")
            if let grab {
                let gained = back.prefix(grab.frame)
                print("alternating reach: start \(grab.start.map { simd_distance($0, reentry) * 100 } ?? -1) cm from re-entry, reach R \(grab.targets.first { $0.holdIndex == 6 }?.reach ?? -1) m, G at grab \(gained.last!.gain), grab with the real palm \(grab.realGap * 100) cm short of the hold, offset \(simd_length(gained.last!.offset) * 100) cm")
                checkStartsInside(lost, Array(gained), "back into view after tracking loss", hold: 6, minimumGain: 1.2, start: grab.start, targets: grab.targets)
                check(grab.realGap > 0.05, "back into view: the glove grabs before the real hand gets there")
            }
        }

        // (i) Empty space (#280). After a departure, a movement not aimed at any hold is not amplified,
        //     so stretching the arm into empty space never shows the glove away from the real hand.
        do {
            let up50 = simd_normalize(SIMD3<Float>(0, sin(50 * Float.pi / 180), -cos(50 * Float.pi / 180)))
            let reachUp = uniform.rayDistance(from: rest0, direction: up50)!.distance
            let hold = ReachBoundaryAmplifier.Hold(center: rest0 + up50 * (reachUp + 0.1 + holdRadius), radius: holdRadius)
            let stretched = rest0 + forward * (0.9 * R)
            func stretchForward(_ amp: inout ReachBoundaryAmplifier, time: inout Double) -> [ReachBoundaryAmplifier.Output] {
                amp.setHolds([hold])
                var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
                letGo(&amp)
                outputs += move(&amp, from: rest0, to: stretched, start: &time, seconds: 1.0)
                return outputs
            }
            var before = ReachBoundaryAmplifier(model: uniform)
            before.configuration.aimFullDegrees = 180; before.configuration.aimNoneDegrees = 180   // no aim rule
            var time = 0.0
            let old = stretchForward(&before, time: &time)
            let oldOffset = old.map { simd_length($0.offset) }.max()!
            check(old.contains { $0.phase == .reaching } && oldOffset > 0.03, "empty space without the aim rule: the glove leaves the hand (\(oldOffset * 100) cm)")
            var amp = ReachBoundaryAmplifier(model: uniform)
            time = 0
            var air = stretchForward(&amp, time: &time)
            check(air.contains { $0.phase == .reaching }, "empty space: the movement still departs")
            check(air.allSatisfy { simd_length($0.offset) < 1e-4 && $0.gain < 1.0001 },
                  "empty space: the glove stays on the real hand (max \(air.map { simd_length($0.offset) }.max()! * 100) cm)")
            // Turning toward the hold brings the amplification back without a jump.
            air += move(&amp, from: stretched, to: hold.center - up50 * holdRadius, start: &time, seconds: 1.0)
            check(air.map { simd_length($0.offset) }.max()! > 0.02, "turning toward the hold: amplified again")
            checkContinuity(air, rate: 0.8, "empty space, then toward the hold")
        }
        // (j) Past a hold without grabbing it (#280): the glove stops at the hold instead of running on
        //     1.3 × into empty space, then comes back onto the real hand.
        do {
            let hold = rest0 + forward * (R + holdRadius)
            let past = rest0 + forward * (R + 2 * holdRadius + 0.15)
            func passHold(_ amp: inout ReachBoundaryAmplifier) -> [ReachBoundaryAmplifier.Output] {
                amp.setHolds([.init(center: hold, radius: holdRadius)])
                var time = 0.0
                var outputs = rest(&amp, at: rest0, start: &time, seconds: 0.5)
                letGo(&amp)
                outputs += move(&amp, from: rest0, to: past, start: &time, seconds: 1.2)
                return outputs + rest(&amp, at: past, start: &time, seconds: 0.3)
            }
            var before = ReachBoundaryAmplifier(model: uniform)
            before.configuration.overshootAllowance = 100
            let old = passHold(&before)
            check(simd_dot(old.last!.offset, forward) > 0.1, "past a hold without the stop: the glove runs on (\(simd_dot(old.last!.offset, forward) * 100) cm)")
            var amp = ReachBoundaryAmplifier(model: uniform)
            let outputs = passHold(&amp)
            let stop = R + holdRadius + amp.configuration.overshootAllowance
            // The offset shrinks at most 0.8 × the hand's step, so the glove may drift past by ~2 cm.
            let passed = outputs.map { simd_dot($0.virtualHand - rest0, forward) - max(stop, simd_dot($0.realHand - rest0, forward)) }.max()!
            print("past a hold: the glove passes the stop point by at most \(passed * 100) cm")
            check(passed < 0.03, "past a hold: the glove stops at the hold (\(passed * 100) cm past)")
            check(simd_length(outputs.last!.offset) < 0.005, "past a hold: the glove is back on the real hand (\(simd_length(outputs.last!.offset) * 100) cm)")
            checkContinuity(outputs, rate: 0.8, "past a hold")
        }
        // (k) Tracking (#280). The first samples after the hand comes back into view can be off, and a
        //     reach starting from one ran the glove ahead: no reach starts for 0.25 s after the hand is
        //     tracked again. A jump between two tracked updates is handled like a loss.
        do {
            let bogus = wallPalm + SIMD3<Float>(0, -0.12, 0.05)
            func comeBack(_ amp: inout ReachBoundaryAmplifier) -> (outputs: [ReachBoundaryAmplifier.Output], start: SIMD3<Float>?) {
                amp.setHolds(wall)
                var time = 0.0
                _ = rest(&amp, at: wallPalm, start: &time, seconds: 0.5)
                time += 1; amp.handNotTracked(time: time)
                // Three off samples where the hand re-enters the view, then the real path up to the next hold.
                var outputs: [ReachBoundaryAmplifier.Output] = []
                for _ in 0..<3 { time += 1.0 / 90; outputs.append(amp.update(hand: bogus, time: time)) }
                var start: SIMD3<Float>?
                outputs += move(&amp, from: wallPalm, to: wallGoal, start: &time, seconds: 1.0) { a, _ in if start == nil { start = a.currentStart } }
                return (outputs, start)
            }
            var before = ReachBoundaryAmplifier(model: uniform)
            before.configuration.reacquireSettleTime = 0
            let old = comeBack(&before)
            check(old.start.map { simd_distance($0, bogus) < 1e-4 } == true, "back into view without settling: the reach starts from the off sample")
            var amp = ReachBoundaryAmplifier(model: uniform)
            let (outputs, start) = comeBack(&amp)
            let settleFrames = Int(amp.configuration.reacquireSettleTime * 90)
            check(outputs.prefix(settleFrames).allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }, "back into view: no reach while the tracking settles")
            guard let departure = outputs.firstIndex(where: { $0.phase == .reaching }), let start else { check(false, "back into view: the reach departs after settling"); return }
            print("back into view: reach starts \(simd_distance(start, bogus) * 100) cm from the off sample, frame \(departure)")
            check(simd_distance(start, bogus) > 0.06, "back into view: the start point is on the real path, not the off sample")
            let step = simd_distance(outputs[departure - 1].realHand, outputs[departure].realHand)
            check(simd_length(outputs[departure].offset) <= 0.8 * step + 1e-4, "back into view: no jump at departure")
            check(outputs.map { simd_length($0.offset) }.max()! > 0.03, "back into view: the reach is amplified")
            checkContinuity(Array(outputs[3...]), rate: 0.8, "back into view")

            // A short loss mid-reach keeps the reach; a jump drops the offset at once and settles again.
            var jump = ReachBoundaryAmplifier(model: uniform)
            jump.setHolds(wall)
            var time = 0.0
            _ = rest(&jump, at: wallPalm, start: &time, seconds: 0.5)
            letGo(&jump)
            let quarter = wallPalm + (wallGoal - wallPalm) * 0.3, halfway = wallPalm + (wallGoal - wallPalm) * 0.5
            var path = move(&jump, from: wallPalm, to: quarter, start: &time, seconds: 0.4)
            jump.handNotTracked(time: time + 0.05)
            time += 0.1
            path += move(&jump, from: quarter, to: halfway, start: &time, seconds: 0.3)
            check(path.last!.phase == .reaching && simd_length(path.last!.offset) > 0.03, "short loss mid-reach: still reaching with an offset")
            checkContinuity(path, rate: 0.8, "short loss mid-reach")
            time += 1.0 / 90
            let jumped = jump.update(hand: halfway + SIMD3<Float>(0.3, 0, 0), time: time)
            check(simd_length(jumped.offset) < 1e-6 && jumped.phase != .reaching, "tracking jump: the offset is dropped, not amplified")
            let after = move(&jump, from: halfway, to: wallGoal, start: &time, seconds: 0.6)
            check(simd_length(after[0].offset) < 1e-6, "back from the jump: the glove is on the real hand")
            check(after.prefix(settleFrames).allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }, "after a jump: no reach while the tracking settles")
            checkContinuity(after, rate: 0.8, "after a jump")
        }

        // MARK: Real measurement pipeline (synthetic fixture raw.json)
        let raw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf: repo.appendingPathComponent("Docs/ReachWorkspaceExamples/assumed/raw.json")))
        let result = try ReachWorkspaceBuilder.build(raw)
        for arm in result.arms {
            let boundary = arm.boundaryModel
            check(boundary != nil && boundary!.isUsable && boundary!.hand == arm.hand.rawValue, "\(arm.hand) arm has a usable boundary model")
            check(boundary!.center == ReachBoundaryVector(arm.assumedRegion!.center!.vector), "boundary uses the assumed-region center")
            print("\(arm.hand): observed bins=\(boundary!.observedBinCount), inferred=\(boundary!.inferredBinCount), center=\(boundary!.center.vector)")
        }
        let encoded = try ReachWorkspaceIO.encoder().encode(result)
        try encoded.write(to: temp.appendingPathComponent("amplification-workspace.json")) // schema key check in Python
        let reloaded = try ReachWorkspaceIO.decodeResult(encoded)
        check(try ReachWorkspaceIO.encoder().encode(reloaded) == encoded, "workspace JSON roundtrip with boundary models")
        check(try ReachWorkspaceBuilder.build(raw).arms.map(\.boundaryModel) == result.arms.map(\.boundaryModel), "deterministic boundary build")
        var mismatched = result; mismatched.arms[0].boundaryModel!.frameID = "other"
        check((try? ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(mismatched))) == nil, "decode rejects a boundary model from another frame")
        // Old files without the new field still load.
        let legacy = try ReachWorkspaceIO.decodeResult(Data(contentsOf: repo.appendingPathComponent("Docs/ReachWorkspaceExamples/assumed/workspace.json")))
        check(legacy.arms.allSatisfy { $0.boundaryModel == nil }, "legacy workspace.json loads without boundary models")
        // Store save/load keeps the model.
        let store = ReachWorkspaceStore(root: temp.appendingPathComponent("store"))
        let receipt = try await store.save(raw, mode: .derived)
        let (_, stored) = try await store.load(temp.appendingPathComponent("store").appendingPathComponent(raw.attemptID))
        check(stored.arms.map(\.boundaryModel) == receipt.result!.arms.map(\.boundaryModel), "store keeps boundary models")

        // The game consumer selects the measured side in the new envelope too.
        for side in ReachAffectedSide.allCases {
            var single = raw; single.schemaVersion = 2; single.measurementProtocol = .affectedThreePlaneV1; single.affectedSide = side
            let healthyIndex = single.arms.firstIndex { $0.hand.rawValue != side.rawValue }!
            single.arms[healthyIndex] = .init(hand: single.arms[healthyIndex].hand, workflowStatus: "notStarted", observations: [], events: [], report: nil)
            let singleResult = try ReachWorkspaceBuilder.build(single)
            let singleJSON = try ReachWorkspaceIO.encoder().encode(singleResult)
            try ReachWorkspaceIO.validate(single)
            _ = try ReachWorkspaceIO.decodeResult(singleJSON)
            check(try ReachBoundaryStore.model(workspaceJSON: singleJSON)?.hand == side.rawValue, "v2 affected boundary reaches game consumer")
            let arm = singleResult.affectedArm!
            let code: Int32 = side == .right ? 1 : 0
            try MeasuredClimbInput.select(hand: side.rawValue, frameID: singleResult.frame!.id, boundary: arm.boundaryModel)
            check(rcReachAmpLoadSelected(code) == 1 && rcReachAmpModelHand() == code, "game uses the displayed arm boundary")
            check(rcReachAmpLoadSelected(1-code) == -1, "game rejects a mismatched selected hand")
            try MeasuredClimbInput.select(hand: side.rawValue, frameID: singleResult.frame!.id, boundary: nil)
            check(rcReachAmpLoadSelected(code) == 0 && rcReachAmpModelHand() == -1, "insufficient new result starts at 1:1 without using an older model")
            check(try ReachBoundaryStore.model(workspaceJSON: singleJSON, hand: single.arms[healthyIndex].hand.rawValue) == nil, "v2 unmeasured side has no game boundary")
        }

        // MARK: Game-side loading and C ABI
        let affected = try ReachBoundaryStore.model(workspaceJSON: encoded)
        check(affected?.hand == result.affectedSide?.rawValue, "affected-side model selected by default")
        var bilateral = try JSONSerialization.jsonObject(with: encoded) as! [String: Any]
        bilateral["schemaVersion"] = 4
        bilateral["measurementProtocol"] = "bilateral-continuous-v1"
        let bilateralJSON = try JSONSerialization.data(withJSONObject: bilateral)
        check(try ReachBoundaryStore.model(workspaceJSON: bilateralJSON, hand: result.affectedSide?.rawValue) == nil,
              "bilateral results require explicit game selection of an arm")
        let root = temp.appendingPathComponent("latest")
        func publish(_ data: Data) throws {
            let attempt = root.appendingPathComponent(UUID().uuidString), revision = UUID().uuidString
            try FileManager.default.createDirectory(at: attempt.appendingPathComponent(revision), withIntermediateDirectories: true)
            try data.write(to: attempt.appendingPathComponent(revision).appendingPathComponent("workspace.json"))
            try JSONSerialization.data(withJSONObject: ["schemaVersion": 1, "revision": revision]).write(to: attempt.appendingPathComponent("current.json"))
        }
        try publish(encoded)
        check(ReachBoundaryStore.latestModel(root: root) == nil, "synthetic or incomplete measurements are not used by the game")
        var object = try JSONSerialization.jsonObject(with: encoded) as! [String: Any]
        object["isSynthetic"] = false; object["workflowStatus"] = "completed"
        try publish(JSONSerialization.data(withJSONObject: object))
        check(ReachBoundaryStore.latestModel(root: root)?.hand == result.affectedSide?.rawValue, "latest completed measurement found")
        ReachAmplificationRuntime.storageRoot = root
        check(rcReachAmpLoadLatest(-1) == 1, "RC_ReachAmpLoadLatest installs a model")
        check(rcReachAmpModelHand() == (result.affectedSide == .left ? 0 : 1), "RC_ReachAmpModelHand reports the affected arm")
        check(rcReachAmpLoadLatest(result.affectedSide == .left ? 1 : 0) == 1, "RC_ReachAmpLoadLatest selects the other arm")
        check(rcReachAmpLoadWorkspaceJSON("not json", -1) == -1, "invalid JSON rejected")
        check(String(data: encoded, encoding: .utf8)!.withCString { rcReachAmpLoadWorkspaceJSON($0, -1) } == 1, "workspace JSON loaded")
        var out = [Float](repeating: 0, count: 4)
        let center = affected!.center.vector
        check(rcReachAmpBoundaryRayDistance(center.x, center.y, center.z, 0, 0, -1, &out) == 1 && out[0] > 0.1, "RC_ReachAmpBoundaryRayDistance forward")
        rcReachAmpConfigure(gmax, 0, 0.01, 0.03)
        check([Float]().withUnsafeBufferPointer { b in [Float]().withUnsafeBufferPointer { r in rcReachAmpSetHolds(b.baseAddress, r.baseAddress, 0) } } == 1, "RC_ReachAmpSetHolds clears holds")
        var phases = Set<Int32>()
        let handStart = center + SIMD3<Float>(0, -0.15, -0.1)
        // Same inputs into a local amplifier: the C ABI must return its offset (virtual − filtered palm).
        var mirror = ReachBoundaryAmplifier(model: affected)
        var largestOffset: Float = 0
        for i in 0..<180 {
            let progress = i < 45 ? 0 : Float(i - 45) / 135 * 0.3
            let p = handStart + SIMD3<Float>(0, 0, -progress)
            phases.insert(rcReachAmpUpdate(p.x, p.y, p.z, Double(i) / 90, 1, &out))
            check(out[0].isFinite && out[1].isFinite && out[2].isFinite && out[3] >= 1, "RC_ReachAmpUpdate output is finite")
            let expected = mirror.update(hand: p, time: Double(i) / 90)
            check(simd_distance(SIMD3<Float>(out[0], out[1], out[2]), expected.offset) < 1e-6 && out[3] == expected.gain,
                  "RC_ReachAmpUpdate returns the offset from the filtered palm, not a position")
            largestOffset = max(largestOffset, simd_length(expected.offset))
        }
        check(phases.contains(1) && phases.contains(2), "C ABI goes through resting and reaching")
        check(largestOffset > 0.01, "C ABI offset grows while reaching")
        _ = rcReachAmpUpdate(1, 2, 3, 2.0, 0, &out)
        check(SIMD3<Float>(out[0], out[1], out[2]) == .zero && out[3] == 1, "untracked hand: zero offset, G = 1")
        rcReachAmpSetHolding(1)
        let heldPhase = rcReachAmpUpdate(handStart.x, handStart.y, handStart.z - 0.3, 2.01, 1, &out)
        check(heldPhase != 2, "RC_ReachAmpSetHolding(1) stops the reach")
        rcReachAmpSetHolding(0)
        rcReachAmpEndReach(); rcReachAmpReset()
#if DEBUG
        check(rcReachAmpShowsDebug() == 1, "debug displays available with the DEBUG condition")
#else
        check(rcReachAmpShowsDebug() == 0, "debug displays off without the DEBUG condition (Release)")
#endif
        check(rcReachAmpUpdate(handStart.x, handStart.y, handStart.z, 10, 1, &out) >= 0 && SIMD3<Float>(out[0], out[1], out[2]) == .zero, "reset drops the offset")
        check(rcReachAmpUpdate(0, 0, 0, 10, 0, nil) == -1, "null output rejected")

        print("PASS paper equations (1)–(4), G(d) ramp, directional boundary (observed/inferred/unknown, smooth, conservative), ray distance, inside/boundary/unknown holds, mid-wall departure with holds above and below, reach start rule (inside the boundary or near the anchor: lap raise, lowering, alternating hands after tracking loss), no-hold boundary target, continuity/release, workspace.json/store integration, latest-measurement loader and C ABI (offset output)")
    }
}
