import SwiftUI
import RealityKit
import Spatial
import UIKit

/// A native presentation of DioramaMinimap.prefab, exported by Unity at build time.
/// Keeping the model inside the title's layout makes it move with the buttons.
@MainActor
struct TitleDioramaView: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var scene = TitleDioramaScene()
    @State private var layoutRevision = 0

    var body: some View {
        GeometryReader3D { geometry in
            RealityView { content in
                do {
                    try scene.load()
                    content.add(scene.root)
                    scene.fit(
                        in: content.convert(geometry.frame(in: .global), from: .global, to: .scene),
                        planeZ: content.convert(Point3D.zero, from: .local, to: .scene).z
                    )
                    scene.reduceMotion = reduceMotion
                    scene.updates = content.subscribe(to: SceneEvents.Update.self) { [weak scene = scene] event in
                        scene?.animate(deltaTime: event.deltaTime)
                    }
                } catch {
                    // A decorative asset must never prevent access to the menu.
                    NSLog("[TitleDiorama] Failed to load exported prefab: %@", String(describing: error))
                }
            } update: { content in
                scene.reduceMotion = reduceMotion
                // Read the revision here so layout changes cause RealityView to
                // recompute its placement after SwiftUI has completed a layout pass.
                let _ = layoutRevision
                scene.fit(
                    in: content.convert(geometry.frame(in: .global), from: .global, to: .scene),
                    planeZ: content.convert(Point3D.zero, from: .local, to: .scene).z
                )
            }
            .task(id: geometry.frame(in: .global)) {
                await Task.yield()
                guard !Task.isCancelled else { return }
                layoutRevision += 1
            }
        }
        // Share the flat menu's layout plane; the model extends on both sides.
        .frame(depth: 0, alignment: .center)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
        .onDisappear { scene.updates?.cancel() }
    }
}

@MainActor
private final class TitleDioramaScene {
    let root = Entity()
    private let motion = Entity()
    private let model = Entity()
    private var modelSize = SIMD3<Float>.zero
    private var elapsed: TimeInterval = 0
    private var bobAmplitude: Float = 0
    var reduceMotion = false
    var updates: EventSubscription?

    func load() throws {
        guard model.children.isEmpty else { return }
        guard let url = Bundle.main.url(forResource: "TitleDiorama", withExtension: "json") else {
            throw AssetError.missingResource
        }
        let document = try JSONDecoder().decode(Document.self, from: Data(contentsOf: url))
        guard document.version == 1, !document.meshes.isEmpty else { throw AssetError.invalidGeometry }

        // Build the entire model before publishing it; a malformed resource must
        // not leave a partial scene that later appears to have loaded successfully.
        let parts = try document.meshes.map { try $0.makeEntity() }
        parts.forEach { model.addChild($0) }
        model.orientation = simd_quatf(angle: .pi / 15, axis: [1, 0, 0])
            * simd_quatf(angle: .pi, axis: [0, 1, 0])
        motion.addChild(model)
        root.addChild(motion)

        // Fit the visible, rotated geometry rather than the prefab's authoring pivot.
        let bounds = model.visualBounds(relativeTo: motion)
        model.position -= bounds.center
        modelSize = bounds.extents
    }

    func fit(in frame: BoundingBox, planeZ: Float) {
        guard modelSize.x.isFinite, modelSize.y.isFinite,
              frame.center.x.isFinite, frame.center.y.isFinite, planeZ.isFinite,
              frame.extents.x.isFinite, frame.extents.y.isFinite,
              modelSize.x > 0, modelSize.y > 0,
              frame.extents.x > 0, frame.extents.y > 0 else {
            return
        }
        let scale = min(frame.extents.x / modelSize.x, frame.extents.y / modelSize.y) * 0.90
        root.scale = SIMD3(repeating: scale)
        // RealityView's scene origin is already centered on its own layout slot.
        // Applying the converted window-relative center again shifts the model
        // outside its slot, especially when a permission notice sits below it.
        root.position = SIMD3(0, 0, planeZ)
        // Approximately 5 points in the 300-point slot, with room on every side.
        bobAmplitude = frame.extents.y * (5 / 300) / scale
        animate(deltaTime: 0)
    }

    func animate(deltaTime: TimeInterval) {
        elapsed += min(max(deltaTime, 0), 0.1)
        let phase = Float(elapsed * 2 * .pi / 5)
        motion.position.y = reduceMotion ? 0 : sin(phase) * bobAmplitude
        motion.orientation = simd_quatf(
            angle: reduceMotion ? 0 : sin(phase * 0.7) * (.pi / 225),
            axis: [0, 1, 0]
        )
    }

    private enum AssetError: Error {
        case missingResource
        case invalidGeometry
    }

    private struct Document: Decodable {
        let version: Int
        let meshes: [MeshRecord]
    }

    private struct MeshRecord: Decodable {
        let name: String
        let positions: [Float]
        let normals: [Float]
        let indices: [UInt32]
        let color: [Float]

        @MainActor
        func makeEntity() throws -> ModelEntity {
            guard !positions.isEmpty, positions.count.isMultiple(of: 3),
                  normals.count == positions.count, !indices.isEmpty, indices.count.isMultiple(of: 3),
                  indices.allSatisfy({ $0 < positions.count / 3 }), color.count == 4,
                  positions.allSatisfy(\.isFinite), normals.allSatisfy(\.isFinite),
                  color.allSatisfy(\.isFinite) else { throw AssetError.invalidGeometry }

            var descriptor = MeshDescriptor(name: name)
            descriptor.positions = .init(vectors(positions))
            descriptor.normals = .init(vectors(normals))
            descriptor.primitives = .triangles(indices)
            let mesh = try MeshResource.generate(from: [descriptor])
            let tint = UIColor(red: CGFloat(color[0]), green: CGFloat(color[1]),
                               blue: CGFloat(color[2]), alpha: CGFloat(color[3]))
            let material = SimpleMaterial(color: tint, roughness: 0.8, isMetallic: false)
            let entity = ModelEntity(mesh: mesh, materials: [material])
            entity.name = name
            return entity
        }

        private func vectors(_ values: [Float]) -> [SIMD3<Float>] {
            stride(from: 0, to: values.count, by: 3).map {
                SIMD3(values[$0], values[$0 + 1], values[$0 + 2])
            }
        }
    }
}
