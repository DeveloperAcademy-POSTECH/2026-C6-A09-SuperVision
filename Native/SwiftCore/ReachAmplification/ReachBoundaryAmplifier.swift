import Foundation
import simd

/// Paretic-hand amplification driven by the measured directional reach boundary.
///
/// Per reach:
/// 1. The start point follows the resting hand. A reach begins when the hand comes
///    `departureDistance` closer to any nearby hold (or, with no holds, farther from the
///    boundary center). With holds it may begin only inside the measured boundary or near
///    where the paretic hand last let go of a hold or rested at one (`limitsReachStart`).
/// 2. At departure every hold gets its own reach R = distance from the start to the
///    measured boundary in that hold's direction (`ReachBoundaryModel.rayDistance`).
///    - Hold inside the boundary (|t| < R − margin): gain 1, no amplification.
///    - Hold on or beyond the boundary: G = Gmax for the whole reach (the paper's constant G).
///    - Hold in an unknown direction: gain 1.
///    With no holds, the boundary crossing along the departure direction is the target.
/// 3. Every frame the paper's equations (1)–(4) run per target with the current G,
///    blended by intent weights (AmplificationDemo behavior). Only movement aimed at a target
///    is amplified, and the glove never passes the target (`aimFullDegrees`, `overshootAllowance`).
/// 4. Touch / grip / time-out ends the reach; the leftover offset fades as the hand moves.
/// Tracking loss or a tracking jump drops the offset; no reach starts until the hand has been
/// tracked again for `reacquireSettleTime`.
///
/// All positions are in the measurement frame (see `ReachBoundaryModel`).
public struct ReachBoundaryAmplifier: Sendable {

    public struct Configuration: Equatable, Sendable {
        /// Constant G during a reach. The paper used 1.4; DYNO uses 1.3 (#280, team decision,
        /// not a validated clinical value).
        public var maxGain: Float = 1.3
        /// G stays 1 until the hand has moved this fraction of R toward the target, then it is
        /// maxGain (0 = from the start point, as in the paper).
        public var onsetFraction: Float = 0
        /// Hold counts as "on the boundary" when |t| ≥ R − margin,
        /// margin = marginBase + marginExtra × (1 − boundary confidence).
        public var marginBase: Float = 0.01
        public var marginExtra: Float = 0.03
        /// Below this speed (m/s) the hand counts as still.
        public var stillSpeed: Float = 0.03
        /// Still this long: the start point follows the hand even after a slow creep.
        public var restTime: Double = 0.3
        /// Coming this much closer to the goal (m) starts a reach.
        public var departureDistance: Float = 0.03
        /// Holds more than this many degrees below the start point never start a reach, so
        /// lowering the hand (e.g. to rest it between grips) is not taken as a reach for a lower
        /// hold. The courses only ask for reaches up, up-forward and forward.
        public var lowestDepartureElevationDegrees: Float = -30
        /// With holds, a reach may start only
        /// - inside the measured boundary, at least `insideStartMargin` (m) in from it, or
        /// - within `startAnchorRadius` (m) of the start anchor: where the paretic hand let go of
        ///   a hold, or rested (`restTime`) with the glove within `anchorHoldDistance` (m) of a
        ///   hold's surface.
        /// Outside the boundary (e.g. the lap) R would be 0 and G would jump to Gmax at once, so
        /// the start point keeps following the hand there. A hand lowered out of view and raised
        /// again therefore starts its reach where it comes inside the boundary. This only decides
        /// whether a movement is a reach; the start point stays where the hand really was.
        /// false = start anywhere.
        public var limitsReachStart = true
        public var insideStartMargin: Float = 0.02
        public var startAnchorRadius: Float = 0.2
        public var anchorHoldDistance: Float = 0.1
        /// No update for this long (s) = the hand was out of view.
        public var lossGap: Double = 0.2
        /// The palm moving more than this (m) between two tracked updates is a tracking jump, not a
        /// movement (13.5 m/s at 90 Hz). It is handled like a loss. Same value as the grips'
        /// `maximumStep`, so a jump that drops a grip also drops the offset.
        public var maximumStep: Float = 0.15
        /// After the hand comes back into view, or after a jump, no reach starts for this long (s).
        /// The start point keeps following the hand meanwhile. The first samples after the hand
        /// re-enters the view are often off, and a reach starting from one ran the glove ahead (#280).
        public var reacquireSettleTime: Double = 0.25
        /// Only movement aimed at a target is amplified (#280). The angle between the hand's movement
        /// since the start and the start→target direction decides: full amplification within
        /// `aimFullDegrees`, none beyond `aimNoneDegrees`, smooth between. Before, any movement after
        /// a departure was amplified, so stretching the arm into empty space showed the paretic glove
        /// beyond the unaffected hand. Unvalidated engineering values.
        public var aimFullDegrees: Float = 25
        public var aimNoneDegrees: Float = 45
        /// Along the reach the glove stops this far (m) past a hold's center (or past the boundary
        /// target). Beyond it the glove comes back to the real hand instead of running on into empty
        /// space, e.g. when the hand goes past a hold without grabbing it (#280).
        public var overshootAllowance: Float = 0.02
        /// A reach without touch/grip ends after this time (s).
        public var missTimeout: Double = 5
        /// Intent weights (AmplificationDemo defaults).
        public var intentSharpness: Float = 40
        public var intentMinimumMovement: Float = 0.03
        /// The offset may change per frame by at most this × the real hand movement.
        /// The glove then never moves faster than (1 + rate) × the hand. nil = no limit.
        public var maxOffsetChangeRate: Float? = 0.8
        /// After a reach the offset shrinks by this × the distance the hand moves.
        public var releaseRate: Float = 1
        /// Holds farther than this from the start are not targets.
        public var maximumHoldDistance: Float = 1.2
        /// R smaller than this is raised to it, so G never jumps at departure.
        public var minimumReach: Float = 0.05
        /// With no holds, use the boundary crossing along the departure direction as target.
        public var useBoundaryTargetWithoutHolds = true
        public init() {}
    }

