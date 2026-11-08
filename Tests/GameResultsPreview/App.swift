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
  let d=UserDefaults.standard
  d.set(8,forKey:"DYNO.Development.phase")
  d.set(3,forKey:"DYNO.Development.reason")
  d.set(60.0,forKey:"DYNO.Development.remaining")
  d.set(12,forKey:"DYNO.Development.completed")
  d.set(12,forKey:"DYNO.Development.total")
  d.set(true,forKey:"DYNO.Development.simulatedEnd")
  d.set(true,forKey:"DYNO.Development.measuredGame")
 }
 var body:some Scene {
  WindowGroup {DevelopmentGameMenuWindow().preferredColorScheme(.dark)}
   .windowStyle(.plain).windowResizability(.contentSize).defaultSize(width:940,height:680)
 }
}
