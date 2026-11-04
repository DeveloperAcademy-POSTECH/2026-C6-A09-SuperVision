import RealityKit
import simd
import UIKit

/// Draws captured palm paths and the calibrated outlines in their measured
/// world frame. The result root must be independent of the moving guide root.
@MainActor
final class ROMResultRenderer {
    private let content = Entity()
    private var lastSummary: ROMCalibrationSummary?
    private var lastSelection: ROMResultSelection?

    init(root: Entity) {
        content.name = "ROM calibrated result"
        root.addChild(content)
    }

    func clear() {
        Array(content.children).forEach { $0.removeFromParent() }
        lastSummary = nil
        lastSelection = nil
    }

    func update(summary: ROMCalibrationSummary, selection: ROMResultSelection) {
        guard summary != lastSummary || selection != lastSelection else { return }
        clear()
        lastSummary = summary
        lastSelection = selection
        for side in summary.sides where selection.hand == side.side {
            let candidates = [
                (ROMPlane.horizontal, side.horizontalEllipse),
                (ROMPlane.coronal, side.coronalEllipse),
                (ROMPlane.sagittal, side.sagittalEllipse)
            ]
            for (plane, ellipse) in candidates where selection.plane == nil || selection.plane == plane {
                guard let capture = side.captures.last(where: { $0.plane == plane }) else { continue }
                let color = Self.color(plane)
                if selection.showRawPaths {
                    var raw = TubeLines()
                    let groups = Self.observedGroups(capture)
                    let pointCount = groups.reduce(0) { $0 + $1.count }
                    let step = max(1, Int(ceil(Double(pointCount) / 300)))
                    for group in groups {
                        let sampled = Self.decimate(group, step: step)
                        if sampled.count == 1 {
                            raw.addPoint(capture.referenceFrame.localToWorld(sampled[0]))
                            continue
                        }
                        for index in 1..<sampled.count {
                            raw.add(capture.referenceFrame.localToWorld(sampled[index - 1]),
                                    capture.referenceFrame.localToWorld(sampled[index]), radius: 0.0025)
                        }
                    }
                    add(raw, color: color, opacity: 0.95, name: "Captured \(side.side) \(plane)")
                }
                // An incomplete capture is shown as observations only. Never
                // synthesize a normal arc or ellipse for missing measurements.
                guard selection.showVolume, capture.summary.isValid, let ellipse else { continue }
                let points = Array(ellipse.sampledPoints(count: 96).prefix(96))
                guard points.count >= 3 else { continue }
                let observed = Self.observedBins(capture, center: ellipse.center,
                                                 radii: ellipse.radii, count: points.count)
                var measured = TubeLines()
                var inferred = TubeLines()
                for index in points.indices {
                    let next = (index + 1) % points.count
                    let from = summary.referenceFrame.localToWorld(points[index])
                    let to = summary.referenceFrame.localToWorld(points[next])
                    if observed[index] {
                        measured.add(from, to, radius: 0.0018)
                    } else if index % 4 < 2 {
                        inferred.add(from, to, radius: 0.0011)
                    }
                }
                add(measured, color: color, opacity: 0.78, name: "Observed fitted arc \(side.side) \(plane)")
                add(inferred, color: color, opacity: 0.27, name: "Inferred ellipse \(side.side) \(plane)")
            }
            if selection.showVolume, selection.plane == nil, side.hasValidVolume, let bounds = side.volumeBounds {
                var volume = TubeLines()
                let minimum = bounds.minimum
                let maximum = bounds.maximum
                for index in 1..<10 {
                    let y = minimum.y + (maximum.y - minimum.y) * Float(index) / 10
                    appendContour(to: &volume, side: side, frame: summary.referenceFrame,
                                  origin: [minimum.x, y, minimum.z],
                                  firstAxis: [maximum.x - minimum.x, 0, 0],
                                  secondAxis: [0, 0, maximum.z - minimum.z])
                }
                for index in 1..<6 {
                    let fraction = Float(index) / 6
                    let x = minimum.x + (maximum.x - minimum.x) * fraction
                    appendContour(to: &volume, side: side, frame: summary.referenceFrame,
                                  origin: [x, minimum.y, minimum.z],
                                  firstAxis: [0, maximum.y - minimum.y, 0],
                                  secondAxis: [0, 0, maximum.z - minimum.z])
                    let z = minimum.z + (maximum.z - minimum.z) * fraction
                    appendContour(to: &volume, side: side, frame: summary.referenceFrame,
                                  origin: [minimum.x, minimum.y, z],
                                  firstAxis: [maximum.x - minimum.x, 0, 0],
                                  secondAxis: [0, maximum.y - minimum.y, 0])
                }
                let color = side.side == .right ? UIColor.cyan : UIColor.systemPink
                add(volume, color: color, opacity: 0.16, name: "Estimated reach space \(side.side)")
            }
        }
    }