    public struct Hold: Equatable, Sendable {
        public var center: SIMD3<Float>
        public var radius: Float
        public init(center: SIMD3<Float>, radius: Float) { self.center = center; self.radius = radius }
    }

    public enum Phase: Int32, Sendable { case idle = 0, resting = 1, reaching = 2 }

    /// One target of the current reach, fixed at departure.
    public struct Target: Equatable, Sendable {
        /// Point the palm should reach (hold surface facing the start, or the boundary crossing).
        public var position: SIMD3<Float>
        /// Boundary distance from the start in this direction (nil = unknown direction).
        public var reach: Float?
        public var confidence: Float
        /// Gmax for amplifiable targets, 1 otherwise.
        public var maxGain: Float
        /// Index into `holds`, or nil for the boundary target.
        public var holdIndex: Int?
        /// The glove goes no farther than this from the start along the start→target direction:
        /// the hold's center (or the boundary target) plus `overshootAllowance`.
        public var stopDistance: Float
        public var isAmplifiable: Bool { maxGain > 1 }
    }

    public struct Output: Equatable, Sendable {
        public var realHand: SIMD3<Float>
        public var virtualHand: SIMD3<Float>
        /// Intent-weighted current G (1 when no amplification applies).
        public var gain: Float
        public var phase: Phase
        public var offset: SIMD3<Float> { virtualHand - realHand }
    }

    private struct Reach: Sendable {
        var start: SIMD3<Float>
        var startTime: Double
        var targets: [Target]
    }
    private struct Release: Sendable {
        var offset: SIMD3<Float>
        var remaining: Float
        var lastReal: SIMD3<Float>?
    }
    private enum Stage: Sendable { case idle, resting(SIMD3<Float>?), reaching(Reach) }

