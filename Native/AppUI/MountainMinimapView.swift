//
//  MountainMinimapView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/01/26.
//
import SwiftUI
import Combine
import RealityKit
import UnityFramework

private struct MapPoint: Decodable {
    let x: Float, y: Float, z: Float
    var vector: SIMD3<Float> { [x, y, z] }
}
private struct MapGeometry: Decodable {
    let version: Int
    let vertices: [MapPoint]
    let triangles: [UInt32]
    let route: [MapPoint]
    var valid: Bool {
        version == 1 && !vertices.isEmpty && vertices.count < 4096 && !triangles.isEmpty && triangles.count % 3 == 0 &&
        triangles.allSatisfy { $0 < vertices.count } && route.count >= 2 && route.count < 256 &&
        (vertices + route).allSatisfy { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite }
    }
}

// Rendering adapter only. Unity owns geometry and accepted climb height.
// This shares the pause window's spatial anchor, so there is no cross-engine anchor estimate.
struct MountainMinimapView: View {
    @State private var renderer = MountainMapRenderer()
    @State private var height: Float = 0
    @State private var goal: Float = 0
    @State private var active = false
    @State private var geometryReady = false
    @State private var lastGeometry = Data()
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()
    var body: some View {
        VStack(spacing: 4) {
            GeometryReader3D { proxy in
                RealityView { content in
                    content.add(renderer.root)
                } update: { content in
                    let bounds = content.convert(proxy.frame(in: .local), from: .local, to: .scene)
                    renderer.place(in: bounds)
                    renderer.showProgress(goal > 0 ? height / goal : 0)
                    renderer.root.isEnabled = geometryReady
                }
            }.frame(height: 164)
            Text(active && geometryReady ? "\(Int((height / goal * 100).rounded(.down)))%" : "—")
                .font(.system(size: 22, weight: .semibold)).monospacedDigit()
            Text(active && geometryReady ? String(format: "%.1f / %.1f m", height, goal) : "코스 준비 중")
                .font(.system(size: 13)).monospacedDigit().foregroundStyle(.secondary)
            Text("가상 등반 높이").font(.system(size: 11)).foregroundStyle(.secondary)
        }
        .padding(.vertical, 10).frame(width: 188)
        .background(.black.opacity(0.16), in: .rect(cornerRadius: 24))
        .glassBackgroundEffect(in: .rect(cornerRadius: 24))
        .allowsHitTesting(false)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("등반 진행")
        .accessibilityValue(active && geometryReady ? String(format: "%.1f미터, 목표 %.1f미터", height, goal) : "코스 준비 중")
        .onAppear { refresh() }
        .onReceive(clock) { _ in refresh() }
    }
    private func refresh() {
        let next = MountainMinimapTransport.snapshot()
        if next.geometry != lastGeometry {
            lastGeometry = next.geometry
            geometryReady = renderer.load(next.geometry)
        }
        height = next.height; goal = next.goal; active = next.active && next.goal > 0
    }
}

@MainActor private final class MountainMapRenderer {
    let root = Entity()
    private var route: [SIMD3<Float>] = []
    private var segments: [ModelEntity] = []
    private var marker = Entity()
    private var distance: Float = 0
    private let lime = UIColor(red: 0.78, green: 0.96, blue: 0.38, alpha: 1)
    func load(_ data: Data) -> Bool {
        root.children.removeAll(); route = []; segments = []; distance = 0
        guard let map = try? JSONDecoder().decode(MapGeometry.self, from: data), map.valid else { return false }
        // Duplicate face vertices for flat normals, preserving the Unity triangle winding.
        var faces = [MeshDescriptor](repeating: MeshDescriptor(), count: 4)
        let palette: [UIColor] = [UIColor(red: 0.27, green: 0.37, blue: 0.26, alpha: 1),
            UIColor(red: 0.42, green: 0.50, blue: 0.34, alpha: 1),
            UIColor(red: 0.57, green: 0.62, blue: 0.46, alpha: 1), .init(white: 0.91, alpha: 1)]
        do {
            for band in 0..<4 {
                var vertices: [SIMD3<Float>] = []
                for i in stride(from: 0, to: map.triangles.count, by: 3) {
                    let triangle = (0..<3).map { map.vertices[Int(map.triangles[i + $0])].vector }
                    let meanHeight = triangle.reduce(Float(0)) { $0 + $1.y } / 3
                    let color = meanHeight > 1.18 ? 3 : (i / 3) % 3
                    if color == band { vertices.append(contentsOf: triangle) }
                }
                if vertices.isEmpty { continue }
                faces[band].positions = MeshBuffers.Positions(vertices)
                faces[band].primitives = .triangles((0..<vertices.count).map { UInt32($0) })
                let mesh = try MeshResource.generate(from: [faces[band]])
                root.addChild(ModelEntity(mesh: mesh, materials: [UnlitMaterial(color: palette[band])]))
            }
        } catch { root.children.removeAll(); return false }
        route = map.route.map(\.vector)
        for i in 1..<route.count {
            let base = rod(color: .init(white: 0.65, alpha: 1), width: 0.018)
            pose(base, from: route[i-1], to: route[i]); root.addChild(base)
            let filled = rod(color: lime, width: 0.028)
            root.addChild(filled); segments.append(filled)
            distance += simd_distance(route[i-1], route[i])
        }
        marker = ModelEntity(mesh: .generateSphere(radius: 0.055), materials: [UnlitMaterial(color: lime)])
        root.addChild(marker)
        if let summit = route.last {
            let pole = rod(color: .white, width: 0.015)
            pose(pole, from: summit, to: summit + [0, 0.22, 0]); root.addChild(pole)
            let flag = ModelEntity(mesh: .generateBox(size: [0.14, 0.09, 0.012]), materials: [UnlitMaterial(color: lime)])
            flag.position = summit + [0.07, 0.18, 0]; root.addChild(flag)
        }
        showProgress(0)
        return true
    }
    func place(in bounds: BoundingBox) {
        let scale = 0.8 * min(bounds.extents.x / 2.1, bounds.extents.y / 2.05)
        root.scale = .init(repeating: scale)
        // RealityView already places its scene origin at its own center.
        // Applying the enclosing SwiftUI frame center again double-offsets the model.
        root.position = [0, -0.77 * scale, 0]
    }
    func showProgress(_ progress: Float) {
        guard route.count >= 2 else { return }
        var remaining = min(1, max(0, progress)) * distance
        var point = route[0]
        for i in 1..<route.count {
            let length = simd_distance(route[i-1], route[i])
            let portion = length > 0 ? min(1, max(0, remaining / length)) : 0
            let end = route[i-1] + (route[i] - route[i-1]) * portion
            segments[i-1].isEnabled = portion > 0.001
            if portion > 0 {
                pose(segments[i-1], from: route[i-1] + [0, 0, 0.006], to: end + [0, 0, 0.006])
                point = end
            }
            remaining -= length
        }
        marker.position = point + [0, 0, 0.025]
    }
    private func rod(color: UIColor, width: Float) -> ModelEntity {
        ModelEntity(mesh: .generateBox(size: [width, 1, width], cornerRadius: width / 2), materials: [UnlitMaterial(color: color)])
    }
    private func pose(_ entity: Entity, from a: SIMD3<Float>, to b: SIMD3<Float>) {
        let delta = b - a, length = simd_length(delta)
        entity.position = (a + b) / 2
        entity.scale = [1, max(0.0001, length), 1]
        if length > 0.0001 { entity.orientation = simd_quatf(from: [0, 1, 0], to: delta / length) }
    }
}