    private func appendContour(to mesh: inout TubeLines, side: ROMSideCalibration,
                               frame: ROMReferenceFrame, origin: SIMD3<Float>,
                               firstAxis: SIMD3<Float>, secondAxis: SIMD3<Float>) {
        let count = 24
        for first in 0..<count {
            for second in 0..<count {
                let a = origin + firstAxis * (Float(first) / Float(count)) + secondAxis * (Float(second) / Float(count))
                let b = a + firstAxis / Float(count)
                let c = b + secondAxis / Float(count)
                let d = a + secondAxis / Float(count)
                let corners = [a, b, c, d]
                let inside = corners.map { side.contains(localPoint: $0) }
                var crossings: [SIMD3<Float>] = []
                for edge in 0..<4 {
                    let next = (edge + 1) % 4
                    guard inside[edge] != inside[next] else { continue }
                    var from = corners[edge]
                    var to = corners[next]
                    let fromInside = inside[edge]
                    for _ in 0..<6 {
                        let midpoint = (from + to) / 2
                        if side.contains(localPoint: midpoint) == fromInside { from = midpoint }
                        else { to = midpoint }
                    }
                    crossings.append((from + to) / 2)
                }
                if crossings.count >= 2 {
                    for pair in stride(from: 0, to: crossings.count - 1, by: 2) {
                        mesh.add(frame.localToWorld(crossings[pair]), frame.localToWorld(crossings[pair + 1]), radius: 0.0008)
                    }
                }
            }
        }
    }

    private func add(_ lines: TubeLines, color: UIColor, opacity: Float, name: String) {
        guard !lines.positions.isEmpty else { return }
        var descriptor = MeshDescriptor(name: name)
        descriptor.positions = .init(lines.positions)
        descriptor.primitives = .triangles(lines.indices)
        guard let mesh = try? MeshResource.generate(from: [descriptor]) else { return }
        var material = UnlitMaterial()
        material.color = .init(tint: color)
        material.blending = .transparent(opacity: .init(floatLiteral: opacity))
        material.writesDepth = false
        let entity = ModelEntity(mesh: mesh, materials: [material])
        entity.name = name
        content.addChild(entity)
    }

    private static func observedGroups(_ capture: ROMPlaneCapture) -> [[SIMD3<Float>]] {
        var groups: [[SIMD3<Float>]] = []
        var current: [SIMD3<Float>] = []
        var lastTimestamp: TimeInterval?
        var lastObserved: SIMD3<Float>?
        for sample in capture.samples {
            guard sample.timestamp.isFinite, finite(sample.localPalmCenter),
                  lastTimestamp.map({ sample.timestamp > $0 }) ?? true else { continue }
            let continuityBreak = lastTimestamp.map { sample.timestamp - $0 > 0.25 } == true ||
                lastObserved.map { simd_distance($0, sample.localPalmCenter) > 0.25 } == true
            if sample.startsNewSegment || continuityBreak {
                if !current.isEmpty { groups.append(current) }
                current = []
            }
            lastTimestamp = sample.timestamp
            lastObserved = sample.localPalmCenter
            if current.last.map({ simd_distance($0, sample.localPalmCenter) >= 0.008 }) ?? true {
                current.append(sample.localPalmCenter)
            }
        }
        if !current.isEmpty { groups.append(current) }
        return groups
    }

    private static func decimate(_ points: [SIMD3<Float>], step: Int) -> [SIMD3<Float>] {
        guard !points.isEmpty else { return [] }
        var result = stride(from: 0, to: points.count, by: step).map { points[$0] }
        if let last = points.last, result.last != last { result.append(last) }
        return result
    }

