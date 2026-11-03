import Foundation
import simd

// Directional reach boundary shared by the measurement app and UnityFramework.
// The app builds it once per arm when a measurement is finalized and stores it in
// workspace.json. The game loads it and asks "how far can this hand go from here
// in this direction?" before amplifying a reach.
//
// Coordinates: the measurement frame. Meters, origin = initial head,
// +x right, +y up, -z forward (same as ReachFrame / Position3D).
//
// Evidence levels:
// - observed: an angular bin that contains boundary proxies from the three tasks.
// - inferred: an empty bin within `maximumGapDegrees` of observed bins. It takes the
//   SMALLER neighboring radius, so an untested diagonal is never assumed to reach farther
//   than what was seen next to it.
// - unknown: everything else. No radius is returned. Unknown is not unreachable.

public struct ReachBoundaryVector: Codable, Equatable, Sendable {
    public var x: Float
    public var y: Float
    public var z: Float
    public init(_ v: SIMD3<Float>) { x = v.x; y = v.y; z = v.z }
    public var vector: SIMD3<Float> { [x, y, z] }
}

public enum ReachBoundaryError: Error, LocalizedError, Equatable {
    case invalid(String)
    public var errorDescription: String? {
        switch self { case .invalid(let text): "유효하지 않은 가동범위 경계 모델: \(text)" }
    }
}

public struct ReachBoundaryParameters: Codable, Equatable, Sendable {
    /// Angular bin size for azimuth and elevation. Must divide 90 (5, 6, 9, 10, 15, 18, 30).
    public var binDegrees: Float = 15
    /// Empty bins closer than this to an observed bin get an inferred radius.
    public var maximumGapDegrees: Float = 30
    /// Gaussian width used when a query blends nearby bins.
    public var kernelDegrees: Float = 12
    /// Bins farther than this from a query direction are ignored.
    public var cutoffDegrees: Float = 25
    /// Samples closer than this to the center have no reliable direction.
    public var minimumRadius: Float = 0.05
    /// Fewer observed bins than this: the model is `insufficient`.
    public var minimumObservedBins = 6

    public init() {}

    public func validate() throws {
        guard [binDegrees, maximumGapDegrees, kernelDegrees, cutoffDegrees, minimumRadius].allSatisfy(\.isFinite),
              binDegrees >= 5, binDegrees <= 30, abs((90 / binDegrees).rounded() - 90 / binDegrees) < 1e-4,
              maximumGapDegrees >= binDegrees, maximumGapDegrees <= 60,
              kernelDegrees > 0, cutoffDegrees > kernelDegrees * 0.5, cutoffDegrees <= 60,
              minimumRadius > 0, minimumObservedBins >= 3 else { throw ReachBoundaryError.invalid("parameters") }
    }
}

public struct ReachBoundaryBin: Codable, Equatable, Sendable {
    public var azimuthIndex: Int
    public var elevationIndex: Int
    /// Unit direction of the bin center, from the model center.
    public var direction: ReachBoundaryVector
    /// Distance from the center to the boundary in this bin (m).
    public var radius: Float
    /// 1 for observed bins, lower the farther an inferred bin is from observed ones.
    public var confidence: Float
    /// "observed" or "inferred".
    public var status: String
    /// Boundary proxies that fell in this bin (0 when inferred).
    public var sampleCount: Int
}

public struct ReachBoundaryModel: Codable, Equatable, Sendable {
    public var model = "DirectionalRadialBoundary"
    public var modelVersion = 1
    public var hand: String
    public var frameID: String
    /// "partial" (usable for queries) or "insufficient".
    public var status: String
    public var center: ReachBoundaryVector
    public var centerSource: String
    public var parameters: ReachBoundaryParameters
    public var bins: [ReachBoundaryBin]
    public var observedBinCount: Int
    public var inferredBinCount: Int
    public var maximumExtensionVerified = false
    public var fullDirectionalCoverage = false
    public var caution = "Directional boundary from observed hand-path proxies of three tasks. Inferred bins use the smaller neighboring radius. Unknown directions return no radius; unknown is not unreachable. Thresholds are unvalidated engineering settings, not a clinical range-of-motion measurement."

    public var isUsable: Bool { status == "partial" && !bins.isEmpty }

    // MARK: - Build

