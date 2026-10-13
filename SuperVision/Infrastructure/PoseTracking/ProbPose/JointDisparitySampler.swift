//
//  JointDisparitySampler.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

// An independently testable, per-joint comparison of the ORIGINAL median window
// against a depth-coherent 5x5 region connected to the detected joint pixel.
// No claim of metric accuracy is made without calibration/ground truth.
import Foundation
import CoreML
import CoreGraphics

enum DisparityPolarity: String, CaseIterable, Hashable {
    case magnitude = "Magnitude (unverified)"
    case positive = "Positive only"
    case negative = "Negative only"

    func accepts(_ disparity: Float) -> Bool {
        guard disparity.isFinite, abs(disparity) > 0.0001 else { return false }
        switch self {
        case .magnitude: return true
        case .positive: return disparity > 0
        case .negative: return disparity < 0
        }
    }
}

struct JointSamplingResult {
    // Legacy is the exact old median of finite pixels, including zero and negative values.
    let legacyDisparity: Float?
    let coherentDisparity: Float?
    let validCount: Int
    let coherentCount: Int
    let sampledCount: Int
    let positiveCount: Int
    let negativeCount: Int
    let status: String
    let patch: [Float?]      // Row-major 5x5 values for subsequent investigation.
}

struct JointDisparitySampler {
    let radius = 2
    let minConnectedPixels = 3
    let maxAbsoluteDepthSpread: Float = 0.07
    let maxRelativeDepthSpread: Float = 0.07

    func sample(map: MLMultiArray, at point: CGPoint,
                calibration: StereoCalibration,
                polarity: DisparityPolarity) -> JointSamplingResult {
        guard map.dataType == .float32, map.shape.count == 4,
              map.shape[0].intValue == 1, map.shape[1].intValue == 1,
              map.shape[2].intValue > 0, map.shape[3].intValue > 0,
              map.strides.count == 4 else {
            return failure("invalid_map_shape")
        }

        let h = map.shape[2].intValue, w = map.shape[3].intValue
        guard point.x.isFinite, point.y.isFinite else {
            return failure("joint_not_finite")
        }
        // Bounds-check before integer conversion; huge or invalid coordinates must not trap.
        guard point.x >= 0, point.x < CGFloat(w), point.y >= 0, point.y < CGFloat(h) else {
            return failure("joint_outside_disparity")
        }
        let centerX = min(w - 1, Int(point.x.rounded()))
        let centerY = min(h - 1, Int(point.y.rounded()))

        let strideY = map.strides[2].intValue, strideX = map.strides[3].intValue
        guard strideY > 0, strideX > 0 else { return failure("invalid_map_stride") }
        let pointer = map.dataPointer.assumingMemoryBound(to: Float.self)
        var rawPatch = [Float?](repeating: nil, count: 25)
        var finiteValues: [Float] = []
        var usableDepths: [Float?] = Array(repeating: nil, count: 25)
        var usableValues: [Float?] = Array(repeating: nil, count: 25)
        var positives = 0, negatives = 0, sampled = 0
        for dy in -radius...radius {
            for dx in -radius...radius {
                let ix = dx + radius, iy = dy + radius
                let offset = iy * 5 + ix
                let x = centerX + dx, y = centerY + dy
                guard (0..<w).contains(x), (0..<h).contains(y) else { continue }
                sampled += 1
                let v = pointer[y * strideY + x * strideX]
                if v.isFinite {
                    rawPatch[offset] = v
                    finiteValues.append(v)
                    if v > 0 { positives += 1 }
                    if v < 0 { negatives += 1 }
                }
                guard polarity.accepts(v), let z = calibration.depthMeters(for: v, polarity: polarity) else { continue }
                usableValues[offset] = v
                usableDepths[offset] = z
            }
        }

        // Reference A: reproduce original 'medianDisparity(radius: 2)' behavior.
        let legacy: Float? = finiteValues.isEmpty ? nil : finiteValues.sorted()[finiteValues.count / 2]
        let candidates = usableDepths.enumerated().compactMap { index, value -> (Int, Float)? in
            guard let value else { return nil }
            return (index, value)
        }
        guard !candidates.isEmpty else {
            return JointSamplingResult(legacyDisparity: legacy, coherentDisparity: nil,
                                       validCount: 0, coherentCount: 0,
                                       sampledCount: sampled, positiveCount: positives,
                                       negativeCount: negatives, status: "no_valid_depth", patch: rawPatch)
        }

        // Anchor at the valid pixel closest to the actual 2D keypoint, not at the nearest depth.
        // This avoids automatically preferring a therapist standing closer than the patient.
        let seed = candidates.min { a, b in
            let ax = (a.0 % 5) - radius, ay = (a.0 / 5) - radius
            let bx = (b.0 % 5) - radius, by = (b.0 / 5) - radius
            return (ax * ax + ay * ay) < (bx * bx + by * by)
        }!
        let seedZ = seed.1
        let tolerance = max(maxAbsoluteDepthSpread, maxRelativeDepthSpread * seedZ)

        // Region grow through 8-neighbors with depth similar to the pixel nearest the joint.
        var stack = [seed.0]
        var visited = Set<Int>()
        var connected: [Int] = []
        while let index = stack.popLast() {
            guard visited.insert(index).inserted, let z = usableDepths[index],
                  abs(z - seedZ) <= tolerance else { continue }
            connected.append(index)
            let x = index % 5, y = index / 5
            for ny in max(0, y - 1)...min(4, y + 1) {
                for nx in max(0, x - 1)...min(4, x + 1) {
                    let neighbor = ny * 5 + nx
                    if !visited.contains(neighbor) { stack.append(neighbor) }
                }
            }
        }
        guard connected.count >= minConnectedPixels else {
            return JointSamplingResult(legacyDisparity: legacy, coherentDisparity: nil,
                                       validCount: candidates.count, coherentCount: connected.count,
                                       sampledCount: sampled, positiveCount: positives,
                                       negativeCount: negatives, status: "insufficient_local_support", patch: rawPatch)
        }
        let coherentValues = connected.compactMap { usableValues[$0] }.sorted()
        let result = coherentValues[coherentValues.count / 2]
        return JointSamplingResult(legacyDisparity: legacy, coherentDisparity: result,
                                   validCount: candidates.count, coherentCount: connected.count,
                                   sampledCount: sampled, positiveCount: positives,
                                   negativeCount: negatives, status: "accepted", patch: rawPatch)
    }