    private static func observedBins(_ capture: ROMPlaneCapture, center: SIMD3<Float>,
                                     radii: SIMD2<Float>, count: Int) -> [Bool] {
        var bins = Array(repeating: false, count: count)
        guard radii.x > 0, radii.y > 0 else { return bins }
        var previousAngle: Float?
        var previousTimestamp: TimeInterval?
        var previousPosition: SIMD3<Float>?
        for sample in capture.samples {
            let offset = sample.localPalmCenter - center
            let coordinates: SIMD2<Float>
            switch capture.plane {
            case .horizontal: coordinates = [offset.x, offset.z]
            case .coronal: coordinates = [offset.x, offset.y]
            case .sagittal: coordinates = [offset.y, offset.z]
            }
            guard finite(sample.localPalmCenter), sample.timestamp.isFinite else { continue }
            if sample.startsNewSegment {
                previousAngle = nil
                previousTimestamp = nil
                previousPosition = nil
            }
            var angle = atan2(coordinates.y / radii.y, coordinates.x / radii.x)
            if angle < 0 { angle += 2 * .pi }
            let bin = min(count - 1, Int(angle / (2 * .pi) * Float(count)))
            bins[bin] = true
            if let previousAngle, let previousTimestamp, let previousPosition,
               sample.timestamp > previousTimestamp, sample.timestamp - previousTimestamp <= 0.25,
               simd_distance(previousPosition, sample.localPalmCenter) <= 0.25 {
                var delta = angle - previousAngle
                if delta > .pi { delta -= 2 * .pi }
                if delta < -.pi { delta += 2 * .pi }
                if abs(delta) <= .pi / 9 {
                    let steps = max(1, Int(ceil(abs(delta) / (2 * .pi) * Float(count))))
                    for step in 0...steps {
                        var interpolated = previousAngle + delta * Float(step) / Float(steps)
                        if interpolated < 0 { interpolated += 2 * .pi }
                        if interpolated >= 2 * .pi { interpolated -= 2 * .pi }
                        bins[min(count - 1, Int(interpolated / (2 * .pi) * Float(count)))] = true
                    }
                }
            }
            previousAngle = angle
            previousTimestamp = sample.timestamp
            previousPosition = sample.localPalmCenter
        }
        return bins
    }

    private static func color(_ plane: ROMPlane) -> UIColor {
        switch plane {
        case .horizontal: return UIColor(red: 184.0 / 255, green: 1, blue: 0, alpha: 1)
        case .coronal: return .cyan
        case .sagittal: return .orange
        }
    }

    private nonisolated static func finite(_ point: SIMD3<Float>) -> Bool {
        point.x.isFinite && point.y.isFinite && point.z.isFinite
    }

    /// Six-sided tube segments are merged into one mesh per visual layer, rather
    /// than creating hundreds of entities that update with the user's head.
    private struct TubeLines {
        var positions: [SIMD3<Float>] = []
        var indices: [UInt32] = []

        mutating func addPoint(_ p: SIMD3<Float>) {
            let r: Float = 0.004
            let base = UInt32(positions.count)
            positions += [p+[r,0,0], p+[0,r,0], p+[-r,0,0], p+[0,-r,0], p+[0,0,r], p+[0,0,-r]]
            for i in 0..<4 {
                let a = base + UInt32(i), b = base + UInt32((i+1)%4)
                indices += [a, b, base+4, b, a, base+5]
            }
        }

        mutating func add(_ from: SIMD3<Float>, _ to: SIMD3<Float>, radius: Float) {
            let offset = to - from
            let length = simd_length(offset)
            guard ROMResultRenderer.finite(from), ROMResultRenderer.finite(to), length.isFinite, length > 0.0001 else { return }
            let direction = offset / length
            let reference = abs(direction.y) > 0.9 ? SIMD3<Float>(1, 0, 0) : SIMD3<Float>(0, 1, 0)
            let first = simd_normalize(simd_cross(direction, reference)) * radius
            let second = simd_normalize(simd_cross(direction, first)) * radius
            let base = UInt32(positions.count)
            let sides = 6
            for index in 0..<sides {
                let angle = Float(index) * 2 * .pi / Float(sides)
                let radial = first * cos(angle) + second * sin(angle)
                positions.append(from + radial)
                positions.append(to + radial)
            }
            for index in 0..<sides {
                let next = (index + 1) % sides
                let a = base + UInt32(index * 2)
                let b = a + 1
                let c = base + UInt32(next * 2)
                let d = c + 1
                indices.append(contentsOf: [a, c, b, b, c, d])
            }
        }
    }
}
