//
//  PoseRuntimeChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

enum PoseRuntimeChecks {
    static func run() {
        var gate = JointDepthConsistencyGate()
        gate.recordAccepted(joint: .leftHip, world: [0, 1, -1.3], time: 1)
        gate.reject(.leftHip)
        precondition(gate.heldPosition(.leftHip, at: 1.2) != nil)
        precondition(gate.heldPosition(.leftHip, at: 1.3) == nil)
        precondition(gate.recent(.leftHip, at: 20) != nil, "A long hand occlusion cannot erase the patient reference")
        let foreground = gate.evaluate(joint: .leftHip, world: [0, 1, -0.3], observedDepth: 0.3,
                                        expectedDepth: 1.3, previousAge: 19, frameAccepted: [:])
        precondition(!foreground.accepted)
        precondition(!gate.allowRecovery(.leftHip))
        gate.interruptRecovery(.leftHip)
        precondition(!gate.allowRecovery(.leftHip) && !gate.allowRecovery(.leftHip))
        precondition(gate.allowRecovery(.leftHip), "Recovery requires consecutive accepted frames")
        let brokenLimb = gate.evaluate(joint: .leftKnee, world: [0, 0, -3], observedDepth: 3,
                                       expectedDepth: nil, previousAge: nil, frameAccepted: [.leftHip: [0,1,-1]])
        precondition(!brokenLimb.accepted)

        func candidate(depth: Float) -> PoseCandidateFeature {
            PoseCandidateFeature(points: ["leftShoulder": CGPoint(x: 200, y: 100),
                "rightShoulder": CGPoint(x: 300, y: 100), "leftHip": CGPoint(x: 210, y: 250),
                "rightHip": CGPoint(x: 290, y: 250), "leftKnee": CGPoint(x: 210, y: 350)],
                confidence: 0.9, depthMeters: depth)
        }
        var target = TargetLockTracker()
        for _ in 0..<3 { _ = target.select(from: [candidate(depth: 1.3)]) }
        precondition(target.state == .locked)
        precondition(target.select(from: [candidate(depth: 3)]).index == nil,
                     "A person at a conflicting depth cannot replace the target")
        for _ in 0..<32 { _ = target.select(from: []) }
        precondition(target.select(from: [candidate(depth: 1.3)]).index == nil,
                     "A long loss requires explicit re-selection")
        target.reset()
        for _ in 0..<3 { _ = target.select(from: [candidate(depth: 1.3)]) }
        precondition(target.state == .locked)
        print("PASS: foreground rejection after long occlusion, interrupted recovery, broken limb, target mismatch and explicit reselection")
    }
}
