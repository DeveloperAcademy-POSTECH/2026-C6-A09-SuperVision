import Foundation
import simd

// Finite detected surface extents in world coordinates. This is not full-body collision protection.
struct DetectedSurface {
    var id = UUID()
    var kind: String
    var worldFromSurface: simd_float4x4
    var width: Float
    var depth: Float

    func intersects(from a: SIMD3<Float>, to b: SIMD3<Float>, margin: Float) -> Bool {
        guard width > 0, depth > 0 else { return false }
        let inverse = simd_inverse(worldFromSurface)
        let p = inverse * SIMD4<Float>(a, 1), q = inverse * SIMD4<Float>(b, 1)
        let origin = SIMD3<Float>(p.x,p.y,p.z), delta = SIMD3<Float>(q.x-p.x,q.y-p.y,q.z-p.z)
        let half = SIMD3<Float>(width/2 + margin, margin, depth/2 + margin)
        guard origin.x.isFinite, origin.y.isFinite, origin.z.isFinite else { return false }
        var entry: Float = 0, exit: Float = 1
        for axis in 0..<3 {
            if abs(delta[axis]) < 0.000001 {
                if abs(origin[axis]) > half[axis] { return false }
            } else {
                let t1 = (-half[axis]-origin[axis])/delta[axis]
                let t2 = (half[axis]-origin[axis])/delta[axis]
                entry = max(entry,min(t1,t2)); exit = min(exit,max(t1,t2))
                if entry > exit { return false }
            }
        }
        return true
    }
}

struct EnvironmentSnapshot {
    var isRunning: Bool
    var surfaces: [DetectedSurface]
    var hasObservation: Bool { isRunning && !surfaces.isEmpty }
    static var demoClear: EnvironmentSnapshot {
        EnvironmentSnapshot(isRunning: true, surfaces: [DetectedSurface(kind: DynoLanguage.localized("바닥"), worldFromSurface: matrix_identity_float4x4, width: 8, depth: 8)])
    }
}
struct EnvironmentCheck: Codable {
    var time: Double
    var outcome: String
    var routes: [ReachRoute]
    var surfaceKinds: [String]
}
enum EnvironmentGeometry {
    static func handConflicts(from start: SIMD3<Float>, to end: SIMD3<Float>, surfaces: [DetectedSurface], margin: Float) -> [String] {
        Array(Set(surfaces.filter { $0.intersects(from: start, to: end, margin: margin) }.map(\.kind))).sorted()
    }
    static func conflicts(route: ReachRoute, baseline: SIMD3<Float>, right: SIMD3<Float>, forward: SIMD3<Float>,
                          configuration: ReachConfiguration, hand: AffectedHand, sweeps: SweepLevels, surfaces: [DetectedSurface]) -> [String] {
        // Range finding has no imposed target/path. The session still checks the actual hand.
        if route.isRangeFinding || route.isThreePlane { return [] }
        func world(_ p: SIMD3<Float>) -> SIMD3<Float> { baseline + right*p.x + SIMD3<Float>(0,p.y,0) - forward*p.z }
        var previous = baseline
        var kinds: Set<String> = []
        // Includes approach from the hand origin to horizontal guides, not just their endpoints.
        for i in 0...80 {
            let point = world(route.offset(progress: Float(i)/80, hand: hand, sweeps: sweeps))
            for surface in surfaces where surface.intersects(from: previous, to: point, margin: configuration.obstacleMargin) { kinds.insert(surface.kind) }
            previous = point
        }
        return kinds.sorted()
    }
}
