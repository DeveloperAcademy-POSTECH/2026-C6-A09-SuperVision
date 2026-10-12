//
//  DummyPoseKinematics.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

#if DEBUG
import Foundation
import simd

/// Shared dimensions keep the visible bench and the support contact in the same coordinate system.
enum DummyBenchGeometry {
    static let size = SIMD3<Float>(1.20, 0.07, 0.56)
    static let top: Float = 0.48
    static let center = SIMD3<Float>(0, top - size.y / 2, -0.28)
    static let handHalfThickness: Float = 0.02
    static func handContact(left: Bool, posture: DummyPosture) -> SIMD3<Float> {
        // Choose the contact beside the seated shoulder for this posture, then keep it
        // fixed for the whole motion. Lateral lean must not put the bench out of reach.
        let rotation = simd_quatf(angle:Float(posture.pelvisRotationDegrees) * .pi/360,axis:[0,1,0])
            * simd_quatf(angle:-Float(posture.trunkLeanDegrees) * .pi/180,axis:[0,0,1])
        let shoulder = rotation.act(SIMD3<Float>(left ? 0.22 : -0.22,0.46,0))
        return [Float(posture.weightShift)+shoulder.x+(left ? 0.10 : -0.10), top + handHalfThickness, -0.25]
    }
}

/// One rig calculation supplies avatar rendering, pose analysis, overlays, and recorded replay.
struct DummyPoseKinematics {
    var points: [JointID: SIMD3<Float>]
    var pelvisRotation: simd_quatf
    var torsoRotation: simd_quatf
    var handSupport: [JointID: Float]
    static let upperArmLength: Float = 0.32
    static let forearmLength: Float = 0.30
    static func sample(progress: Double, posture: DummyPosture) -> Self {
        func smooth(_ value: Float) -> Float { let t = min(1,max(0,value)); return t*t*(3-2*t) }
        let t = Float(progress)
        let stand = t < 0.55 ? smooth((t-0.3)/0.25) : (t < 0.7 ? 1 : 1-smooth((t-0.7)/0.3))
        let lean = t < 0.3 ? smooth((t-0.15)/0.15) : (t < 0.55 ? 1-stand : (t < 0.7 ? 0 : sin((t-0.7)/0.3 * .pi)))
        let yaw = Float(posture.pelvisRotationDegrees) * .pi / 180
        let pelvisRotation = simd_quatf(angle: yaw, axis: [0,1,0]) * simd_quatf(angle: -Float(posture.pelvisTiltDegrees) * .pi/180, axis: [0,0,1])
        let torsoRotation = simd_quatf(angle: yaw/2, axis: [0,1,0]) * simd_quatf(angle: -Float(posture.trunkLeanDegrees) * .pi/180, axis: [0,0,1]) * simd_quatf(angle: lean*0.42, axis: [1,0,0])
        // Full extension now matches the leg lengths, avoiding bent knees in the standing replay.
        let hip = SIMD3<Float>(Float(posture.weightShift), 0.56 + 0.40*stand, -0.28*(1-stand))
        let up = torsoRotation.act([0,1,0]), shoulder = hip + up*0.46
        var points: [JointID:SIMD3<Float>] = [.pelvis:hip,.neck:hip+up*0.50,.head:hip+up*0.65]
        var handSupport: [JointID:Float] = [:]
        for (left,x): (Bool,Float) in [(true,0.11),(false,-0.11)] {
            let h = hip + pelvisRotation.act([x,0,0]), ankle = SIMD3<Float>(x,0.10,0.18)
            let d = ankle-h, length = simd_length(d), mid = (h+ankle)/2
            let perpendicular = simd_normalize(SIMD3<Float>(0,d.z,-d.y))
            let knee = mid + perpendicular * sqrt(max(0,0.44*0.44-length*length/4))
            let sh = shoulder + torsoRotation.act([left ? 0.22 : -0.22,0,0])
            let hand: SIMD3<Float>, elbow: SIMD3<Float>
            if posture.armSupport.supports(left ? "L" : "R") {
                let contact = DummyBenchGeometry.handContact(left:left,posture:posture)
                // Release before the bench is out of reach. Recontact uses the same continuous
                // path on descent; never lengthen the arms to keep a standing hand pinned down.
                let release = smooth(stand/0.35)
                var rest = sh + torsoRotation.act([left ? 0.10 : -0.10,-0.58,0.06])
                rest.y = max(rest.y,DummyBenchGeometry.top+0.10)
                var lifted = contact + (rest-contact)*release
                lifted.y += 0.035*sin(.pi*release)
                hand = lifted
                handSupport[left ? .leftWrist:.rightWrist] = 1-release
                // The elbow stays behind and outside the hand, like pressing a seat beside
                // the hips. A torso-relative pole prevents the previous forward elbow flip.
                let pole = torsoRotation.act([left ? 0.75 : -0.75,0,-1])
                elbow = supportElbow(shoulder:sh,hand:hand,pole:pole)
            } else {
                elbow = sh+torsoRotation.act([0,-0.32,0.11*(1-stand)])
                hand = elbow+torsoRotation.act([0,-0.30+0.13*(1-stand),0.18*(1-stand)])
            }
            points[left ? .leftHip:.rightHip]=h; points[left ? .leftKnee:.rightKnee]=knee
            points[left ? .leftAnkle:.rightAnkle]=ankle; points[left ? .leftFoot:.rightFoot]=[x,0.045,0.245]
            points[left ? .leftShoulder:.rightShoulder]=sh; points[left ? .leftElbow:.rightElbow]=elbow
            points[left ? .leftWrist:.rightWrist]=hand
        }
        return Self(points:points,pelvisRotation:pelvisRotation,torsoRotation:torsoRotation,handSupport:handSupport)
    }
    private static func supportElbow(shoulder: SIMD3<Float>, hand: SIMD3<Float>, pole: SIMD3<Float>) -> SIMD3<Float> {
        let delta = hand-shoulder, distance = simd_length(delta), direction = delta/distance
        let along = (upperArmLength*upperArmLength-forearmLength*forearmLength+distance*distance)/(2*distance)
        let normal = simd_normalize(pole-direction*simd_dot(pole,direction))
        return shoulder + direction*along + normal*sqrt(max(0,upperArmLength*upperArmLength-along*along))
    }
    func frame(timestamp: Double, subjectID: UUID, world: simd_float4x4, lost: Bool) -> PoseFrame {
        let forward = world * SIMD4<Float>(0,0,1,0)
        return PoseFrame(timestamp:timestamp,subjectID:subjectID,state:lost ? .lost:.tracked,
            forward:PoseVector([forward.x,forward.y,forward.z]),joints: lost ? [] : JointID.allCases.compactMap { id in
                guard let p = points[id] else { return nil }
                let v = world * SIMD4<Float>(p,1)
                return PoseJoint(id:id,position:PoseVector([v.x,v.y,v.z]))
            })
    }
}
#endif
