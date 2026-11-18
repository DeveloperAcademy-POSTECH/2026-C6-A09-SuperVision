import SwiftUI

/// Retains the selected measurement only; never substitutes it for gameplay movement.
/// Gameplay points come from GameMovementCapture’s unamplified, session-only observations.
@MainActor enum GameResultMovement {
    static var initial: [GameResultPoint] = []
}

struct GameResultsView<Actions: View>: View {
    let summary: GameResultSummary
    let sourceDescription: String
    let initialPoints: [GameResultPoint]
    let gamePoints: [GameResultPoint]
    var recordedHand: String? = nil
    @ViewBuilder let actions: () -> Actions
    @State private var angle = 0.35
    @State private var elevation = 0.35
    private let accent = Color(red: 0.73, green: 0.91, blue: 0.18)

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            HStack(spacing: 12) {
                Image(systemName: "mountain.2.fill").font(.title2)
                Text("DYNO").font(.title2.bold())
                Spacer()
            }
            HStack(alignment: .top, spacing: 18) {
                VStack(spacing: 16) {
                    HStack(alignment: .firstTextBaseline, spacing: 4) {
                        Text("\(summary.score)").font(.system(size: 76, weight: .bold, design: .rounded))
                        Text("점").font(.title2.bold())
                    }.foregroundStyle(accent).monospacedDigit()
                    Divider().padding(.vertical, 4)
                    HStack { Text("점수 상세").font(.headline); Spacer() }
                    scoreRow("홀드 성공", detail: "\(summary.validCompleted)개 × 10점", score: summary.holdScore)
                    scoreRow("완등 보너스", detail: summary.didFinish ? "코스 완등" : "미완등", score: summary.completionBonus)
                    scoreRow("남은 시간", detail: "\(summary.timeBonus)초 × 1점", score: summary.timeBonus)
                }.padding(24).frame(width: 330).frame(maxHeight: .infinity).background(.white.opacity(0.055), in: .rect(cornerRadius: 24))

                VStack(alignment: .leading, spacing: 14) {
                    Text("나의 움직임 기록").font(.headline)
                    HStack(spacing: 18) {
                        if !initialPoints.isEmpty {
                            Label("초기 측정", systemImage: "diamond").foregroundStyle(.purple)
                        }
                        Label(recordedHand == "left" ? "게임 중 왼손 위치" : recordedHand == "right" ? "게임 중 오른손 위치" : "게임 중 손 위치",
                              systemImage: "circle.fill").foregroundStyle(.cyan)
                    }.font(.caption)
                    GameMovementPlot(initial: initialPoints, gameplay: gamePoints, angle: $angle, elevation: $elevation)
                        .frame(maxWidth: .infinity).frame(height: 310)
                    if gamePoints.isEmpty {
                        Text("게임 중 움직임 기록이 없습니다").font(.callout).foregroundStyle(.secondary)
                    }
                    HStack {
                        Image(systemName: "rotate.3d")
                        Slider(value: $angle, in: -Double.pi...Double.pi)
                            .accessibilityLabel("움직임 범위 보는 방향")
                    }.tint(accent)

                }.padding(22).frame(maxWidth: .infinity, maxHeight: .infinity).background(.white.opacity(0.055), in: .rect(cornerRadius: 24))
            }
            if !sourceDescription.isEmpty {
                Text(sourceDescription).font(.caption).foregroundStyle(.secondary)
            }
            HStack(spacing: 16) { actions() }
        }
        .padding(28).frame(width: 940, height: 680)
        .glassBackgroundEffect()
    }

    private func scoreRow(_ title: String, detail: String, score: Int) -> some View {
        HStack { VStack(alignment: .leading, spacing: 5) { Text(title); Text(detail).font(.caption).foregroundStyle(.secondary) }; Spacer(); Text("\(score)점").font(.title3.bold()).monospacedDigit() }
    }

}
