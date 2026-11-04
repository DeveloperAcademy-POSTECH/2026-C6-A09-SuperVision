//
//  MinimapHoverVolume.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/4/26.
//
import SwiftUI
import RealityKit
import Spatial
import QuartzCore
import UnityFramework

/// Experimental host. Enable with -DYNO.Minimap.nativeHover YES for verification.
/// The Unity model and its fallback percentage remain visible until spatial/hover QA passes.
struct MinimapHoverVolume: View {
    private struct Packet: Decodable {
        var visible: Bool
        var progress: Double
        var width: Float
        var height: Float
        var matrix: [Float]?
        var pose: simd_float4x4? {
            guard visible, progress.isFinite, width.isFinite, height.isFinite,
                  width > 0.01, width < 2, height > 0.01, height < 2,
                  let m = matrix, m.count == 16, m.allSatisfy(\.isFinite) else { return nil }
            return simd_float4x4(columns: ([m[0],m[1],m[2],m[3]], [m[4],m[5],m[6],m[7]],
                                          [m[8],m[9],m[10],m[11]], [m[12],m[13],m[14],m[15]]))
        }
    }
    @State private var packet: Packet?
    @State private var root = Entity()
    @State private var tick = 0
    @PhysicalMetric(from: .meters) private var pointsPerMeter = 1.0
    private var mapSize: CGSize {
        guard let packet, packet.pose != nil else { return CGSize(width: 240, height: 280) }
        return CGSize(width: 240, height: 240 * Double(packet.height / packet.width))
    }
    var body: some View {
        GeometryReader3D { geometry in
            RealityView { content, attachments in
                content.add(root)
                if let card = attachments.entity(for: "progress") { root.addChild(card) }
                root.isEnabled = false
            } update: { content, attachments in
                let _ = tick
                guard let packet, let pose = packet.pose,
                      let card = attachments.entity(for: "progress") else { root.isEnabled = false; return }
                // SwiftUI immersive coordinates use points and downward Y; native pose uses meters/upward Y.
                let pointSpace = AffineTransform3D(scale: Size3D(width: pointsPerMeter, height: -pointsPerMeter, depth: pointsPerMeter))
                let sceneFromWorld = Transform(content.transform(from: .immersiveSpace, to: .scene) * pointSpace).matrix
                root.transform = Transform(matrix: sceneFromWorld * pose)
                let width = card.visualBounds(relativeTo: card).extents.x
                guard width > 0, width.isFinite else { root.isEnabled = false; return }
                let scale = packet.width * Float((mapSize.width + 144) / mapSize.width) / width
                card.scale = SIMD3(repeating: scale)
                card.position = [packet.width * 72 / 240, 0, 0]
                // Extra clipping margins do not accept input. Hide rather than showing a detached/clipped label.
                let volume = content.convert(geometry.frame(in: .local), from: .local, to: .scene)
                let bounds = root.visualBounds(relativeTo: nil)
                let fits = bounds.min.x >= volume.min.x && bounds.max.x <= volume.max.x
                    && bounds.min.y >= volume.min.y && bounds.max.y <= volume.max.y
                    && bounds.min.z >= volume.min.z && bounds.max.z <= volume.max.z
                root.isEnabled = fits
                if tick % 20 == 0 {
                    print("[MinimapHover] fits=\(fits) native=\(pose.columns.3) volume=\(volume) content=\(bounds)")
                }
            } attachments: {
                Attachment(id: "progress") {
                    MinimapProgressCallout(progress: packet?.progress ?? 0, mapSize: mapSize,
                        verificationSurface: UserDefaults.standard.bool(forKey: "DYNO.Minimap.showHoverBounds"))
                }
            }
        }
        .volumeBaseplateVisibility(.hidden)
        .persistentSystemOverlays(.hidden)
        .task {
            while !Task.isCancelled {
                let (data, received) = MinimapHoverTransport.read()
                packet = CACurrentMediaTime() - received < 0.5 ? try? JSONDecoder().decode(Packet.self, from: data) : nil
                tick += 1
                try? await Task.sleep(for: .milliseconds(50))
            }
        }
        .onDisappear { root.isEnabled = false }
    }
}
