import Foundation

/// Presentation-only summary. Scoring v2: each used hold 10, successful completion 50,
/// plus one point per full remaining second up to the course time limit. No comparison across sessions.
struct GameResultSummary: Equatable {
    let completed: Int
    let total: Int
    let remainingSeconds: Double
    let didFinish: Bool
    var durationSeconds: Double = 180
    var validCompleted: Int { min(max(0, completed), max(0, total)) }
    var holdScore: Int { validCompleted * 10 }
    var completionBonus: Int { didFinish ? 50 : 0 }
    var timeBonus: Int {
        guard remainingSeconds.isFinite, durationSeconds.isFinite, durationSeconds > 0 else { return 0 }
        return Int(min(durationSeconds, max(0, remainingSeconds)).rounded(.down))
    }
    var score: Int { holdScore + completionBonus + timeBonus }
}

struct GameResultPoint: Equatable {
    let x: Double
    let y: Double
    let z: Double
    var isFinite: Bool { x.isFinite && y.isFinite && z.isFinite }
}

