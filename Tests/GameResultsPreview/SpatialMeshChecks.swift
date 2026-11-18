import Foundation
import simd

@main struct SpatialMeshChecks {
    static func main() {
        let center = SIMD3<Float>(0.3, -0.4, -0.7)
        var mesh = GameMovementPlotMesh()
        mesh.sphere(at: center, radius: 0.02)
        precondition(!mesh.positions.isEmpty && mesh.indices.count == mesh.shades.count*3)
        precondition(Set(mesh.shades).count > 1, "Spheres need visible shading without game lights")
        for i in stride(from: 0, to: mesh.indices.count, by: 3) {
            let p = (0..<3).map { mesh.positions[Int(mesh.indices[i+$0])] }
            let normal = simd_cross(p[1]-p[0], p[2]-p[0])
            precondition(simd_dot(normal, (p[0]+p[1]+p[2])/3-center) > 0,
                         "Outside faces must survive back-face culling")
        }
        for p in mesh.positions {
            precondition(p.x.isFinite && p.y.isFinite && p.z.isFinite)
            precondition(abs(simd_length(p-center)-0.02) < 0.00001)
        }
        let depth = mesh.positions.map(\.z)
        precondition(depth.max()!-depth.min()! > 0.035, "A dot must have actual Z depth")
        var diamond = GameMovementPlotMesh()
        diamond.diamond(at: center)
        precondition(diamond.positions.map(\.z).max()!-diamond.positions.map(\.z).min()! > 0.04)
        precondition(diamond.positions.allSatisfy { simd_distance($0, center) < 0.03 })
        precondition(diamond.indices.allSatisfy { Int($0) < diamond.positions.count })
        var grid = GameMovementPlotMesh()
        grid.line([0,0,0], [1,0,0], radius: 0.002)
        precondition(grid.positions.allSatisfy { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite })
        print("PASS: true XYZ sphere/diamond geometry, outward faces, fixed-environment shading, finite mesh indices")
    }
}