    public var configuration: Configuration
    public private(set) var model: ReachBoundaryModel?
    public private(set) var holds: [Hold] = []
    public var filter = ReachOneEuroFilter()

    private var stage: Stage = .idle
    private var release: Release?
    /// Offset frozen while the virtual hand holds a hold (see `beginHold`).
    private var heldOffset: SIMD3<Float>?
    private var lastOutput: Output?
    private var lastTrackedTime: Double?
    /// Last tracked palm as given (unfiltered), for spotting tracking jumps.
    private var lastRaw: SIMD3<Float>?
    /// The hand was reported untracked since the last tracked update.
    private var interrupted = false
    /// No reach starts before this time (see `Configuration.reacquireSettleTime`).
    private var settledAt: Double?
    private var lastSample: (position: SIMD3<Float>, time: Double)?
    private var stillSince: Double?
    /// Real (filtered) palm where the paretic hand last let go of a hold or rested at one
    /// (see `Configuration.limitsReachStart`). Cleared by `reset`.
    private var startAnchor: SIMD3<Float>?

    public init(configuration: Configuration = .init(), model: ReachBoundaryModel? = nil) {
        self.configuration = configuration
        self.model = model?.isUsable == true ? model : nil
    }

    // MARK: - State for the app

    public var phase: Phase {
        switch stage {
        case .idle: .idle
        case .resting: .resting
        case .reaching: .reaching
        }
    }
    /// Targets of the reach in progress (empty when not reaching).
    public var currentTargets: [Target] {
        if case .reaching(let reach) = stage { return reach.targets }
        return []
    }
    /// Start point of the reach in progress (paper's x₀), nil when not reaching.
    public var currentStart: SIMD3<Float>? {
        if case .reaching(let reach) = stage { return reach.start }
        return nil
    }

    // MARK: - Inputs

    /// Unusable models are ignored (no amplification). Starts over.
    public mutating func setModel(_ model: ReachBoundaryModel?) {
        self.model = model?.isUsable == true ? model : nil
        reset()
    }

    /// Holds moved or changed. Ignored during a reach, so targets never move under the hand.
    @discardableResult
    public mutating func setHolds(_ holds: [Hold]) -> Bool {
        if case .reaching = stage { return false }
        self.holds = holds.filter { $0.center.x.isFinite && $0.center.y.isFinite && $0.center.z.isFinite && $0.radius.isFinite && $0.radius >= 0 }
        return true
    }

    /// True while the offset is frozen for a held hold.
    public var isHolding: Bool { heldOffset != nil }

    /// Two-hand holds: height (measurement frame, m) of the unaffected palm, or nil for none.
    /// While set, amplification never lifts the virtual palm above max(real palm, this height):
    /// two hands raised level show level gloves, and a lower paretic hand is lifted at most up
    /// to the unaffected one. The offset still changes only as fast as the rate limit allows,
    /// so setting or clearing it never moves the glove by itself. Not cleared by `reset`.
    public var virtualCeilingY: Float?

    /// Two-hand holds, with `virtualCeilingY` set: a paretic palm below the unaffected one is
    /// shown at the unaffected palm's height, whatever the gain, boundary or reach state. Both
    /// hands then reach the hold level. The glove still gets there only through the rate limit
    /// (at most 1.8 × the hand's speed), so a hand that does not move is not lifted.
    public private(set) var matchesCeilingHeight = false

