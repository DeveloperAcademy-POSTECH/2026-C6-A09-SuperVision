import SwiftUI
import Combine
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

 }
 var body:some Scene {
  WindowGroup {DevelopmentGameMenuWindow().preferredColorScheme(.dark)}
   .windowStyle(.plain).windowResizability(.contentSize).defaultSize(width:940,height:680)
 }
}
