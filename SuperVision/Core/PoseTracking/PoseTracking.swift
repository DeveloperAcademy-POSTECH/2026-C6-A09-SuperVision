//
//  PoseTracking.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import simd

enum JointID: String, Codable, CaseIterable {
    case head, neck, pelvis, leftShoulder, rightShoulder, leftElbow, rightElbow
    case leftWrist, rightWrist, leftHip, rightHip, leftKnee, rightKnee, leftAnkle, rightAnkle, leftFoot, rightFoot
    static let bones: [(JointID, JointID)] = [(.head,.neck),(.neck,.pelvis),(.neck,.leftShoulder),(.neck,.rightShoulder),
        (.leftShoulder,.leftElbow),(.leftElbow,.leftWrist),(.rightShoulder,.rightElbow),(.rightElbow,.rightWrist),
        (.pelvis,.leftHip),(.pelvis,.rightHip),(.leftHip,.leftKnee),(.leftKnee,.leftAnkle),(.leftAnkle,.leftFoot),
        (.rightHip,.rightKnee),(.rightKnee,.rightAnkle),(.rightAnkle,.rightFoot)]
}
struct PoseVector: Codable, Equatable {
    var x: Float; var y: Float; var z: Float
    init(_ value: SIMD3<Float>) { x = value.x; y = value.y; z = value.z }
    var simd: SIMD3<Float> { [x,y,z] }
}
struct PoseJoint: Codable, Equatable {
    var id: JointID
    var position: PoseVector
    var confidence: Float = 1
}
enum PoseTrackingState: String, Codable { case tracked, lost }
/// Contract: seconds on the assessment clock; Y-up, world-space meters, anatomical left/right.
struct PoseFrame: Codable, Equatable {
    var timestamp: Double
    /// Monotonic capture seconds for quality/recovery checks; never the assessment clock.
    var captureTimestamp: Double? = nil
    /// Changes across live pause/resume boundaries; playback must not interpolate across them.
    var continuityID: Int? = nil
    var subjectID: UUID
    var state: PoseTrackingState = .tracked
    var forward = PoseVector([0,0,1])
    var joints: [PoseJoint]
    func point(_ id: JointID) -> SIMD3<Float>? {
        guard state == .tracked, let joint = joints.first(where: { $0.id == id }), joint.confidence.isFinite, joint.confidence >= 0.5,
              joint.position.simd.x.isFinite, joint.position.simd.y.isFinite, joint.position.simd.z.isFinite else { return nil }
        return joint.position.simd
    }
    /// Ten assessment landmarks; optional arms, neck and feet do not affect the 80% gate.
    static let requiredJoints: [JointID] = [.head,.pelvis,.leftShoulder,.rightShoulder,.leftHip,.rightHip,
        .leftKnee,.rightKnee,.leftAnkle,.rightAnkle]
    var validRequiredJointCount: Int { Self.requiredJoints.filter { point($0) != nil }.count }
    var validJointIDs: [JointID] { JointID.allCases.filter { point($0) != nil } }
    var renderable: Bool { timestamp.isFinite && timestamp >= 0 && !validJointIDs.isEmpty }
    /// Starting/continuing requires at least 8/10 current valid landmarks, not every landmark.
    var usable: Bool { renderable && validRequiredJointCount >= 8 }
}
/// A live model adapter converts its camera coordinates into this contract before emitting.
@MainActor protocol PoseTrackingSource: AnalysisSource {
    var onPoseFrame: ((PoseFrame) -> Void)? { get set }
    var requiresPostureCalibration: Bool { get }
    func setAssessmentClock(elapsed: Double, running: Bool)
}

extension PoseTrackingSource {
    var requiresPostureCalibration: Bool { false }
    func setAssessmentClock(elapsed: Double, running: Bool) {}
}

/// Shared live camera/world runtime. The view owns activation, the source owns ARKit.
@MainActor protocol SpatialPoseTrackingSource: PoseTrackingSource {
    func setSpaceActive(_ active: Bool)
    func currentViewpoint() -> simd_float4x4?
    func setReplayTracking(_ active: Bool)
    func replayEnvironment() -> ReplayEnvironment?
}

extension SpatialPoseTrackingSource {
    func setReplayTracking(_ active: Bool) {}
    func replayEnvironment() -> ReplayEnvironment? { nil }
}
