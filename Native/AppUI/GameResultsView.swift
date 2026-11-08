import SwiftUI

/// Retains the selected measurement only; never substitutes it for gameplay movement.
/// Runtime gameplay traces are intentionally empty until an unamplified recording is supplied.
@MainActor enum GameResultMovement {
    static var initial: [GameResultPoint] = []
}

struct GameResultsView<Actions: View>: View {
    let summary: GameResultSummary
    let sourceDescription: String
    let initialPoints: [GameResultPoint]
    let gamePoints: [GameResultPoint]
    @ViewBuilder let actions: () -> Actions
    @State private var angle = -0.35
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
                    Text("오늘 사용한 움직임 범위").font(.headline)
                    HStack(spacing: 18) {
                        Label("초기 측정", systemImage: "circle.dotted").foregroundStyle(.white.opacity(0.75))
                        Label("게임 중 손 위치", systemImage: "circle.fill").foregroundStyle(.cyan)
                    }.font(.caption)
                    GameMovementPlot(initial: initialPoints, gameplay: gamePoints, angle: angle)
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
            Text(sourceDescription).font(.caption).foregroundStyle(.secondary)
            HStack(spacing: 16) { actions() }
        }
        .padding(28).frame(width: 940, height: 680)
        .glassBackgroundEffect(in: .rect(cornerRadius: 32))
    }

    private func scoreRow(_ title: String, detail: String, score: Int) -> some View {
        HStack { VStack(alignment: .leading, spacing: 5) { Text(title); Text(detail).font(.caption).foregroundStyle(.secondary) }; Spacer(); Text("\(score)점").font(.title3.bold()).monospacedDigit() }
    }

}

/// Orthographic view of observed coordinates (metres, +y up, -z forward).
/// Both layers share a scale. Independent points only: no hull or fabricated connections.
struct GameMovementPlot: View {
    let initial: [GameResultPoint]
    let gameplay: [GameResultPoint]
    let angle: Double
    var body: some View {
        Canvas { context, size in
            let baseline = initial.filter(\.isFinite), observed = gameplay.filter(\.isFinite)
            let all = baseline + observed
            guard !all.isEmpty else { return }
            let minX = all.map(\.x).min()!, maxX = all.map(\.x).max()!
            let minY = all.map(\.y).min()!, maxY = all.map(\.y).max()!
            let minZ = all.map(\.z).min()!, maxZ = all.map(\.z).max()!
            let cx = (minX + maxX) / 2, cy = (minY + maxY) / 2, cz = (minZ + maxZ) / 2
            // Radius remains constant while rotating so apparent range does not rescale.
            let radius = max(0.15, all.map { sqrt(pow($0.x-cx, 2) + pow($0.y-cy, 2) + pow($0.z-cz, 2)) }.max()!)
            let scale = min(size.width, size.height) * 0.43 / radius
            func project(_ p: GameResultPoint) -> CGPoint {
                let x = p.x-cx, y = p.y-cy, z = p.z-cz
                return CGPoint(x: size.width/2 + (x*cos(angle) + z*sin(angle))*scale,
                               y: size.height/2 - (y*0.94 - (-x*sin(angle)+z*cos(angle))*0.34)*scale)
            }
            for (points, color, diameter) in [(baseline, Color.white.opacity(0.55), 3.0), (observed, Color.cyan.opacity(0.8), 5.0)] {
                for p in points {
                    let q = project(p)
                    context.fill(Path(ellipseIn: CGRect(x: q.x-diameter/2, y: q.y-diameter/2, width: diameter, height: diameter)), with: .color(color))
                }
            }
        }
        .overlay {
            if !initial.contains(where: \.isFinite) && !gameplay.contains(where: \.isFinite) {
                ContentUnavailableView("움직임 기록 없음", systemImage: "figure.climbing", description: Text("측정 기록이 연결되면 이곳에서 확인할 수 있어요"))
            }
        }
        .accessibilityLabel("초기 측정 \(initial.filter(\.isFinite).count)개, 게임 중 손 위치 \(gameplay.filter(\.isFinite).count)개 관측점")
    }
}
