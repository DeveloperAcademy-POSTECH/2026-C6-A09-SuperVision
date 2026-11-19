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
                        Text(dynoText("점", "pts")).font(.title2.bold())
                    }.foregroundStyle(accent).monospacedDigit()
                    Divider().padding(.vertical, 4)
                    HStack { Text(dynoText("점수 상세", "Score Breakdown")).font(.headline); Spacer() }
                    scoreRow(dynoText("홀드 성공", "Holds Reached"), detail: dynoText("\(summary.validCompleted)개 × 10점", "\(summary.validCompleted) × 10 pts"), score: summary.holdScore)
                    scoreRow(dynoText("완등 보너스", "Completion Bonus"), detail: summary.didFinish ? dynoText("코스 완등", "Course completed") : dynoText("미완등", "Course unfinished"), score: summary.completionBonus)
                    scoreRow(dynoText("남은 시간", "Time Left"), detail: dynoText("\(summary.timeBonus)초 × 1점", "\(summary.timeBonus) sec × 1 pt"), score: summary.timeBonus)
                }.padding(24).frame(width: 330).frame(maxHeight: .infinity).background(.white.opacity(0.055), in: .rect(cornerRadius: 24))

                VStack(alignment: .leading, spacing: 14) {
                    Text(dynoText("나의 움직임 기록", "Your Movement")).font(.headline)
                    HStack(spacing: 18) {
                        if !initialPoints.isEmpty {
                            Label(dynoText("초기 측정", "Initial Measurement"), systemImage: "diamond").foregroundStyle(.purple)
                        }
                        Label(recordedHand == "left" ? dynoText("게임 중 왼손 위치", "Left Hand in Game") : recordedHand == "right" ? dynoText("게임 중 오른손 위치", "Right Hand in Game") : dynoText("게임 중 손 위치", "Hand in Game"),
                              systemImage: "circle.fill").foregroundStyle(.cyan)
                    }.font(.caption)
                    GameMovementPlot(initial: initialPoints, gameplay: gamePoints, angle: $angle, elevation: $elevation)
                        .frame(maxWidth: .infinity).frame(height: 310)
                    if gamePoints.isEmpty {
                        Text(dynoText("게임 중 움직임 기록이 없습니다", "No in-game movement recorded")).font(.callout).foregroundStyle(.secondary)
                    }
                    HStack {
                        Image(systemName: "rotate.3d")
                        Slider(value: $angle, in: -Double.pi...Double.pi)
                            .accessibilityLabel(dynoText("움직임 범위 보는 방향", "Movement View"))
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
        HStack { VStack(alignment: .leading, spacing: 5) { Text(title); Text(detail).font(.caption).foregroundStyle(.secondary) }; Spacer(); Text(dynoText("\(score)점", "\(score) pts")).font(.title3.bold()).monospacedDigit() }
    }

}

