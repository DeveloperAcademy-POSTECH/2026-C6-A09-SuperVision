import Foundation
@main struct PauseChecks {
 static func main() {
  for phase in [1,2,3,5,9,10] {
   precondition(DevelopmentPausePolicy.canPause(phase))
   precondition(DevelopmentPausePolicy.isVisible(phase, environmentReady: true))
   precondition(DevelopmentPausePolicy.canInteract(phase))
  }
  for phase in [6,8] {
   precondition(!DevelopmentPausePolicy.canPause(phase))
   precondition(DevelopmentPausePolicy.isVisible(phase, environmentReady: true))
   precondition(DevelopmentPausePolicy.canInteract(phase))
  }
  for phase in [0,4,7,99] { precondition(!DevelopmentPausePolicy.canInteract(phase)) }
  precondition(!DevelopmentPausePolicy.isVisible(0, environmentReady: true))
  for phase in [0,1,2,3,4,5,6,7,8,9,10,99] {
   precondition(!DevelopmentPausePolicy.isVisible(phase, environmentReady: false), "No HUD before the forest is presented")
  }
  precondition(!DevelopmentPausePolicy.isVisible(4, environmentReady: true))
  precondition(!DevelopmentPausePolicy.isVisible(99, environmentReady: true))
  let d = UserDefaults(suiteName: "DYNO.PauseReadiness.\(UUID())")!
  precondition(!d.bool(forKey: DevelopmentPausePolicy.environmentReadyKey), "Missing readiness fails closed")
  print("PAUSE_POLICY_PASS forest readiness gates every HUD phase; preparation/countdown/intro/playing interactive; pause/results preserved")
 }
}
