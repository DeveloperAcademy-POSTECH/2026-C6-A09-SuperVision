//
//  PoseRuntimeChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

@MainActor enum PoseRuntimeChecks {
    private static func checkProjectionAlignment() {
        // Synthetic rectified camera parameters, in the same column-major layout as
        // simd/ARKit. Noncentral principal point + crop must preserve the camera ray.
        let intrinsics = simd_float3x3(columns: ([700,0,0],[0,710,0],[420,345,1]))
        var left = matrix_identity_float4x4, right = matrix_identity_float4x4
        left.columns.3 = [-0.05,0.015,0.025,1]; right.columns.3 = [0.05,0.015,0.025,1]
        let scale: Float = 512.0 / 704
        let calibration = StereoCalibration(leftIntrinsics: intrinsics, leftExtrinsics: left,
            rightExtrinsics: right, scale: scale, cropX: 80, cropY: 0)
        precondition(abs(calibration.cx - 340 * scale) < 0.0001)
        let transposed = StereoCalibration(leftIntrinsics: intrinsics.transpose, leftExtrinsics: left,
            rightExtrinsics: right, scale: scale, cropX: 80, cropY: 0)
        precondition(transposed.cx == calibration.cx && transposed.cy == calibration.cy)
        var zeroX = intrinsics; zeroX.columns.2.x = 0
        let zeroXCalibration = StereoCalibration(leftIntrinsics: zeroX, leftExtrinsics: left,
            rightExtrinsics: right, scale: scale, cropX: 0, cropY: 0)
        precondition(zeroXCalibration.cx == 0 && abs(zeroXCalibration.cy-345*scale) < 0.0001,
                     "Zero principal X must not discard principal Y and move the overlay vertically")
        let pixel = CGPoint(x: 400, y: 170)
        let point = calibration.cameraPoint(pixel: pixel, disparity: -20, polarity: .negative)!
        let back = calibration.pixel(forCameraPoint: point)!
        precondition(abs(back.x-pixel.x) < 0.001 && abs(back.y-pixel.y) < 0.001)
        let centerPixel = CGPoint(x: CGFloat(calibration.cx), y: CGFloat(calibration.cy))
        let centerPoint = calibration.cameraPoint(pixel: centerPixel, disparity: -20, polarity: .negative)!
        precondition(abs(centerPoint.x) < 0.0001 && abs(centerPoint.y) < 0.0001)
        precondition(calibration.cameraPoint(pixel: pixel, disparity: 20, polarity: .negative) == nil)
        for yaw: Float in [-1,0,0.7] {
            var camera = simd_float4x4(simd_quatf(angle: yaw, axis: [0,1,0])
                * simd_quatf(angle: 0.25, axis: [1,0,0])
                * simd_quatf(angle: -0.1, axis: [0,0,1]))
            camera.columns.3 = [1.5,1.6,-0.8,1]
            let worldFromCamera = camera * calibration.deviceFromCamera
            let world = worldFromCamera * SIMD4<Float>(point,1)
            let recovered = worldFromCamera.inverse * world
            let recoveredPixel = calibration.pixel(forCameraPoint: SIMD3(recovered.x,recovered.y,recovered.z))!
            precondition(abs(recoveredPixel.x-pixel.x) < 0.002 && abs(recoveredPixel.y-pixel.y) < 0.002)
            let guide = HeadRecognitionGuide.transform(camera: camera,distance: 1.25)
            let inHead = camera.inverse * guide.columns.3
            precondition(simd_distance(inHead,SIMD4<Float>(0,0,-1.25,1)) < 0.00001,
                         "The search frame must remain centered with a translated/turned head")
            let pose = ProbPoseIntegrationChecks.pose(patientID:UUID(),standing:false,elapsed:0,capture:1)
            let geometry = PatientGuideGeometry(pose)!
            let adjustment = PatientGuideAdjustment(geometry:geometry,camera:camera)!
            let aligned = adjustment.applying(to:geometry)
            let localCenter = camera.inverse * SIMD4<Float>(aligned.center,1)
            precondition(abs(localCenter.x) < 0.00001 && abs(localCenter.y) < 0.00001 && localCenter.z < 0)
            precondition(simd_length((simd_quatf(camera).inverse * aligned.rotation).imag) < 0.00001)
            precondition(aligned.width == geometry.width && aligned.height == geometry.height)
            var moved = geometry; moved.center.x += 0.3
            precondition(simd_distance(adjustment.applying(to:moved).center,aligned.center+SIMD3<Float>(0.3,0,0)) < 0.00001)
            var badCamera = camera; badCamera.columns.3.x = .nan
            precondition(PatientGuideAdjustment(geometry:geometry,camera:badCamera) == nil)
        }
        // The next sample can change calibration; its principal ray must update too.
        var nextIntrinsics = intrinsics; nextIntrinsics.columns.2.x += 25
        let next = StereoCalibration(leftIntrinsics: nextIntrinsics, leftExtrinsics: left,
            rightExtrinsics: right,scale:scale,cropX:80,cropY:0)
        precondition(abs(next.cx-calibration.cx-25*scale) < 0.0001)
        precondition(next.cameraPoint(pixel: centerPixel,disparity:-20,polarity:.negative)!.x < 0)
        print("PASS: cropped camera principal ray, pixel/world reprojection with translated/turned head, per-sample calibration, head-centered search frame")
    }

    static func run() {
        checkProjectionAlignment()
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