    /// Builds the model from boundary proxies around a fixed center.
    ///
    /// - Parameters:
    ///   - samples: Boundary proxy positions in the measurement frame. Only the farthest
    ///     sample per angular bin is kept: inner points prove reach, not the boundary.
    ///   - center: Rotation center for directions (e.g. the fitted geometric center).
    public static func build(hand: String, frameID: String, center: SIMD3<Float>, centerSource: String,
                             samples: [SIMD3<Float>], parameters p: ReachBoundaryParameters = .init()) throws -> ReachBoundaryModel {
        try p.validate()
        guard center.x.isFinite, center.y.isFinite, center.z.isFinite else { throw ReachBoundaryError.invalid("center") }
        var model = ReachBoundaryModel(hand: hand, frameID: frameID, status: "insufficient", center: .init(center),
                                       centerSource: centerSource, parameters: p, bins: [], observedBinCount: 0, inferredBinCount: 0)
        let grid = Grid(binDegrees: p.binDegrees)
        var observed: [Key: (radius: Float, count: Int)] = [:]
        for sample in samples where sample.x.isFinite && sample.y.isFinite && sample.z.isFinite {
            let delta = sample - center, radius = simd_length(delta)
            guard radius >= p.minimumRadius else { continue }
            let key = grid.key(for: delta / radius)
            let previous = observed[key]
            observed[key] = (max(previous?.radius ?? 0, radius), (previous?.count ?? 0) + 1)
        }
        guard observed.count >= p.minimumObservedBins else { return model }

        var bins: [ReachBoundaryBin] = []
        for key in observed.keys.sorted() {
            let value = observed[key]!
            bins.append(.init(azimuthIndex: key.azimuth, elevationIndex: key.elevation, direction: .init(grid.direction(key)),
                              radius: value.radius, confidence: 1, status: "observed", sampleCount: value.count))
        }
        let observedBins = bins
        let gap = p.maximumGapDegrees * .pi / 180
        for key in grid.allKeys() where observed[key] == nil {
            let direction = grid.direction(key)
            var nearest = Float.infinity, smallest = Float.infinity
            for bin in observedBins {
                let angle = acos(simd_clamp(simd_dot(direction, bin.direction.vector), -1, 1))
                guard angle <= gap else { continue }
                nearest = min(nearest, angle)
                smallest = min(smallest, bin.radius)
            }
            guard nearest.isFinite else { continue }
            bins.append(.init(azimuthIndex: key.azimuth, elevationIndex: key.elevation, direction: .init(direction),
                              radius: smallest, confidence: max(0.05, 1 - nearest / gap), status: "inferred", sampleCount: 0))
        }
        bins.sort { Key(azimuth: $0.azimuthIndex, elevation: $0.elevationIndex) < Key(azimuth: $1.azimuthIndex, elevation: $1.elevationIndex) }
        model.bins = bins
        model.observedBinCount = observedBins.count
        model.inferredBinCount = bins.count - observedBins.count
        model.status = "partial"
        return model
    }

    // MARK: - Query

    /// Boundary distance from the center toward `direction`, or nil when unknown.
    ///
    /// Blends nearby bins with a Gaussian that falls to exactly zero at the cutoff,
    /// so the radius changes smoothly as the direction changes (no jumps at bin edges).
    /// `confidence` is 1 on observed directions and drops toward 0 away from them.
    public func radius(toward direction: SIMD3<Float>) -> (radius: Float, confidence: Float)? {
        guard isUsable, direction.x.isFinite, direction.y.isFinite, direction.z.isFinite else { return nil }
        let length = simd_length(direction)
        guard length > 1e-6 else { return nil }
        let d = direction / length
        let kernel = parameters.kernelDegrees * .pi / 180
        let cutoff = parameters.cutoffDegrees * .pi / 180
        let cutoffCosine = cos(cutoff)
        let floorWeight = exp(-0.5 * (cutoff / kernel) * (cutoff / kernel))
        var weightSum: Float = 0, radiusSum: Float = 0, confidence: Float = 0
        for bin in bins {
            let cosine = simd_dot(d, bin.direction.vector)
            guard cosine > cutoffCosine else { continue }
            let angle = acos(min(1, cosine))
            let shape = exp(-0.5 * (angle / kernel) * (angle / kernel))
            // Squared confidence: observed bins dominate wherever they exist.
            let weight = (shape - floorWeight) * bin.confidence * bin.confidence
            guard weight > 0 else { continue }
            weightSum += weight
            radiusSum += weight * bin.radius
            confidence = max(confidence, bin.confidence * (shape - floorWeight) / (1 - floorWeight))
        }
        guard weightSum > 1e-6 else { return nil }
        return (radiusSum / weightSum, confidence)
    }

