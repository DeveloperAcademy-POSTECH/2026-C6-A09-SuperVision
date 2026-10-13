//
//  ReplayPlacementChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

@MainActor enum ReplayPlacementChecks {
    static func run() {
        var camera = matrix_identity_float4x4; camera.columns.3 = [0,1.65,0,1]
        let floor = ReplayFloorPatch(transform:matrix_identity_float4x4,width:20,depth:20)
        let take = ReplayBounds(low:[-0.35,0.025,-0.45],high:[0.35,1.83,0.4])
        let initial = ReplayPlacementPolicy.initial(camera:camera,floors:[floor],take:take,patient:nil,obstacles:[])!
        precondition(initial.ground.y == 0 && abs(initial.ground.x) > 1)
        let body = ReplayPlacementPolicy.body(at:initial.ground,take:take)
        precondition(body.low.y == 0 && abs(body.high.y-(take.high.y-take.low.y)) < 0.001)
        precondition(!ReplayPlacementPolicy.obscures(ReplayPlacementPolicy.panelBounds(at:initial.panel,camera:camera),patient:body,camera:camera), "Controls must be outside the complete take")
        let patient = ReplayBounds(low:[-0.35,0,-3.1],high:[0.35,1.85,-2.5])
        let beside = ReplayPlacementPolicy.initial(camera:camera,floors:[floor],take:take,patient:patient,obstacles:[])!
        precondition(abs(beside.ground.x) > 0.8)
        precondition(!ReplayPlacementPolicy.obscures(ReplayPlacementPolicy.body(at:beside.ground,take:take),patient:patient,camera:camera))
        let behindPatient = ReplayBounds(low:[-0.3,0,-5.5],high:[0.3,1.8,-5])
        precondition(ReplayPlacementPolicy.obscures(ReplayPlacementPolicy.body(at:[0,0,-2.7],take:take),patient:behindPatient,camera:camera), "Depth separation alone cannot protect the patient's line of sight")
        precondition(ReplayPlacementPolicy.initial(camera:camera,floors:[],take:take,patient:nil,obstacles:[]) == nil)
        let narrow = ReplayFloorPatch(transform:matrix_identity_float4x4,width:0.4,depth:20)
        precondition(ReplayPlacementPolicy.initial(camera:camera,floors:[narrow],take:take,patient:nil,obstacles:[]) == nil)
        let blocked = ReplayBounds(low:[-10,0,-10],high:[10,3,10])
        precondition(ReplayPlacementPolicy.initial(camera:camera,floors:[floor],take:take,patient:nil,obstacles:[blocked]) == nil)
        let far = ReplayPlacementPolicy.placement(near:[0,99,-100],camera:camera,floors:[floor],take:take,patient:nil,obstacles:[])!
        precondition(abs(far.ground.z + ReplayPlacementPolicy.maximumDistance) < 0.001 && far.ground.y == 0)
        var raised = matrix_identity_float4x4; raised.columns.3.y = 0.3
        let raisedFloor = ReplayFloorPatch(transform:raised,width:20,depth:20)
        let upstairs = ReplayPlacementPolicy.initial(camera:camera,floors:[raisedFloor],take:take,patient:nil,obstacles:[])!
        precondition(abs(upstairs.ground.y-0.3) < 0.001)
        var opacity: Float = 1
        opacity = ReplayPlacementPolicy.opacity(opacity,obscured:true,delta:0.02)
        precondition(opacity > 0.8 && opacity < 1, "Patient protection fades instead of snapping")
        for _ in 0..<50 { opacity = ReplayPlacementPolicy.opacity(opacity,obscured:true,delta:0.02) }
        precondition(opacity < 0.02)
        for _ in 0..<50 { opacity = ReplayPlacementPolicy.opacity(opacity,obscured:false,delta:0.02) }
        precondition(opacity > 0.98)
        print("PASS: floor contact, life-size bounds, patient sightline exclusion, side controls, floor/obstacle rejection, grounded range, smooth fading")
    }
}
