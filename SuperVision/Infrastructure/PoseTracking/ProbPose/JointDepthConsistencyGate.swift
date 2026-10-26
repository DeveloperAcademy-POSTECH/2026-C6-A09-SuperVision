//
//  JointDepthConsistencyGate.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

// v7.2: rejects an implausible depth surface at a valid 2D keypoint.
// This is a visibility / consistency filter, NOT an estimate of the hidden patient's joint.
// Only accepted observations enter history. Held points are display-only and must never
// enter STS readiness, the 3D CSV coordinates, or the adaptive ROI's new observations.
struct DepthGateDecision {
    let accepted: Bool
    let reason: String
    let expectedDepth: Float?
    let depthGap: Float?
}

struct JointDepthConsistencyGate {
    struct LastObservation {
        let world: SIMD3<Float>
        let timestamp: Double
    }

    // Conservative experimental defaults. Tune using measured motion sequences.
    // A long occlusion MUST NOT erase the trusted reference and silently rebase
    // to the clinician's hand. History is kept until explicit target re-selection.
    // For very long occlusions this can deliberately reject actual patient motion;
    // request a manual target reset instead of guessing a hidden joint's location.
    let historyLifetime: Double = 0.45
    let holdLifetime: Double = 0.25
    let recoveryFrames = 3
    private var lastGood: [BodyJoint: LastObservation] = [:]
    private var quarantine: Set<BodyJoint> = []
    private var recoveryCount: [BodyJoint: Int] = [:]

    mutating func reset() {
        lastGood.removeAll()
        quarantine.removeAll()
        recoveryCount.removeAll()
    }

    func recent(_ joint: BodyJoint, at time: Double) -> LastObservation? {
        // Preserve the original trusted surface even after the hold timer expires.
        // It is used ONLY as a matching reference, not as a measurement.
        guard let last = lastGood[joint], time >= last.timestamp else { return nil }
        return last
    }

    func isQuarantined(_ joint: BodyJoint) -> Bool { quarantine.contains(joint) }
    mutating func reject(_ joint: BodyJoint) {
        guard lastGood[joint] != nil else { return }
        quarantine.insert(joint)
        recoveryCount[joint] = 0
    }
    mutating func interruptRecovery(_ joint: BodyJoint) {
        if quarantine.contains(joint) { recoveryCount[joint] = 0 }
    }

    // A formerly occluded point is not trusted on the very first matching frame.
    // While recovering, no new candidate enters the history or 3D measurements.
    mutating func allowRecovery(_ joint: BodyJoint) -> Bool {
        guard quarantine.contains(joint) else { return true }
        let next = recoveryCount[joint, default: 0] + 1
        recoveryCount[joint] = next
        if next < recoveryFrames { return false }
        quarantine.remove(joint)
        recoveryCount[joint] = nil
        return true
    }

    func heldPosition(_ joint: BodyJoint, at time: Double) -> SIMD3<Float>? {
        guard let last = lastGood[joint], time >= last.timestamp,
              time - last.timestamp <= holdLifetime else { return nil }
        return last.world
    }

    // This threshold intentionally depends on elapsed capture time. Camera motion is
    // accounted for by expectedDepth, which is the last WORLD position transformed
    // into the CURRENT camera coordinate frame by the caller.
    func allowedDepthChange(after seconds: Double) -> Float {
        // Do NOT let allowed error grow without bound with occlusion duration.
        // A slowly moving foreground hand must not eventually pass as the joint.
        min(0.34, max(0.13, Float(max(0, seconds)) * 1.6))
    }

    func evaluate(joint: BodyJoint,
                  world: SIMD3<Float>,
                  observedDepth: Float,
                  expectedDepth: Float?,
                  previousAge: Double?,
                  frameAccepted: [BodyJoint: SIMD3<Float>]) -> DepthGateDecision {
        let gap = expectedDepth.map { abs(observedDepth - $0) }
        guard observedDepth.isFinite, observedDepth > 0,
              world.x.isFinite, world.y.isFinite, world.z.isFinite else {
            return DepthGateDecision(accepted: false, reason: "invalid_3d_depth",
                                     expectedDepth: expectedDepth, depthGap: gap)
        }
        if let gap, let previousAge, gap > allowedDepthChange(after: previousAge) {
            return DepthGateDecision(accepted: false, reason: "depth_occlusion_temporal",
                                     expectedDepth: expectedDepth, depthGap: gap)
        }
        // Reject obviously broken limb lengths when both actual measured endpoints
        // exist in THIS frame. Do not create a reference joint from predictions.
        for (a, b, maximum) in Self.adjacentSegments {
            let neighbor: BodyJoint
            if a == joint { neighbor = b }
            else if b == joint { neighbor = a }
            else { continue }
            guard let other = frameAccepted[neighbor] else { continue }
            if Self.distance(world, other) > maximum {
                return DepthGateDecision(accepted: false, reason: "depth_occlusion_anatomy",
                                         expectedDepth: expectedDepth, depthGap: gap)
            }
        }
        return DepthGateDecision(accepted: true, reason: "accepted",
                                 expectedDepth: expectedDepth, depthGap: gap)
    }

    mutating func recordAccepted(joint: BodyJoint, world: SIMD3<Float>, time: Double) {
        lastGood[joint] = LastObservation(world: world, timestamp: time)
    }

    private static func distance(_ a: SIMD3<Float>, _ b: SIMD3<Float>) -> Float {
        let v = a - b
        return sqrt(v.x * v.x + v.y * v.y + v.z * v.z)
    }

    // Loose maximum lengths to reject e.g. a 0.3m foreground hand being sampled
    // as a patient's 1.3m-deep hip while the shoulder remains at 1.3m.
    // These are NOT clinical constraints and deliberately avoid tight anthropometrics.
    private static let adjacentSegments: [(BodyJoint, BodyJoint, Float)] = [
        (.leftShoulder, .rightShoulder, 0.90),
        (.leftHip, .rightHip, 0.80),
        (.leftShoulder, .leftHip, 0.95),
        (.rightShoulder, .rightHip, 0.95),
        (.leftShoulder, .leftElbow, 0.68),
        (.rightShoulder, .rightElbow, 0.68),
        (.leftElbow, .leftWrist, 0.64),
        (.rightElbow, .rightWrist, 0.64),
        (.leftHip, .leftKnee, 0.92),
        (.rightHip, .rightKnee, 0.92),
        (.leftKnee, .leftAnkle, 0.90),
        (.rightKnee, .rightAnkle, 0.90)
    ]
}