    /// Distance from `start` along `direction` to the boundary surface, or nil when the
    /// ray passes through an unknown direction before reaching the boundary.
    ///
    /// The surface is |p − c| = R(dir(p − c)). The ray is marched in `step` increments
    /// until it is outside, then the crossing is refined by bisection.
    /// A start already on or outside the boundary returns distance 0.
    public func rayDistance(from start: SIMD3<Float>, direction: SIMD3<Float>,
                            maximumDistance: Float = 1.5, step: Float = 0.01) -> (distance: Float, confidence: Float)? {
        guard isUsable, start.x.isFinite, start.y.isFinite, start.z.isFinite else { return nil }
        let length = simd_length(direction)
        guard length > 1e-6, length.isFinite, step > 0, maximumDistance > 0 else { return nil }
        let t = direction / length, c = center.vector
        // (signed distance outside the boundary, confidence); nil = unknown direction
        func excess(_ lambda: Float) -> (Float, Float)? {
            let q = start + lambda * t - c
            let r = simd_length(q)
            guard r > 1e-4 else { return (-1, 1) } // at the center: inside
            guard let boundary = radius(toward: q) else { return nil }
            return (r - boundary.radius, boundary.confidence)
        }
        guard let first = excess(0) else { return nil }
        if first.0 >= 0 { return (0, first.1) }
        var low: Float = 0, lambda = step
        while lambda <= maximumDistance + step * 0.5 {
            guard let current = excess(lambda) else { return nil }
            if current.0 >= 0 {
                var high = lambda, highConfidence = current.1
                for _ in 0..<14 {
                    let middle = (low + high) / 2
                    guard let value = excess(middle) else { break }
                    if value.0 >= 0 { high = middle; highConfidence = value.1 } else { low = middle }
                }
                return (high, highConfidence)
            }
            low = lambda
            lambda += step
        }
        return nil
    }

    // MARK: - Validation

    public func validate() throws {
        try parameters.validate()
        guard model == "DirectionalRadialBoundary", modelVersion == 1, !maximumExtensionVerified, !fullDirectionalCoverage,
              ["partial", "insufficient"].contains(status), ["left", "right"].contains(hand), !frameID.isEmpty,
              center.vector.x.isFinite, center.vector.y.isFinite, center.vector.z.isFinite else { throw ReachBoundaryError.invalid("header") }
        var keys = Set<Key>()
        for bin in bins {
            let d = bin.direction.vector
            guard keys.insert(Key(azimuth: bin.azimuthIndex, elevation: bin.elevationIndex)).inserted,
                  d.x.isFinite, d.y.isFinite, d.z.isFinite, abs(simd_length(d) - 1) < 0.001,
                  bin.radius.isFinite, bin.radius > 0, bin.confidence.isFinite, bin.confidence > 0, bin.confidence <= 1,
                  (bin.status == "observed" && bin.confidence == 1 && bin.sampleCount > 0) ||
                  (bin.status == "inferred" && bin.sampleCount == 0) else { throw ReachBoundaryError.invalid("bin") }
        }
        let observed = bins.filter { $0.status == "observed" }.count
        guard observed == observedBinCount, bins.count - observed == inferredBinCount,
              status == "insufficient" ? bins.isEmpty : observed >= parameters.minimumObservedBins else { throw ReachBoundaryError.invalid("bin counts") }
    }

    // MARK: - Angular grid

    struct Key: Hashable, Comparable {
        var azimuth: Int
        var elevation: Int
        static func < (a: Key, b: Key) -> Bool { (a.elevation, a.azimuth) < (b.elevation, b.azimuth) }
    }

    /// Azimuth 0 = forward (−z), positive toward +x. Elevation positive up.
    /// Bin CENTERS sit on multiples of the step, so the three task planes
    /// (elevation 0, azimuth 0 and ±90°) run through bin centers, not along bin edges.
    /// Each pole is a single bin (azimuth is meaningless there).
    struct Grid {
        let step: Float
        let halfTurn: Int   // azimuth bins per 180°
        let quarter: Int    // elevation bins per 90°
        init(binDegrees: Float) {
            step = binDegrees * .pi / 180
            quarter = Int((90 / binDegrees).rounded())
            halfTurn = 2 * quarter
        }
        func key(for d: SIMD3<Float>) -> Key {
            let elevation = min(quarter, max(-quarter, Int((asin(simd_clamp(d.y, -1, 1)) / step).rounded())))
            guard abs(elevation) < quarter else { return Key(azimuth: 0, elevation: elevation) }
            var azimuth = Int((atan2(d.x, -d.z) / step).rounded())
            if azimuth >= halfTurn { azimuth -= 2 * halfTurn }
            return Key(azimuth: azimuth, elevation: elevation)
        }
        func direction(_ key: Key) -> SIMD3<Float> {
            let azimuth = Float(key.azimuth) * step
            let elevation = Float(key.elevation) * step
            return simd_normalize(SIMD3<Float>(sin(azimuth) * cos(elevation), sin(elevation), -cos(azimuth) * cos(elevation)))
        }
        func allKeys() -> [Key] {
            (-quarter...quarter).flatMap { elevation in
                abs(elevation) == quarter ? [Key(azimuth: 0, elevation: elevation)]
                    : (-halfTurn..<halfTurn).map { Key(azimuth: $0, elevation: elevation) }
            }
        }
    }
}
