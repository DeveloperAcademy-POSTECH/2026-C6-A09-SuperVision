//
//  ProbPoseFrameMapper.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

struct ValidatedPosePoint {
    var position: SIMD3<Float>
    var confidence: Float
}

enum ProbPoseFrameMapper {
    static func frame(points: [String: ValidatedPosePoint], subjectID: UUID,
                      timestamp: Double, captureTime: Double, tracked: Bool) -> PoseFrame {
        var joints: [PoseJoint] = []
        for id in JointID.allCases where ![.neck,.pelvis,.leftFoot,.rightFoot].contains(id) {
            let key = id == .head ? "nose" : id.rawValue
            guard let point = points[key], point.confidence.isFinite,
                  point.confidence >= 0.5,
                  [point.position.x, point.position.y, point.position.z].allSatisfy({ $0.isFinite }) else { continue }
            joints.append(PoseJoint(id: id, position: PoseVector(point.position), confidence: point.confidence))
        }
        func midpoint(_ a: JointID, _ b: JointID, _ output: JointID) {
            guard let left = joints.first(where: { $0.id == a }),
                  let right = joints.first(where: { $0.id == b }) else { return }
            joints.append(PoseJoint(id: output, position: PoseVector((left.position.simd + right.position.simd) / 2),
                                    confidence: min(left.confidence, right.confidence)))
        }
        midpoint(.leftShoulder, .rightShoulder, .neck)
        midpoint(.leftHip, .rightHip, .pelvis)
        // The model has no feet, neck or root prediction. Only validated endpoints create midpoints.
        var forward = SIMD3<Float>(0, 0, 1)
        if let left = joints.first(where: { $0.id == .leftShoulder }),
           let right = joints.first(where: { $0.id == .rightShoulder }) {
            let side = left.position.simd - right.position.simd
            let normal = simd_cross(SIMD3<Float>(side.x, 0, side.z), [0, 1, 0])
            if simd_length(normal) > 0.01 { forward = simd_normalize(normal) }
        }
        return PoseFrame(timestamp: timestamp, captureTimestamp: captureTime, subjectID: subjectID,
                         state: tracked ? .tracked : .lost, forward: PoseVector(forward), joints: joints)
    }
}