    /// Unaffected palm height for a two-hand hold (nil = none) and whether the paretic glove is
    /// lifted to it. Turning the lift off, or removing the limit, hands the glove's current offset
    /// to the usual fade, so the glove returns to the real hand as it moves instead of dropping
    /// or jumping. Only changing the height goes through the rate limit as before.
    public mutating func setTwoHandHeight(_ height: Float?, matches: Bool) {
        let limited = virtualCeilingY != nil
        let lifted = limited && matchesCeilingHeight
        virtualCeilingY = height
        matchesCeilingHeight = height != nil && matches
        // The glove shown last was shaped by the limit. While resting, a fade the limit was holding
        // back would otherwise reappear in one frame once the limit is gone (#280).
        guard limited, height == nil || (lifted && !matchesCeilingHeight), heldOffset == nil, let last = lastOutput else { return }
        if case .reaching = stage { return }
        release = simd_length(last.offset) > 1e-6 ? Release(offset: last.offset, remaining: simd_length(last.offset), lastReal: nil) : nil
    }

    /// The virtual hand grabbed a hold. The reach ends and the current offset stays FIXED
    /// while holding, so the glove stays on the hold as the hand pulls (the hold and the
    /// hand move together while climbing). No new reach starts until `endHold`.
    public mutating func beginHold() {
        guard heldOffset == nil else { return }
        heldOffset = lastOutput?.offset ?? .zero
        release = nil
        stage = .resting(nil)
    }

    /// The hold was released: the frozen offset fades as the hand moves (no jump).
    /// The next reach may start near here (see `Configuration.limitsReachStart`).
    public mutating func endHold() {
        guard let held = heldOffset else { return }
        heldOffset = nil
        startAnchor = lastOutput?.realHand
        if simd_length(held) > 1e-6 { release = Release(offset: held, remaining: simd_length(held), lastReal: nil) }
        stage = .resting(nil)
    }

    /// Clears the filter and any offset: the virtual hand goes back onto the real one.
    public mutating func reset() {
        stage = .idle
        release = nil
        heldOffset = nil
        lastOutput = nil
        lastTrackedTime = nil
        lastRaw = nil
        interrupted = false
        settledAt = nil
        lastSample = nil
        stillSince = nil
        startAnchor = nil
        filter.reset()
    }

    /// The virtual hand touched or gripped a hold, or the app ends the reach.
    /// The leftover offset fades as the hand moves.
    public mutating func endReach() {
        guard case .reaching = stage else { return }
        if let last = lastOutput, simd_length(last.offset) > 1e-6 {
            release = Release(offset: last.offset, remaining: simd_length(last.offset), lastReal: nil)
        }
        stage = .resting(nil)
    }

    /// Hand not tracked at `time`. After `lossGap` the reach is over and the offset is dropped.
    /// Either way no reach starts until the hand has been tracked again for `reacquireSettleTime`.
    public mutating func handNotTracked(time: Double) {
        interrupted = true
        guard let last = lastTrackedTime, time - last > configuration.lossGap else { return }
        reset()
    }

    /// Paretic hand tracked: its real position (palm) at `time` (seconds, monotonic).
    public mutating func update(hand raw: SIMD3<Float>, time: Double) -> Output {
        guard raw.x.isFinite, raw.y.isFinite, raw.z.isFinite, time.isFinite else {
            return lastOutput ?? Output(realHand: raw, virtualHand: raw, gain: 1, phase: phase)
        }
        if let last = lastTrackedTime, time - last > configuration.lossGap {
            reset()
        } else if let previous = lastRaw, simd_distance(raw, previous) > configuration.maximumStep {
            // Tracking jump: drop the offset like a loss instead of amplifying the jump (#280).
            reset()
        }
        if lastTrackedTime == nil || interrupted {
            // Just (re)acquired: let the tracking settle before a reach may start.
            settledAt = time + configuration.reacquireSettleTime
            interrupted = false
        }
        lastTrackedTime = time
        lastRaw = raw
        let real = filter.filter(raw, timestamp: time)
        if let held = heldOffset {
            // Holding: fixed offset, no departure detection, no limiter.
            lastSample = (real, time); stillSince = nil
            let output = Output(realHand: real, virtualHand: real + held, gain: 1, phase: phase)
            lastOutput = output
            return output
        }
        advance(real: real, time: time)

        var gain: Float = 1
        var offset = SIMD3<Float>.zero
        if case .reaching(let reach) = stage {
            let result = amplified(reach: reach, hand: real)
            gain = result.gain
            offset = limitedOffset(belowCeiling(result.position + fadingReleaseOffset(at: real) - real, real: real), real: real)
        } else {
            let fading = fadingReleaseOffset(at: real)
            // With a ceiling, a leftover offset above it comes down through the rate limit too.
            offset = virtualCeilingY == nil ? fading : limitedOffset(belowCeiling(fading, real: real), real: real)
        }
        offset = notRisingAboveCeiling(offset, real: real)
        let output = Output(realHand: real, virtualHand: real + offset, gain: gain, phase: phase)
        lastOutput = output
        return output
    }

