import Foundation
import simd

// Ported from Rehabilitation/ReachAmplification (AmplificationDemo). Pure math, no state.

/// Goal-oriented reach amplification from
/// Rubio Ballester et al., "The visual amplification of goal-oriented movements
/// counteracts acquired non-use in hemiparetic stroke patients", JNER 2015 (12:50).
///
///     me = m · G                    (1) extent amplification
///     mp = (t̂ · me) t̂               (2) projection onto the target direction
///     ma = α · mp + (1 − α) · me    (3) blend of accuracy and extent amplification
///     α  = |mp| / (|t| · G)         (4)
///
/// m: real hand displacement from the start position
/// t: vector from the start position to the target
/// G: extent gain, constant during a reach as in the paper (paper 1.4, DYNO 1.3; see `reachGain`).
///    The paper raised the amplification gradually across trials, not within one; the game
///    does that by raising Gmax with play time (ReachAmplificationLink.gainRampSeconds).
public enum ReachPaperAmplifier {

    /// Virtual hand position from the paper's equations (1)–(4).
    /// A gain of 1 or less returns `hand` unchanged (no accuracy blend either).
    /// No overshoot limit: paper equations only (`ReachBoundaryAmplifier` stops the glove at the target).
    public static func amplify(start: SIMD3<Float>, hand: SIMD3<Float>, target: SIMD3<Float>, gain: Float) -> SIMD3<Float> {
        guard gain > 1 else { return hand }
        let t = target - start
        let targetDistance = simd_length(t)
        guard targetDistance > 1e-3 else { return hand }
        let tHat = t / targetDistance
        let m = hand - start
        let me = m * gain                                                   // (1)
        let mp = simd_dot(tHat, me) * tHat                                  // (2)
        let alpha = simd_clamp(simd_length(mp) / (targetDistance * gain), 0, 1) // (4)
        let ma = alpha * mp + (1 - alpha) * me                              // (3)
        return start + ma
    }

    /// Gain for one target during a reach: the paper's constant G.
    ///
    ///     G(d) = 1       d ≤ onsetFraction · R   (not yet moving toward the target)
    ///     G(d) = Gmax    d > onsetFraction · R
    ///
    /// d: progress toward the target (m · t̂), R: reach in that direction.
    /// With onsetFraction 0 (default) G is Gmax as soon as the hand moves toward the target.
    /// The glove still never jumps: `ReachBoundaryAmplifier` limits how fast the offset grows.
    public static func reachGain(progress d: Float, reach: Float, maxGain: Float, onsetFraction: Float = 0) -> Float {
        guard maxGain > 1, d > onsetFraction * max(reach, 1e-3) else { return 1 }
        return maxGain
    }

    /// How likely the patient is reaching for each target, from the movement direction.
    /// Softmax over the cosine between the movement and each start→target direction.
    /// Below `minimumMovement` (m) the weights fade toward equal. Not in the paper.
    public static func intentWeights(start: SIMD3<Float>, hand: SIMD3<Float>, targets: [SIMD3<Float>],
                                     sharpness: Float = 40, minimumMovement: Float = 0.03) -> [Float] {
        guard !targets.isEmpty else { return [] }
        let uniform = [Float](repeating: 1 / Float(targets.count), count: targets.count)
        let m = hand - start
        let distance = simd_length(m)
        guard distance > 1e-4 else { return uniform }
        let direction = m / distance
        let scores = targets.map { target -> Float in
            let t = target - start
            let length = simd_length(t)
            guard length > 1e-3 else { return -1 }
            return simd_dot(direction, t / length)
        }
        let best = scores.max() ?? 0
        let exps = scores.map { exp(sharpness * ($0 - best)) }
        let total = exps.reduce(0, +)
        let confidence = simd_clamp(distance / max(minimumMovement, 1e-4), 0, 1)
        return zip(uniform, exps).map { simd_mix($0, $1 / total, confidence) }
    }
}

/// One Euro Filter (Casiez et al., CHI 2012) for 3D positions.
/// Amplification multiplies tremor by G too, so the real hand is filtered first.
public struct ReachOneEuroFilter: Sendable {
    public var minCutoff: Float
    public var beta: Float
    public var derivativeCutoff: Float
    private var previousValue: SIMD3<Float>?
    private var previousDerivative = SIMD3<Float>.zero
    private var previousTime: Double?

    public init(minCutoff: Float = 1.0, beta: Float = 0.5, derivativeCutoff: Float = 1.0) {
        self.minCutoff = minCutoff
        self.beta = beta
        self.derivativeCutoff = derivativeCutoff
    }

    public mutating func reset() {
        previousValue = nil
        previousDerivative = .zero
        previousTime = nil
    }

    public mutating func filter(_ value: SIMD3<Float>, timestamp: Double) -> SIMD3<Float> {
        guard let lastValue = previousValue, let lastTime = previousTime else {
            previousValue = value
            previousTime = timestamp
            return value
        }
        let dt = Float(timestamp - lastTime)
        guard dt > 0 else { return lastValue }
        let rawDerivative = (value - lastValue) / dt
        let derivative = simd_mix(previousDerivative, rawDerivative, SIMD3<Float>(repeating: Self.alpha(dt: dt, cutoff: derivativeCutoff)))
        let cutoff = minCutoff + beta * simd_length(derivative)
        let filtered = simd_mix(lastValue, value, SIMD3<Float>(repeating: Self.alpha(dt: dt, cutoff: cutoff)))
        previousValue = filtered
        previousDerivative = derivative
        previousTime = timestamp
        return filtered
    }

    private static func alpha(dt: Float, cutoff: Float) -> Float {
        let tau = 1 / (2 * Float.pi * cutoff)
        return 1 / (1 + tau / dt)
    }
}
