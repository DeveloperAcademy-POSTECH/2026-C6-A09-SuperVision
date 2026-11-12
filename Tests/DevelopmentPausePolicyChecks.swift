import Foundation
@main struct PauseChecks {
 static func main() {
  for phase in [1,2,3,5,9,10] {
   precondition(DevelopmentPausePolicy.canPause(phase))
   precondition(DevelopmentPausePolicy.isVisible(phase))
   precondition(DevelopmentPausePolicy.canInteract(phase))
  }
  for phase in [6,8] {
   precondition(!DevelopmentPausePolicy.canPause(phase))
   precondition(DevelopmentPausePolicy.isVisible(phase))
   precondition(DevelopmentPausePolicy.canInteract(phase))
  }
  for phase in [0,4,7,99] { precondition(!DevelopmentPausePolicy.canInteract(phase)) }
  precondition(!DevelopmentPausePolicy.isVisible(0))
  print("PAUSE_POLICY_PASS preparation/countdown/intro/playing interactive; pause/results reopen; exit disabled")
 }
}
