//
//  PatientGuide.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import simd

enum HeadRecognitionGuide {
    static let halfWidth: Float = 0.25
    static let halfHeight: Float = 0.42
    static func contains(_ frame: PoseFrame?, camera: simd_float4x4) -> Bool {
        guard let frame, frame.usable else { return false }
        let view = simd_inverse(camera)
        for id: JointID in [.head,.leftShoulder,.rightShoulder,.pelvis,.leftAnkle,.rightAnkle] {
            guard let point = frame.point(id) else { continue }
            let p = view * SIMD4<Float>(point, 1), depth = -p.z
            guard depth >= 0.8, depth <= 5, abs(p.x / depth) <= halfWidth, abs(p.y / depth) <= halfHeight else { return false }
        }
        return true
    }
}

enum PatientGuideMode {
    case hidden, searching, locked
    static func resolve(screen: AppScreen, phase: MeasurementPhase, repetitions: Int) -> Self {
        guard screen == .measurement else { return .hidden }
        if [.detecting,.failed].contains(phase) { return .searching }
        if [.detected,.ready,.running,.stopped].contains(phase), repetitions < 5 { return .locked }
        return .hidden
    }
}
enum PatientGuideAttention: String {
    case aligned, caution, outside, lost
}

/// A patient-facing world-space rectangle; camera motion cannot change its bounds.
struct PatientGuideGeometry {
    var center: SIMD3<Float>
    var rotation: simd_quatf
    var width: Float
    var height: Float
    init?(_ frame: PoseFrame?) {
        guard let frame, frame.renderable else { return nil }
        let validPoints = frame.validJointIDs.compactMap { frame.point($0) }
        let originPoint = frame.point(.pelvis) ?? validPoints.reduce(.zero, +) / Float(validPoints.count)
        let forward = frame.forward.simd
        let yaw = forward.x.isFinite && forward.z.isFinite ? atan2(forward.x,forward.z) : 0
        let facing = simd_quatf(angle:yaw,axis:[0,1,0])
        rotation = facing
        let origin = SIMD3<Float>(originPoint.x,0,originPoint.z)
        let points = JointID.allCases.compactMap { frame.point($0).map { facing.inverse.act($0-origin) } }
        guard let first = points.first else { return nil }
        var low = first, high = first
        for p in points { low=simd_min(low,p); high=simd_max(high,p) }
        low -= [0.11,0.07,0]; high += [0.11,0.15,0.08]
        width = max(0.55,high.x-low.x); height = max(0.8,high.y-low.y)
        center = origin+rotation.act([(low.x+high.x)/2,(low.y+high.y)/2,high.z])
    }
    func viewOffset(camera: simd_float4x4) -> (score: Float, direction: SIMD2<Float>) {
        let p = simd_inverse(camera)*SIMD4<Float>(center,1), depth = -p.z
        if depth <= 0.1 { return (.infinity,[p.x < 0 ? -1:1,0]) }
        let direction = SIMD2<Float>(p.x/depth/HeadRecognitionGuide.halfWidth,p.y/depth/HeadRecognitionGuide.halfHeight)
        return (max(abs(direction.x),abs(direction.y)),direction)
    }
}

/// Hysteresis and a short dwell avoid flickering warnings while the wearer moves naturally.
struct PatientGuideAttentionMonitor {
    private(set) var value: PatientGuideAttention = .aligned
    private var pending: PatientGuideAttention = .aligned
    private var dwell = 0.0
    mutating func update(frame: PoseFrame?, camera: simd_float4x4, delta: Double) {
        guard let geometry = PatientGuideGeometry(frame) else { value = .lost; dwell=0; return }
        let score = geometry.viewOffset(camera:camera).score
        let desired: PatientGuideAttention
        if score > (value == .outside ? 1.15:1.4) { desired = .outside }
        else if score > (value == .caution || value == .outside ? 0.75:0.9) { desired = .caution }
        else { desired = .aligned }
        if value == .lost { value=desired; pending=desired; dwell=0; return }
        if desired == value { pending=desired; dwell=0; return }
        if pending != desired { pending=desired; dwell=0 }
        dwell += max(0,min(0.1,delta))
        if dwell >= 0.18 { value=desired; dwell=0 }
    }
}
