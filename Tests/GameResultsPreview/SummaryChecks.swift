import Foundation

@main struct SummaryChecks {
    static func main() {
        let win = GameResultSummary(completed: 12, total: 12, remainingSeconds: 60, didFinish: true)
        precondition(win.holdScore == 120 && win.completionBonus == 50 && win.timeBonus == 60 && win.score == 230)
        let partial = GameResultSummary(completed: 5, total: 12, remainingSeconds: 0, didFinish: false)
        precondition(partial.score == 50 && partial.completionBonus == 0)
        precondition(GameResultSummary(completed: -2, total: 12, remainingSeconds: -1, didFinish: false).score == 0)
        precondition(GameResultSummary(completed: 99, total: 12, remainingSeconds: 0, didFinish: false).score == 120)
        precondition(GameResultSummary(completed: 1, total: -1, remainingSeconds: 0, didFinish: false).score == 0)
        precondition(GameResultSummary(completed: 2, total: 12, remainingSeconds: 59.99, didFinish: false).score == 79)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: .nan, didFinish: false).timeBonus == 0)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: .infinity, didFinish: false).timeBonus == 0)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: 999, didFinish: false).timeBonus == 180)
        let island = GameResultSummary(completed: 12, total: 12, remainingSeconds: 240.9,
                                       didFinish: true, durationSeconds: 300)
        precondition(island.timeBonus == 240 && island.score == 410)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: 999,
                                      didFinish: false, durationSeconds: 300).timeBonus == 300)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: 240,
                                      didFinish: false, durationSeconds: 180).timeBonus == 180)
        precondition(GameResultSummary(completed: 0, total: 0, remainingSeconds: 20,
                                      didFinish: false, durationSeconds: .nan).timeBonus == 0)
        precondition(!GameResultPoint(x: .nan, y: 0, z: 0).isFinite)
        precondition(!GameResultPoint(x: 0, y: .infinity, z: 0).isFinite)
        precondition(GameResultPoint(x: -0.2, y: 0.3, z: -0.5).isFinite)
        print("PASS: score, completion bonus, partial/invalid input, remaining seconds, finite coordinates")
    }
}