    // MARK: - Targets

    /// Targets for a reach that starts at `start` heading along `direction`.
    /// Exposed for tests and hold-placement tools.
    public func targets(start: SIMD3<Float>, direction: SIMD3<Float>) -> [Target] {
        guard let model else { return [] }
        let c = configuration
        var targets: [Target] = []
        for (index, hold) in holds.enumerated() {
            let toCenter = hold.center - start
            let centerDistance = simd_length(toCenter)
            guard centerDistance > hold.radius + 1e-3, centerDistance <= c.maximumHoldDistance else { continue }
            let tHat = toCenter / centerDistance
            let surface = hold.center - tHat * hold.radius
            let holdDistance = centerDistance - hold.radius
            let stop = centerDistance + c.overshootAllowance
            guard let boundary = model.rayDistance(from: start, direction: tHat) else {
                targets.append(.init(position: surface, reach: nil, confidence: 0, maxGain: 1, holdIndex: index, stopDistance: stop))
                continue
            }
            let margin = c.marginBase + c.marginExtra * (1 - boundary.confidence)
            let amplifiable = holdDistance >= boundary.distance - margin
            targets.append(.init(position: surface, reach: max(boundary.distance, c.minimumReach), confidence: boundary.confidence,
                                 maxGain: amplifiable ? max(1, c.maxGain) : 1, holdIndex: index, stopDistance: stop))
        }
        if holds.isEmpty, c.useBoundaryTargetWithoutHolds, simd_length(direction) > 1e-6,
           let boundary = model.rayDistance(from: start, direction: direction) {
            let reach = max(boundary.distance, c.minimumReach)
            targets.append(.init(position: start + simd_normalize(direction) * reach, reach: reach,
                                 confidence: boundary.confidence, maxGain: max(1, c.maxGain), holdIndex: nil,
                                 stopDistance: reach + c.overshootAllowance))
        }
        return targets
    }

    // MARK: - Flow

    private mutating func advance(real: SIMD3<Float>, time: Double) {
        let still = stillTime(at: real, time: time)
        switch stage {
        case .idle:
            stage = .resting(real)
        case .resting(let start):
            if still >= configuration.restTime, isGloveNearHold(hand: real) { startAnchor = real }
            // Not a place a reach starts from (e.g. the lap), or tracking just came back: keep
            // following the real hand.
            guard let start, mayStartReach(from: start), time >= settledAt ?? -.infinity else { stage = .resting(real); return }
            let approach = approachDistance(from: start, to: real)
            if model != nil, approach > configuration.departureDistance {
                let targets = targets(start: start, direction: real - start)
                stage = .reaching(Reach(start: start, startTime: time, targets: targets))
            } else if approach <= 0 || still >= configuration.restTime {
                stage = .resting(real)
            }
        case .reaching(let reach):
            if time - reach.startTime > configuration.missTimeout { endReach() }
        }
    }

