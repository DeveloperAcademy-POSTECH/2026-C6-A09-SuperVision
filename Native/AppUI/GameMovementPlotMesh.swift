import Foundation
import simd

/// Shaded low-poly spheres and wire diamonds. Materials are unlit so the game's
/// changing environment light cannot dim the chart. Geometry still has real depth.
struct GameMovementPlotMesh {
    var positions: [SIMD3<Float>] = []
    var indices: [UInt32] = []
    var shades: [UInt32] = []

    mutating func triangle(_ a: SIMD3<Float>, _ b: SIMD3<Float>, _ c: SIMD3<Float>, shade: UInt32 = 3) {
        let first = UInt32(positions.count)
        positions += [a,b,c]; indices += [first, first+1, first+2]; shades.append(shade)
    }

    mutating func sphere(at center: SIMD3<Float>, radius: Float) {
        let rows = 6, columns = 10
        func normal(_ row: Int, _ column: Int) -> SIMD3<Float> {
            let a = Float(row) * .pi / Float(rows), b = Float(column) * 2 * .pi / Float(columns)
            return [sin(a)*cos(b), cos(a), sin(a)*sin(b)]
        }
        let light = simd_normalize(SIMD3<Float>(-0.4, 0.7, 1))
        func shade(_ a: SIMD3<Float>, _ b: SIMD3<Float>, _ c: SIMD3<Float>) -> UInt32 {
            UInt32(min(3, max(0, Int((simd_dot(simd_normalize(a+b+c), light)+1)*1.99))))
        }
        for row in 0..<rows {
            for column in 0..<columns {
                let a = normal(row,column), b = normal(row+1,column)
                let c = normal(row+1,column+1), d = normal(row,column+1)
                if row < rows-1 { triangle(center+a*radius, center+c*radius, center+b*radius, shade: shade(a,b,c)) }
                if row > 0 { triangle(center+a*radius, center+d*radius, center+c*radius, shade: shade(a,c,d)) }
            }
        }
    }

    mutating func diamond(at center: SIMD3<Float>) {
        let r: Float = 0.025
        let ring: [SIMD3<Float>] = [[r,0,0],[0,r,0],[-r,0,0],[0,-r,0]]
        for i in 0..<4 {
            line(center+ring[i], center+ring[(i+1)%4], radius: 0.003)
            for z in [-r, r] { line(center+ring[i], center+[0,0,z], radius: 0.003) }
        }
    }

    mutating func line(_ a: SIMD3<Float>, _ b: SIMD3<Float>, radius: Float) {
        let direction = simd_normalize(b-a)
        let up: SIMD3<Float> = abs(direction.y) > 0.9 ? [1,0,0] : [0,1,0]
        let u = simd_normalize(simd_cross(direction, up))*radius
        let v = simd_normalize(simd_cross(direction, u))*radius
        let ring = [u,v,-u,-v]
        for i in 0..<4 {
            let j = (i+1)%4
            triangle(a+ring[i], a+ring[j], b+ring[i])
            triangle(b+ring[i], a+ring[j], b+ring[j])
        }
    }

}