/// An interactive 3D scatter chart projected into the result window.
/// Grid and box are coordinate guides, never inferred measured boundaries.
struct GameMovementPlot: View {
    let initial: [GameResultPoint]
    let gameplay: [GameResultPoint]
    @Binding var angle: Double
    @Binding var elevation: Double
    @State private var dragOrigin: (Double, Double)?
    var body: some View {
        Canvas { context, size in
            let geometry = GameMovementPlotGeometry(points: initial + gameplay)
            let lo = geometry.lower, hi = geometry.upper
            let corners = [lo.x,hi.x].flatMap { x in
                [lo.y,hi.y].flatMap { y in [lo.z,hi.z].map { z in GameResultPoint(x:x,y:y,z:z) } }
            }
            let bounds = corners.map { geometry.project($0,yaw:angle,pitch:elevation) }
            let extentX = max(0.01,bounds.map { abs($0.x) }.max() ?? 1)
            let extentY = max(0.01,bounds.map { abs($0.y) }.max() ?? 1)
            let scale = min((size.width-60)/(2*extentX), (size.height-52)/(2*extentY))
            func projected(_ p: GameResultPoint) -> CGPoint {
                let q = geometry.project(p, yaw: angle, pitch: elevation)
                return CGPoint(x: size.width/2 + q.x*scale, y: size.height/2 - q.y*scale)
            }
            func line(_ a: GameResultPoint, _ b: GameResultPoint, opacity: Double = 0.25) {
                var path = Path(); path.move(to: projected(a)); path.addLine(to: projected(b))
                context.stroke(path, with: .color(.white.opacity(opacity)), lineWidth: 1)
            }
            // Floor and rear plane give depth cues without filling the observed space.
            for i in 0...4 {
                let t = Double(i)/4, x = lo.x+(hi.x-lo.x)*t, z = lo.z+(hi.z-lo.z)*t
                line(.init(x: x,y: lo.y,z: lo.z), .init(x: x,y: lo.y,z: hi.z))
                line(.init(x: lo.x,y: lo.y,z: z), .init(x: hi.x,y: lo.y,z: z))
            }
            for x in [lo.x,hi.x] {
                line(.init(x:x,y:lo.y,z:hi.z), .init(x:x,y:hi.y,z:hi.z))
            }
            line(.init(x:lo.x,y:hi.y,z:hi.z), .init(x:hi.x,y:hi.y,z:hi.z))
            line(.init(x:lo.x,y:lo.y,z:hi.z), .init(x:hi.x,y:lo.y,z:hi.z))
            var dots: [(GameMovementPlotGeometry.Mark, Color, Bool)] = []
            dots += GameMovementPlotGeometry.marks(initial).map { ($0, Color.purple, true) }
            dots += GameMovementPlotGeometry.marks(gameplay).map { ($0, Color.cyan, false) }
            dots.sort { geometry.project($0.0.position,yaw:angle,pitch:elevation).depth > geometry.project($1.0.position,yaw:angle,pitch:elevation).depth }
            for (mark,color,isInitial) in dots {
                let q = projected(mark.position)
                if isInitial {
                    // Hollow diamonds remain distinguishable from gameplay circles without color.
                    let radius = 4.5
                    var diamond = Path()
                    diamond.move(to:CGPoint(x:q.x,y:q.y-radius))
                    diamond.addLine(to:CGPoint(x:q.x+radius,y:q.y))
                    diamond.addLine(to:CGPoint(x:q.x,y:q.y+radius))
                    diamond.addLine(to:CGPoint(x:q.x-radius,y:q.y))
                    diamond.closeSubpath()
                    context.stroke(diamond,with:.color(color.opacity(0.95)),lineWidth:1.5)
                } else {
                    let radius = min(5, 2.8 + log2(Double(mark.count))*0.45)
                    let rect = CGRect(x:q.x-radius,y:q.y-radius,width:radius*2,height:radius*2)
                    context.fill(Path(ellipseIn:rect),with:.color(color.opacity(0.95)))
                    context.stroke(Path(ellipseIn:rect),with:.color(.white.opacity(0.3)),lineWidth:0.5)
                }
            }
            func label(_ text: String, at point: GameResultPoint, offset: CGSize) {
                let p = projected(point)
                context.draw(Text(text).font(.system(size:13,weight:.medium)).foregroundStyle(.white.opacity(0.8)),
                             at:CGPoint(x:p.x+offset.width,y:p.y+offset.height))
            }
            label(dynoText("위쪽", "Top"), at:.init(x:lo.x,y:hi.y,z:hi.z), offset:.init(width:0,height:-14))
            label(dynoText("앞쪽", "Front"), at:.init(x:lo.x,y:lo.y,z:lo.z), offset:.init(width:0,height:16))
            label(dynoText("좌우", "Side"), at:.init(x:hi.x,y:lo.y,z:hi.z), offset:.init(width:20,height:0))
        }
        .contentShape(Rectangle())
        .gesture(DragGesture().onChanged { value in
            if dragOrigin == nil { dragOrigin = (angle, elevation) }
            guard let origin = dragOrigin else { return }
            angle = origin.0 + value.translation.width * 0.008
            elevation = min(1.1,max(-0.1,origin.1 + value.translation.height * 0.006))
        }.onEnded { _ in dragOrigin = nil })
        .overlay {
            if !initial.contains(where: \.isFinite) && !gameplay.contains(where: \.isFinite) {
                ContentUnavailableView(dynoText("움직임 기록 없음", "No movement recorded"), systemImage: "figure.climbing", description: Text(dynoText("이번 게임에서 유효한 손 위치를 기록하지 못했어요", "No valid hand positions were recorded this game.")))
            }
        }
        .accessibilityLabel(dynoText("3차원 움직임 범위. 빈 마름모는 초기 측정, 채운 원은 게임 중 손 위치. 초기 측정 \(initial.filter(\.isFinite).count)개, 게임 중 손 위치 \(gameplay.filter(\.isFinite).count)개 관측점", "3D movement range. Diamonds show the initial measurement with \(initial.filter(\.isFinite).count) points. Circles show \(gameplay.filter(\.isFinite).count) in-game points."))
        .accessibilityHint(dynoText("드래그하여 회전하거나 아래 슬라이더로 보는 방향을 조절하세요", "Drag to rotate or use the sliders below."))
    }
}