    /// How much closer to the goal the hand came since `start`.
    /// Holds: the most it came closer to any one nearby hold. (The demo used the holds'
    /// middle, but on a climbing wall there are holds above and below the hand, so the
    /// middle sits at the hand and a reach up never came closer to it.)
    /// Holds well below the start are skipped (`lowestDepartureElevationDegrees`).
    /// No holds: away from the boundary center.
    private func approachDistance(from start: SIMD3<Float>, to hand: SIMD3<Float>) -> Float {
        let lowest = sin(configuration.lowestDepartureElevationDegrees * .pi / 180)
        let nearby = holds.filter {
            let distance = simd_distance($0.center, start)
            return distance <= configuration.maximumHoldDistance && distance > 1e-4 && ($0.center.y - start.y) / distance >= lowest
        }
        if let approach = nearby.map({ simd_distance(start, $0.center) - simd_distance(hand, $0.center) }).max() {
            return approach
        }
        guard holds.isEmpty, let center = model?.center.vector else { return 0 }
        return simd_distance(hand, center) - simd_distance(start, center)
    }

    /// Whether a reach may start at `start` (see `Configuration.limitsReachStart`).
    /// Only decides whether the movement counts as a reach; `start` itself is never moved.
    private func mayStartReach(from start: SIMD3<Float>) -> Bool {
        guard configuration.limitsReachStart, !holds.isEmpty else { return true }
        if isInsideBoundary(start) { return true }
        guard let startAnchor else { return false }
        return simd_distance(start, startAnchor) <= configuration.startAnchorRadius
    }

    /// `point` is at least `insideStartMargin` inside the measured boundary.
    /// An unknown direction counts as not inside.
    private func isInsideBoundary(_ point: SIMD3<Float>) -> Bool {
        guard let model else { return false }
        let delta = point - model.center.vector
        let distance = simd_length(delta)
        guard distance > 1e-4 else { return true }
        guard let boundary = model.radius(toward: delta) else { return false }
        return distance <= boundary.radius - configuration.insideStartMargin
    }

    /// The glove (real hand + current offset) is within `anchorHoldDistance` of a hold's surface.
    private func isGloveNearHold(hand: SIMD3<Float>) -> Bool {
        let glove = hand + (lastOutput?.offset ?? .zero)
        return holds.contains { simd_distance(glove, $0.center) - $0.radius <= configuration.anchorHoldDistance }
    }

    /// Paper equations (1)–(4) per target with the reach's constant G, blended by intent weights.
    /// Each target's part is scaled by how well the movement aims at it (`aim`), and the glove stops
    /// at the target's `stopDistance` along the reach.
    private func amplified(reach: Reach, hand: SIMD3<Float>) -> (position: SIMD3<Float>, gain: Float) {
        guard !reach.targets.isEmpty else { return (hand, 1) }
        let c = configuration
        let weights = ReachPaperAmplifier.intentWeights(start: reach.start, hand: hand, targets: reach.targets.map(\.position),
                                                        sharpness: c.intentSharpness, minimumMovement: c.intentMinimumMovement)
        var offset = SIMD3<Float>.zero
        var gain: Float = 0
        let movement = hand - reach.start
        for (target, weight) in zip(reach.targets, weights) {
            var g: Float = 1
            let t = target.position - reach.start
            let length = simd_length(t)
            if target.isAmplifiable, let r = target.reach, length > 1e-3 {
                let tHat = t / length
                let progress = simd_dot(movement, tHat)
                let full = ReachPaperAmplifier.reachGain(progress: progress, reach: r, maxGain: target.maxGain,
                                                         onsetFraction: c.onsetFraction)
                let aim = aim(movement: movement, toward: tHat)
                g = 1 + (full - 1) * aim
                if weight > 0, aim > 0, full > 1 {
                    var virtual = ReachPaperAmplifier.amplify(start: reach.start, hand: hand, target: target.position, gain: full)
                    // Never past the target: beyond it the glove only goes as far as the real hand.
                    let along = simd_dot(virtual - reach.start, tHat)
                    let stop = max(target.stopDistance, progress)
                    if along > stop { virtual -= (along - stop) * tHat }
                    offset += weight * aim * (virtual - hand)
                }
            }
            gain += weight * g
        }
        return (hand + offset, gain)
    }

