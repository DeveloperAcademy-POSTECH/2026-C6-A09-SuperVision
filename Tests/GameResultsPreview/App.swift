import SwiftUI
import Combine
import RealityKit
@MainActor final class AppAudio {
 static let shared=AppAudio()
 func playButton() {}
}
@MainActor enum ReachUnityTransport {static func configure(right:Bool,running:Bool) {}}
@MainActor final class DevelopmentSessionRecovery {
 static let shared=DevelopmentSessionRecovery()
 func beginTransition()->Bool {false}
 func endTransition() {}
 func gameEnded() {}
 func recoverToTitle() async {}
}
struct DevelopmentLaunchRecovery: ViewModifier {
 var windowID:String
 func body(content:Content)->some View {content}
}
@MainActor final class GameMovementCapture: ObservableObject {
 static let shared = GameMovementCapture()
 @Published var points: [GameResultPoint] = []
 var recordingHand: String? = nil
 func stop() {}
}
@main struct CurrentGameResultsReview:App {
 init() {
  // Optional repository measurement fixture for visual QA only; never bundled in the product.
  if !ProcessInfo.processInfo.arguments.contains("--empty"),
     let url = Bundle.main.url(forResource: "measurement", withExtension: "json"),
     let data = try? Data(contentsOf: url),
     let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
     let arms = json["arms"] as? [[String: Any]],
     let arm = arms.first, let workspace = arm["workspace"] as? [String: Any],
     let points = workspace["points"] as? [[String: Any]] {
      GameResultMovement.initial = points.compactMap { item in
          guard let p = item["position"] as? [String: Double], let x = p["x"], let y = p["y"], let z = p["z"] else { return nil }
          return GameResultPoint(x: x, y: y, z: z)
      }
  }
  if ProcessInfo.processInfo.arguments.contains("--gameplay-fixture") {
      // Explicit mock layer to inspect overlapping colors. Never used by the product capture.
      // Explicit 3D trajectory fixture for the chart, not patient measurements.
      GameResultMovement.initial = (0..<48).map { i in
          let t = Double(i)/48 * 2 * Double.pi
          return GameResultPoint(x: 0.42*cos(t), y: -0.25+0.32*sin(t), z: -0.5-0.20*sin(t+0.7))
      }
      GameMovementCapture.shared.points = (0..<72).map { i in
          let t = Double(i)/72 * 2 * Double.pi
          return GameResultPoint(x: 0.34*cos(t), y: -0.24+0.27*sin(t), z: -0.5-0.16*sin(t+0.7))
      }
  }
  if ProcessInfo.processInfo.arguments.contains("--gameplay-cloud") {
      // Dense XYZ fixture to inspect depth/occlusion, never real player observations.
      GameMovementCapture.shared.points = (0..<800).map { i in
          let t = Double(i), z = 1 - 2*(t+0.5)/800, angle = t*2.3999632297
          let radial = sqrt(max(0, 1-z*z)), fill = 0.25 + 0.75*Double((i*37)%101)/100
          return GameResultPoint(x: fill*0.3*radial*cos(angle),
                                 y: -0.25+fill*0.38*z,
                                 z: -0.5+fill*0.22*radial*sin(angle))
      }
  }
  let d=UserDefaults.standard
  if ProcessInfo.processInfo.arguments.contains("--game-only") {
      GameResultMovement.initial = []
      GameMovementCapture.shared.recordingHand = "left"
  }
  d.set(8,forKey:"DYNO.Development.phase")
  d.set(3,forKey:"DYNO.Development.reason")
  d.set(60.0,forKey:"DYNO.Development.remaining")
  d.set(12,forKey:"DYNO.Development.completed")
  d.set(12,forKey:"DYNO.Development.total")
  d.set(true,forKey:"DYNO.Development.simulatedEnd")
  d.set(!ProcessInfo.processInfo.arguments.contains("--game-only"),forKey:"DYNO.Development.measuredGame")
  if ProcessInfo.processInfo.arguments.contains("--check-spatial-scene") {
      do {
          let scene = GameMovementPlotScene()
          try scene.setPoints(initial: GameResultMovement.initial, gameplay: GameMovementCapture.shared.points)
          let bounds = BoundingBox(min: [-0.2,-0.15,0], max: [0.2,0.15,0])
          scene.fit(in: bounds, planeZ: 0, yaw: 0.35, pitch: 0.35)
          let before = scene.root.visualBounds(relativeTo: nil)
          let nodes = scene.root.children.first!.children.first!.children.map(\.id)
          try scene.setPoints(initial: GameResultMovement.initial, gameplay: GameMovementCapture.shared.points)
          precondition(nodes == scene.root.children.first!.children.first!.children.map(\.id),
                       "Rotation must reuse the existing merged meshes")
          scene.fit(in: bounds, planeZ: 0, yaw: 1.4, pitch: 0.7)
          let after = scene.root.visualBounds(relativeTo: nil)
          precondition(before.extents.z > 0.02 && after.extents.z > 0.02)
          precondition(after.min.z > 0, "Keep the chart in front of the result card")
          precondition(scene.root.scale.x == scene.root.scale.y && scene.root.scale.y == scene.root.scale.z)
          precondition(nodes == scene.root.children.first!.children.first!.children.map(\.id), "Rotation must reuse meshes")
          precondition(before != after, "Orbit must change actual 3D geometry")
          let folder = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0]
          try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
          try "PASS: RealityKit meshes, stereo Z bounds, uniform XYZ scale, orbit, cached geometry, front-of-card placement\n"
              .write(to: folder.appendingPathComponent("spatial-scene-checks.txt"), atomically: true, encoding: .utf8)
      } catch { fatalError("Spatial scene QA failed: \(error)") }
  }
 }
 var body:some SwiftUI.Scene {
  WindowGroup {DevelopmentGameMenuWindow().preferredColorScheme(.dark)}
   .windowStyle(.plain).windowResizability(.contentSize).defaultSize(width:940,height:680)
 }
}
