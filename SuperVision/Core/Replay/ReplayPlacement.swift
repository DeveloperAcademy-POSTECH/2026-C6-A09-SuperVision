//
//  ReplayPlacement.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

struct ReplayEnvironment {
    var floors: [ReplayFloorPatch]
    var obstacles: [ReplayBounds]
}

/// World-space meters. Used by both live adapters and the simulator, without entity names.
struct ReplayBounds {
    var low: SIMD3<Float>
    var high: SIMD3<Float>
    var center: SIMD3<Float> { (low + high) / 2 }
    var corners: [SIMD3<Float>] {
        [low.x,high.x].flatMap { x in [low.y,high.y].flatMap { y in [low.z,high.z].map { [x,y,$0] } } }
    }
    func intersects(_ other: Self, margin: Float = 0) -> Bool {
        (0..<3).allSatisfy { low[$0] < other.high[$0] + margin && high[$0] > other.low[$0] - margin }
    }
    init(low: SIMD3<Float>, high: SIMD3<Float>) { self.low = low; self.high = high }
    init?(points: [SIMD3<Float>], margin: Float = 0.08) {
        let valid = points.filter { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite }
        guard let first = valid.first else { return nil }
        low = first; high = first
        for point in valid { low = simd_min(low,point); high = simd_max(high,point) }
        low -= SIMD3(repeating: margin); high += SIMD3(repeating: margin)
    }
}

struct ReplayFloorPatch {
    var transform: simd_float4x4
    var width: Float
    var depth: Float
    var height: Float { transform.columns.3.y }
    func contains(_ bounds: ReplayBounds) -> Bool {
        let inverse = simd_inverse(transform)
        // Never treat tables, tilted surfaces or an invalid estimate as a floor.
        guard width.isFinite, depth.isFinite, width > 0, depth > 0,
              transform.columns.1.y > 0.98 else { return false }
        return bounds.corners.allSatisfy { point in
            let p = inverse * SIMD4(point.x,height,point.z,1)
            return abs(p.x) + 0.12 <= width / 2 && abs(p.z) + 0.12 <= depth / 2
        }
    }
}

struct ReplayPlacement {
    /// Ground point at the horizontal center of the take.
    var ground: SIMD3<Float>
    var yaw: Float
    var panel: SIMD3<Float>
}

enum ReplayPlacementPolicy {
    static let minimumDistance: Float = 1.5
    static let maximumDistance: Float = 3.5

    static func body(at ground: SIMD3<Float>, take: ReplayBounds) -> ReplayBounds {
        // Reserve the full take in every yaw, rather than just the current seated pose.
        let half = (take.high-take.low)/2
        let radius = max(0.4, simd_length(SIMD2(half.x,half.z))) + 0.06
        return ReplayBounds(low: ground + [-radius,0,-radius], high: ground + [radius,take.high.y-take.low.y,radius])
    }
    static func panelBounds(at point: SIMD3<Float>, camera: simd_float4x4) -> ReplayBounds {
        let right = SIMD3(camera.columns.0.x,0,camera.columns.0.z)
        let size = simd_abs(right)*0.38 + [0.04,0.29,0.04]
        return ReplayBounds(low:point-size,high:point+size)
    }
    static func obscures(_ bounds: ReplayBounds, patient: ReplayBounds?, camera: simd_float4x4) -> Bool {
        guard let patient else { return false }
        if bounds.intersects(patient,margin:0.2) { return true }
        let view = simd_inverse(camera)
        func projected(_ box: ReplayBounds) -> (SIMD2<Float>,SIMD2<Float>)? {
            let points = box.corners.map { view * SIMD4($0,1) }
            // Behind the wearer cannot cover a visible patient. Near-plane crossings
            // are treated conservatively rather than producing enormous invalid bounds.
            guard points.contains(where:{ $0.z < -0.15 }) else { return nil }
            let p = points.map { SIMD2($0.x,$0.y) / max(0.15,-$0.z) }
            return (p.reduce(p[0],simd_min),p.reduce(p[0],simd_max))
        }
        guard let a = projected(bounds), let b = projected(patient) else { return false }
        return a.0.x < b.1.x+0.035 && a.1.x > b.0.x-0.035 && a.0.y < b.1.y+0.035 && a.1.y > b.0.y-0.035
    }
    static func placement(near proposed: SIMD3<Float>, camera: simd_float4x4, floors: [ReplayFloorPatch],
                          take: ReplayBounds, patient: ReplayBounds?, obstacles: [ReplayBounds]) -> ReplayPlacement? {
        let head = SIMD3(camera.columns.3.x,0,camera.columns.3.z)
        var offset = proposed-head; offset.y = 0
        guard offset.x.isFinite, offset.z.isFinite else { return nil }
        let distance = simd_length(offset)
        if distance < 0.01 { offset = [0,0,-1] }
        offset = simd_normalize(offset) * min(maximumDistance,max(minimumDistance,distance))
        for floor in floors {
            let ground = head+offset+SIMD3(0,floor.height,0)
            let body = body(at:ground,take:take)
            guard floor.contains(body), !obscures(body,patient:patient,camera:camera),
                  !obstacles.contains(where:{ body.intersects($0,margin:0.12) }) else { continue }
            let facing = simd_normalize(head-SIMD3(ground.x,0,ground.z))
            let right = SIMD3(-facing.z,0,facing.x)
            let radius = (body.high.x-body.low.x)/2
            let cameraRight = SIMD3(camera.columns.0.x,0,camera.columns.0.z)
            let outward: Float = simd_dot(ground-head,cameraRight)*simd_dot(right,cameraRight) < 0 ? -1 : 1
            for side in [outward,-outward] {
                // Keep the controls above the shoulder and to one side. This
                // leaves the full sit-to-stand silhouette clear in the first view.
                let panel = ground + right*side*(radius+0.1) + [0,2.35,0]
                let bounds = panelBounds(at:panel,camera:camera)
                guard !obscures(bounds,patient:patient,camera:camera),
                      !obscures(bounds,patient:body,camera:camera) else { continue }
                return ReplayPlacement(ground:ground,yaw:atan2(facing.x,facing.z),panel:panel)
            }
        }
        return nil
    }
    static func initial(camera: simd_float4x4, floors: [ReplayFloorPatch], take: ReplayBounds,
                        patient: ReplayBounds?, obstacles: [ReplayBounds]) -> ReplayPlacement? {
        let head = SIMD3(camera.columns.3.x,0,camera.columns.3.z)
        let direction = SIMD3(-camera.columns.2.x,0,-camera.columns.2.z)
        guard simd_length(direction) > 0.1 else { return nil }
        let forward = simd_normalize(direction)
        for angle: Float in [0.42,-0.42,0,0.7,-0.7] {
            let ray = simd_quatf(angle:angle,axis:[0,1,0]).act(forward)
            if let placement = placement(near:head+ray*2.9,camera:camera,floors:floors,take:take,patient:patient,obstacles:obstacles) {
                return placement
            }
        }
        return nil
    }
    static func opacity(_ current: Float, obscured: Bool, delta: Double) -> Float {
        let target: Float = obscured ? 0 : 1
        return current + (target-current)*(1-exp(-Float(max(0,min(delta,0.1)))/0.22))
    }
}
