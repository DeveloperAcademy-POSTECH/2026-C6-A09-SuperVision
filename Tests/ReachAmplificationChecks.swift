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

        // MARK: G(d) ramp
        check(ReachPaperAmplifier.rampedGain(progress: 0, reach: 0.4, maxGain: 1.4) == 1, "G = 1 at the start point")
        check(near(ReachPaperAmplifier.rampedGain(progress: 0.2, reach: 0.4, maxGain: 1.4), 1.2, 1e-5), "G halfway")
        check(ReachPaperAmplifier.rampedGain(progress: 0.4, reach: 0.4, maxGain: 1.4) == 1.4, "G = Gmax at the boundary")
        check(ReachPaperAmplifier.rampedGain(progress: 0.28, reach: 0.4, maxGain: 1.4, onsetFraction: 0.75) == 1, "onset fraction keeps G = 1 inside")
        var previousGain: Float = 1
        for i in 0...100 {
            let g = ReachPaperAmplifier.rampedGain(progress: Float(i) * 0.005, reach: 0.4, maxGain: 1.4)
            check(g >= previousGain - 1e-6, "G(d) is monotonic"); previousGain = g
        }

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
            check(!reaching.isEmpty && reaching.first!.gain < 1.05, "G ≈ 1 right after departure")
            check(reaching.map(\.gain).max()! > 1.3, "G grows toward the boundary")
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
            check(outputs.last!.gain > 1.3 && simd_dot(outputs.last!.offset, forward) > 0.03, "amplified toward the boundary without holds")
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
                let g = ReachPaperAmplifier.rampedGain(progress: progress, reach: reach, maxGain: 1.4)
                let expected = ReachPaperAmplifier.amplify(start: startPoint, hand: output.realHand, target: targetPoint, gain: g)
                check(simd_distance(output.virtualHand, expected) < 0.002, "single-target output matches equations (1)–(4) with G(d)")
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
            check(outputs.map(\.gain).max()! > 1.3 && outputs.map { simd_length($0.offset) }.max()! > 0.03, "mid-wall reach is amplified")
            checkContinuity(outputs, rate: 0.8, "mid-wall reach")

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
        // (h) Where a reach may start. Raising the hand from the lap (outside the measured boundary,
        //     nothing let go of yet) used to be amplified from there, so the glove ran far ahead.
        //     Now a reach starts only near the start anchor (where the hand let go of a hold or
        //     rested at one), and the start point is never moved onto it.
        do {
            let lap = c + SIMD3<Float>(0.05, -0.5, 0.15)
            check(uniform.rayDistance(from: lap, direction: wallGoal - lap)?.distance == 0, "lap setup: the lap is outside the measured boundary")
            func raise(_ amp: inout ReachBoundaryAmplifier, time: inout Double) -> [ReachBoundaryAmplifier.Output] {
                rest(&amp, at: lap, start: &time, seconds: 0.5) + move(&amp, from: lap, to: wallGoal, start: &time, seconds: 1.0)
            }
            func isOneToOne(_ outputs: [ReachBoundaryAmplifier.Output]) -> Bool {
                outputs.allSatisfy { $0.phase != .reaching && simd_length($0.offset) < 1e-6 }
            }

            var anywhere = ReachBoundaryAmplifier(model: uniform)
            anywhere.configuration.limitsReachStart = false
            anywhere.setHolds(wall)
            var time = 0.0
            check(raise(&anywhere, time: &time).map { simd_length($0.offset) }.max()! > 0.1, "without the start rule a raise from the lap is amplified")

            var amp = ReachBoundaryAmplifier(model: uniform)
            amp.setHolds(wall)
            time = 0
            check(isOneToOne(raise(&amp, time: &time)), "raise from the lap is 1:1 (nothing let go of, no rest at a hold)")
            // Resting at the hold sets the anchor: the next reach starts there and is amplified.
            let rested = rest(&amp, at: wallGoal, start: &time, seconds: 0.5)
            let reach = move(&amp, from: wallGoal, to: wall[6].center + [0, 0, 0.06], start: &time, seconds: 1.0)
            check(reach.contains { $0.phase == .reaching } && reach.map { simd_length($0.offset) }.max()! > 0.02, "after resting at a hold the next reach is amplified")
            check(amp.currentStart.map { s in (rested + reach).contains { simd_distance($0.realHand, s) < 1e-5 } } == true, "the start point is a real hand position")
            checkContinuity(rested + reach, rate: 0.8, "reach after resting at a hold")

            // Let go of a high hold, then lower the hand to the lap: the raise toward another hold
            // stays far from where it let go, so it is 1:1 again. (Coming back within
            // startAnchorRadius of that point would allow a reach again, from there.)
            let highPalm = wall[6].center + [0, 0, 0.06]
            check((0...20).allSatisfy { simd_distance(lap + (wallGoal - lap) * (Float($0) / 20), highPalm) > 0.2 }, "lowering setup: the raise stays away from where the hand let go")
            var lowered = ReachBoundaryAmplifier(model: uniform)
            lowered.setHolds(wall)
            time = 0
            _ = rest(&lowered, at: highPalm, start: &time, seconds: 0.5)
            letGo(&lowered)
            _ = move(&lowered, from: highPalm, to: highPalm + [0, 0, 0.3], start: &time, seconds: 0.6)
            _ = move(&lowered, from: highPalm + [0, 0, 0.3], to: lap, start: &time, seconds: 1.0)
            check(isOneToOne(raise(&lowered, time: &time)), "raise after lowering the hand away from the wall is 1:1")

            // Tracking lost for longer than lossGap: the anchor goes with everything else.
            var lost = ReachBoundaryAmplifier(model: uniform)
            lost.setHolds(wall)
            time = 0
            _ = rest(&lost, at: wallPalm, start: &time, seconds: 0.5)
            letGo(&lost)
            time += 0.5
            lost.handNotTracked(time: time)
            check(isOneToOne(raise(&lost, time: &time)), "raise back into view after tracking loss is 1:1")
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
        check(affected?.hand == result.affectedSide.rawValue, "affected-side model selected by default")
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
        check(ReachBoundaryStore.latestModel(root: root)?.hand == result.affectedSide.rawValue, "latest completed measurement found")
        ReachAmplificationRuntime.storageRoot = root
        check(rcReachAmpLoadLatest(-1) == 1, "RC_ReachAmpLoadLatest installs a model")
        check(rcReachAmpModelHand() == (result.affectedSide == .left ? 0 : 1), "RC_ReachAmpModelHand reports the affected arm")
        check(rcReachAmpLoadLatest(result.affectedSide == .left ? 1 : 0) == 1, "RC_ReachAmpLoadLatest selects the other arm")
        check(rcReachAmpLoadWorkspaceJSON("not json", -1) == -1, "invalid JSON rejected")
        check(String(data: encoded, encoding: .utf8)!.withCString { rcReachAmpLoadWorkspaceJSON($0, -1) } == 1, "workspace JSON loaded")
        var out = [Float](repeating: 0, count: 4)
        let center = affected!.center.vector
        check(rcReachAmpBoundaryRayDistance(center.x, center.y, center.z, 0, 0, -1, &out) == 1 && out[0] > 0.1, "RC_ReachAmpBoundaryRayDistance forward")
        rcReachAmpConfigure(1.4, 0, 0.01, 0.03)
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
        check(rcReachAmpUpdate(handStart.x, handStart.y, handStart.z, 10, 1, &out) >= 0 && SIMD3<Float>(out[0], out[1], out[2]) == .zero, "reset drops the offset")
        check(rcReachAmpUpdate(0, 0, 0, 10, 0, nil) == -1, "null output rejected")

        print("PASS paper equations (1)–(4), G(d) ramp, directional boundary (observed/inferred/unknown, smooth, conservative), ray distance, inside/boundary/unknown holds, mid-wall departure with holds above and below, reach start rule (lap raise, lowering, tracking loss), no-hold boundary target, continuity/release, workspace.json/store integration, latest-measurement loader and C ABI (offset output)")
    }
}