    // v7.2: if a recent reliable 3D location predicts the current depth, search
    // the SAME 5x5 RAFT patch for a coherent layer near that depth. Never choose
    // the nearest-to-camera foreground layer just because its disparity is valid.
    // nil means no defensible patient-surface layer is visible in the patch.
    func guidedSample(_ sample: JointSamplingResult,
                      expectedDepth: Float,
                      tolerance: Float,
                      calibration: StereoCalibration,
                      polarity: DisparityPolarity) -> (disparity: Float, depth: Float, support: Int)? {
        guard expectedDepth.isFinite, expectedDepth > 0, sample.patch.count == 25 else { return nil }
        var depths = [Float?](repeating: nil, count: 25)
        for (i, candidate) in sample.patch.enumerated() {
            guard let candidate, polarity.accepts(candidate),
                  let depth = calibration.depthMeters(for: candidate, polarity: polarity) else { continue }
            depths[i] = depth
        }
        // Candidate seed: close in DEPTH to the historical patient joint and close
        // in IMAGE position to the ProbPose keypoint. At most a 2-pixel offset.
        let eligible = (0..<25).compactMap { index -> (Int, Float)? in
            guard let depth = depths[index], abs(depth - expectedDepth) <= tolerance else { return nil }
            let dx = Float(index % 5 - 2), dy = Float(index / 5 - 2)
            let score = abs(depth - expectedDepth) + 0.02 * sqrt(dx * dx + dy * dy)
            return (index, score)
        }
        guard let seed = eligible.min(by: { $0.1 < $1.1 })?.0,
              let seedDepth = depths[seed] else { return nil }
        let clusterTolerance = max(Float(0.07), seedDepth * 0.07)
        var stack = [seed]
        var visited = Set<Int>()
        var cluster: [Float] = []
        var disparities: [Float] = []
        while let index = stack.popLast() {
            guard visited.insert(index).inserted, let depth = depths[index],
                  abs(depth - seedDepth) <= clusterTolerance,
                  let disparity = sample.patch[index] else { continue }
            cluster.append(depth)
            disparities.append(disparity)
            let x = index % 5, y = index / 5
            for ny in max(0, y - 1)...min(4, y + 1) {
                for nx in max(0, x - 1)...min(4, x + 1) {
                    let neighbor = ny * 5 + nx
                    if !visited.contains(neighbor) { stack.append(neighbor) }
                }
            }
        }
        guard cluster.count >= minConnectedPixels else { return nil }
        let values = disparities.sorted()
        let selected = values[values.count / 2]
        guard let depth = calibration.depthMeters(for: selected, polarity: polarity),
              abs(depth - expectedDepth) <= tolerance else { return nil }
        return (selected, depth, cluster.count)
    }

    private func failure(_ reason: String) -> JointSamplingResult {
        JointSamplingResult(legacyDisparity: nil, coherentDisparity: nil,
                            validCount: 0, coherentCount: 0, sampledCount: 0,
                            positiveCount: 0, negativeCount: 0,
                            status: reason, patch: Array(repeating: nil, count: 25))
    }
}
