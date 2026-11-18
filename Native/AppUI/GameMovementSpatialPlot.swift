import SwiftUI
import RealityKit
import Spatial
import UIKit

/// Actual stereo geometry in the result panel, not a Canvas projection.
struct GameMovementPlot: View {
    let initial: [GameResultPoint]
    let gameplay: [GameResultPoint]
    @Binding var angle: Double
    @Binding var elevation: Double
    @State private var scene = GameMovementPlotScene()
    @State private var layoutRevision = 0
    @State private var dragOrigin: (Double, Double)?
    @State private var renderFailed = false

    var body: some View {
        GeometryReader3D { geometry in
            RealityView { content in
                content.add(scene.root)
                update(content: content, frame: geometry.frame(in: .global))
            } update: { content in
                let _ = layoutRevision
                update(content: content, frame: geometry.frame(in: .global))
            }
            .task(id: geometry.frame(in: .global)) {
                await Task.yield()
                guard !Task.isCancelled else { return }
                layoutRevision += 1
            }
        }
        .frame(depth: 0, alignment: .center)
        .overlay {
            Color.clear.contentShape(Rectangle())
                .gesture(DragGesture().onChanged { value in
                    if dragOrigin == nil { dragOrigin = (angle, elevation) }
                    guard let origin = dragOrigin else { return }
                    angle = origin.0 + value.translation.width * 0.008
                    elevation = min(1.1, max(-0.1, origin.1 + value.translation.height * 0.006))
                }.onEnded { _ in dragOrigin = nil })
        }
        .overlay {
            if renderFailed {
                ContentUnavailableView("3D 표시를 불러오지 못했어요", systemImage: "exclamationmark.triangle")
            } else if !initial.contains(where: \.isFinite) && !gameplay.contains(where: \.isFinite) {
                ContentUnavailableView("움직임 기록 없음", systemImage: "figure.climbing",
                                       description: Text("이번 게임에서 유효한 손 위치를 기록하지 못했어요"))
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("3차원 움직임 범위. 보라색 빈 마름모는 초기 측정, 파란 구체는 게임 중 손 위치. 초기 측정 \(initial.filter(\.isFinite).count)개, 게임 중 손 위치 \(gameplay.filter(\.isFinite).count)개 관측점")
        .accessibilityHint("드래그하여 회전하거나 아래 슬라이더로 보는 방향을 조절하세요")
    }

    private func update(content: RealityViewContent, frame: Rect3D) {
        do {
            try scene.setPoints(initial: initial, gameplay: gameplay)
            scene.fit(in: content.convert(frame, from: .global, to: .scene),
                      planeZ: content.convert(Point3D.zero, from: .local, to: .scene).z,
                      yaw: angle, pitch: elevation)
            if renderFailed { Task { @MainActor in renderFailed = false } }
        } catch {
            if !renderFailed { Task { @MainActor in renderFailed = true } }
            NSLog("[GameMovementPlot] Failed to create geometry: %@", String(describing: error))
        }
    }
}

/// One merged mesh per layer; rotating never rebuilds thousands of recorded dots.
@MainActor
final class GameMovementPlotScene {
    let root = Entity()
    private let orbit = Entity()
    private var lastInitial: [GameResultPoint]?
    private var lastGameplay: [GameResultPoint]?
    private var labels: [Entity] = []

    init() { root.addChild(orbit) }

    func setPoints(initial: [GameResultPoint], gameplay: [GameResultPoint]) throws {
        guard lastInitial != initial || lastGameplay != gameplay else { return }
        let geometry = GameMovementPlotGeometry(points: initial + gameplay)
        let lo = geometry.lower, hi = geometry.upper
        func position(_ point: GameResultPoint) -> SIMD3<Float> {
            let p = geometry.project(point, yaw: 0, pitch: 0)
            return [Float(p.x), Float(p.y), Float(p.depth)]
        }
        var guide = GameMovementPlotMesh()
        func line(_ a: GameResultPoint, _ b: GameResultPoint) {
            guide.line(position(a), position(b), radius: 0.002)
        }
        for i in 0...4 {
            let t = Double(i)/4, x = lo.x + (hi.x-lo.x)*t, z = lo.z + (hi.z-lo.z)*t
            line(.init(x:x,y:lo.y,z:lo.z), .init(x:x,y:lo.y,z:hi.z))
            line(.init(x:lo.x,y:lo.y,z:z), .init(x:hi.x,y:lo.y,z:z))
        }
        for x in [lo.x, hi.x] {
            line(.init(x:x,y:lo.y,z:hi.z), .init(x:x,y:hi.y,z:hi.z))
        }
        line(.init(x:lo.x,y:hi.y,z:hi.z), .init(x:hi.x,y:hi.y,z:hi.z))
        var measured = GameMovementPlotMesh(), played = GameMovementPlotMesh()
        for mark in GameMovementPlotGeometry.marks(initial) {
            measured.diamond(at: position(mark.position))
        }
        for mark in GameMovementPlotGeometry.marks(gameplay) {
            played.sphere(at: position(mark.position), radius: Float(min(0.029, 0.016 + log2(Double(mark.count))*0.0025)))
        }
        // Build fully before swapping, so a failed mesh cannot leave a partial chart.
        let next = Entity()
        for (mesh, color, name) in [(guide, UIColor(white: 0.42, alpha: 1), "Coordinate guides"),
                                    (measured, UIColor.systemPurple, "Initial measured positions"),
                                    (played, UIColor.cyan, "Recorded gameplay positions")] where !mesh.indices.isEmpty {
            next.addChild(try mesh.entity(color: color, name: name))
        }
        let nextLabels = [
            label("위쪽", at: position(.init(x:lo.x,y:hi.y,z:hi.z)) + [0,0.10,0]),
            label("앞쪽", at: position(.init(x:lo.x,y:lo.y,z:lo.z)) + [0,-0.10,0]),
            label("좌우", at: position(.init(x:hi.x,y:lo.y,z:hi.z)) + [0.12,0,0])
        ]
        nextLabels.forEach { next.addChild($0) }
        Array(orbit.children).forEach { $0.removeFromParent() }
        orbit.addChild(next)
        labels = nextLabels
        lastInitial = initial; lastGameplay = gameplay
    }

    func fit(in frame: BoundingBox, planeZ: Float, yaw: Double, pitch: Double) {
        guard frame.extents.x.isFinite, frame.extents.y.isFinite, planeZ.isFinite,
              frame.extents.x > 0, frame.extents.y > 0 else { return }
        // A rotation-invariant sphere keeps XYZ at the same scale, with room for labels.
        // Keep all geometry just in front of the glass rather than behind the card.
        let scale = min(frame.extents.x, frame.extents.y) / 2.7
        root.scale = SIMD3(repeating: scale)
        root.position = [0, 0, planeZ + scale * 1.25]
        orbit.orientation = simd_quatf(angle: -Float(pitch), axis: [1,0,0])
            * simd_quatf(angle: Float(yaw), axis: [0,1,0])
        labels.forEach { $0.orientation = orbit.orientation.inverse }
    }

    private func label(_ text: String, at point: SIMD3<Float>) -> Entity {
        let entity = ModelEntity(mesh: .generateText(text, extrusionDepth: 0,
            font: .systemFont(ofSize: 0.1), alignment: .center),
            materials: [UnlitMaterial(color: .white)])
        let bounds = entity.visualBounds(relativeTo: entity)
        let wrapper = Entity()
        entity.position = -bounds.center
        wrapper.addChild(entity); wrapper.position = point
        return wrapper
    }
}

private extension GameMovementPlotMesh {
    @MainActor func entity(color: UIColor, name: String) throws -> ModelEntity {
        var descriptor = MeshDescriptor(name: name)
        descriptor.positions = .init(positions)
        descriptor.primitives = .triangles(indices)
        descriptor.materials = .perFace(shades)
        var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
        color.getRed(&r, green: &g, blue: &b, alpha: &a)
        let materials = [0.48, 0.66, 0.84, 1.0].map { brightness in
            UnlitMaterial(color: UIColor(red:r*brightness, green:g*brightness, blue:b*brightness, alpha:1))
        }
        let entity = ModelEntity(mesh: try .generate(from: [descriptor]), materials: materials)
        entity.name = name
        return entity
    }
}
