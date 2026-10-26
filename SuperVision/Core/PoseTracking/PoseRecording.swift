//
//  PoseRecording.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import simd

struct PoseRecording: Codable, Equatable {
    var frames: [PoseFrame]
    var duration: Double { frames.last?.timestamp ?? 0 }
    func sample(at time: Double) -> PoseFrame? {
        guard let first = frames.first, let last = frames.last else { return nil }
        if time <= first.timestamp { return first }
        if time >= last.timestamp { return last }
        var lo = 0, hi = frames.count - 1
        while hi - lo > 1 { let mid = (lo + hi) / 2; if frames[mid].timestamp <= time { lo = mid } else { hi = mid } }
        let a = frames[lo], b = frames[hi], dt = b.timestamp - a.timestamp
        guard a.usable, b.usable, a.subjectID == b.subjectID, a.continuityID == b.continuityID,
              dt > 0, dt <= 0.25 else { return a }
        let fraction = Float((time - a.timestamp) / dt)
        var result = a; result.timestamp = time
        result.joints = a.joints.compactMap { joint in
            guard let p = a.point(joint.id), let q = b.point(joint.id) else { return nil }
            return PoseJoint(id: joint.id, position: PoseVector(p + (q - p) * fraction),
                             confidence: min(joint.confidence, b.joints.first { $0.id == joint.id }?.confidence ?? 0))
        }
        return result
    }
    /// Keep motion relative to the first recorded ground origin and facing direction.
    func normalized(_ frame: PoseFrame) -> PoseFrame {
        guard let reference = frames.first(where: { $0.usable }) else { return frame }
        let points = reference.validJointIDs.compactMap { reference.point($0) }
        let hip = reference.point(.pelvis) ?? points.reduce(.zero, +) / Float(points.count)
        let origin = SIMD3<Float>(hip.x, 0, hip.z)
        let direction = reference.forward.simd
        let rotation = simd_quatf(angle: -atan2(direction.x, direction.z), axis: [0,1,0])
        var result = frame
        result.joints = frame.joints.map { joint in
            var joint = joint; joint.position = PoseVector(rotation.act(joint.position.simd - origin)); return joint
        }
        return result
    }
    /// A fixed pivot and enclosing sphere across the entire take prevent recentering on each pose.
    func replayFraming() -> (center: SIMD3<Float>, radius: Float) {
        let points = frames.filter { $0.usable }.flatMap { frame in
            let normalized = normalized(frame)
            return normalized.validJointIDs.compactMap { normalized.point($0) }
        }
        guard let first = points.first else { return ([0,0.85,0],1) }
        var low = first, high = first
        for p in points { low = simd_min(low,p); high = simd_max(high,p) }
        let center = (low+high)/2
        return (center,max(0.1,(points.map { simd_distance($0,center) }.max() ?? 1)+0.05))
    }
}
