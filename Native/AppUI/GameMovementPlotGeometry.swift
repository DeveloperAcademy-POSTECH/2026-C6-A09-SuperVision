import Foundation

/// Display geometry only. Shared metre scale for both layers; no surface reconstruction.
struct GameMovementPlotGeometry {
    struct Mark {
        let position: GameResultPoint
        let count: Int
    }
    let lower: GameResultPoint
    let upper: GameResultPoint
    let center: GameResultPoint
    let radius: Double
    init(points: [GameResultPoint]) {
        let valid = points.filter(\.isFinite)
        func limits(_ values: [Double]) -> (Double, Double) {
            let low = values.min() ?? -0.2, high = values.max() ?? 0.2
            let middle = (low+high)/2, half = max(0.2, (high-low)/2) + 0.04
            return (middle-half, middle+half)
        }
        let x = limits(valid.map(\.x)), y = limits(valid.map(\.y)), z = limits(valid.map(\.z))
        lower = .init(x: x.0, y: y.0, z: z.0); upper = .init(x: x.1, y: y.1, z: z.1)
        center = .init(x: (x.0+x.1)/2, y: (y.0+y.1)/2, z: (z.0+z.1)/2)
        radius = sqrt(pow((x.1-x.0)/2,2) + pow((y.1-y.0)/2,2) + pow((z.1-z.0)/2,2))
    }
    /// Orthographic orbit camera: returns normalized screen x/y and camera depth.
    func project(_ p: GameResultPoint, yaw: Double, pitch: Double) -> (x: Double, y: Double, depth: Double) {
        let x = p.x-center.x, y = p.y-center.y, z = p.z-center.z
        let horizontal = x*cos(yaw) + z*sin(yaw)
        let depth = -x*sin(yaw) + z*cos(yaw)
        return (horizontal/radius, (y*cos(pitch)+depth*sin(pitch))/radius,
                (-y*sin(pitch)+depth*cos(pitch))/radius)
    }
    /// A mark represents an occupied 2cm cell, retaining an actual observation as its position.
    /// Count controls dot size; empty cells never produce marks.
    static func marks(_ points: [GameResultPoint]) -> [Mark] {
        struct Cell: Hashable { let x: Double; let y: Double; let z: Double }
        var cells: [Cell: Int] = [:], marks: [Mark] = []
        for p in points where p.isFinite {
            let key = Cell(x: floor(p.x/0.02), y: floor(p.y/0.02), z: floor(p.z/0.02))
            if let i = cells[key] { marks[i] = Mark(position: marks[i].position, count: marks[i].count+1) }
            else { cells[key] = marks.count; marks.append(Mark(position: p, count: 1)) }
        }
        return marks
    }
}