    /// 1 when the movement since the start points at the target (within `aimFullDegrees`), 0 beyond
    /// `aimNoneDegrees`, smooth between. A hand that has not moved counts as aimed: its offset is 0.
    private func aim(movement: SIMD3<Float>, toward tHat: SIMD3<Float>) -> Float {
        let distance = simd_length(movement)
        let full = cos(configuration.aimFullDegrees * .pi / 180), none = cos(configuration.aimNoneDegrees * .pi / 180)
        guard distance > 1e-4, full > none else { return 1 }
        let x = simd_clamp((simd_dot(movement / distance, tHat) - none) / (full - none), 0, 1)
        return x * x * (3 - 2 * x)
    }

    /// Seconds the hand has been still (0 while it moves).
    private mutating func stillTime(at position: SIMD3<Float>, time: Double) -> Double {
        defer { lastSample = (position, time) }
        guard let last = lastSample, time > last.time else { return 0 }
        let speed = simd_distance(position, last.position) / Float(time - last.time)
        stillSince = speed < configuration.stillSpeed ? (stillSince ?? time) : nil
        return stillSince.map { time - $0 } ?? 0
    }

    /// `offset` with its upward part cut so the virtual palm stays at or below `virtualCeilingY`
    /// (or at the real palm when that is already higher). Sideways, depth and downward parts stay.
    private func belowCeiling(_ offset: SIMD3<Float>, real: SIMD3<Float>) -> SIMD3<Float> {
        guard let ceiling = virtualCeilingY, ceiling.isFinite else { return offset }
        var limited = offset
        let room = max(0, ceiling - real.y)
        limited.y = matchesCeilingHeight ? room : min(offset.y, room)
        return limited
    }

    /// The rate limit lets the offset shrink only 0.8 × the hand's step, so a hand rising toward
    /// the ceiling would carry the glove past it. A glove that was at or below the ceiling stops
    /// there instead. A glove already above it (ceiling just set, or the unaffected hand is
    /// lower) is left to the rate limit: it keeps moving with the hand and comes down gradually,
    /// never hanging in place.
    private func notRisingAboveCeiling(_ offset: SIMD3<Float>, real: SIMD3<Float>) -> SIMD3<Float> {
        guard let ceiling = virtualCeilingY, ceiling.isFinite, let last = lastOutput else { return offset }
        let room = max(0, ceiling - real.y)
        guard offset.y > room, last.virtualHand.y <= max(ceiling, last.realHand.y) + 1e-4 else { return offset }
        var limited = offset
        limited.y = room
        return limited
    }

    /// Moves the offset toward `wanted` by no more than rate × the real hand's movement.
    private func limitedOffset(_ wanted: SIMD3<Float>, real: SIMD3<Float>) -> SIMD3<Float> {
        guard let rate = configuration.maxOffsetChangeRate, let last = lastOutput else { return wanted }
        let previous = last.offset
        let change = wanted - previous
        let allowed = rate * simd_distance(real, last.realHand)
        let size = simd_length(change)
        guard size > allowed, size > 1e-9 else { return wanted }
        return previous + change * (allowed / size)
    }

    /// Current part of the released offset; shrinks with every bit the hand moves.
    private mutating func fadingReleaseOffset(at real: SIMD3<Float>) -> SIMD3<Float> {
        guard var release else { return .zero }
        if let last = release.lastReal {
            release.remaining = max(0, release.remaining - simd_distance(real, last) * configuration.releaseRate)
        }
        release.lastReal = real
        let full = simd_length(release.offset)
        let scale = full > 1e-6 ? release.remaining / full : 0
        self.release = scale <= 0.001 ? nil : release
        return release.offset * scale
    }
}
