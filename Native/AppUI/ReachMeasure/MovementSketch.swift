import SwiftUI
import simd

/// Static keyframes: see the outward and return actions together, without pacing the patient.
struct MovementSketch: View {
    let route: ReachRoute
    let hand: AffectedHand
    var animated = true
    var compact = false
    private var turnLabel: String { route == .sagittalArc ? dynoText("앞쪽 아래로", "Down and forward") : dynoText("반대쪽으로", "Across your body") }
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(dynoText("움직일 순서 · 내 속도로", "Movement guide · At your own pace")).font(.headline)
            HStack(spacing: 10) {
                pose(dynoText("시작", "Start"), progress: 0, returning: false, showPath: false)
                Image(systemName: "arrow.right").foregroundStyle(ReachTheme.accent)
                pose(turnLabel, progress: 1, returning: false, showPath: true)
                Image(systemName: "arrow.right").foregroundStyle(ReachTheme.accent)
                pose(dynoText("처음 위치로", "Return to Start"), progress: 0, returning: true, showPath: true)
            }
            Text(dynoText("그림은 순서예요. 편안하게 가능한 만큼 크게 움직이세요.", "Follow the steps and move as far as feels comfortable."))
                .font(.caption).foregroundStyle(ReachTheme.muted)
        }.padding(compact ? 12 : 18).background(ReachTheme.room,in: .rect(cornerRadius: 18))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(dynoText("\(hand.title). \(route.instruction) 같은 길로 처음 위치까지 돌아옵니다. 가능한 크기로 움직이세요.", "\(hand.title). \(route.instruction) Return along the same path. Move within a comfortable range."))
    }
    private func pose(_ label: String, progress: Float, returning: Bool, showPath: Bool) -> some View {
        VStack(spacing: 8) {
            Text(label).font(.callout.bold())
            Canvas { context,size in
                let center = CGPoint(x: size.width*0.5,y: size.height*(compact ? 0.42 : 0.56))
                let scale = min(size.width*0.38,size.height*0.38)
                // All three actions use the same rear-oblique seated-person view.
                func project(_ p: SIMD3<Float>) -> CGPoint {
                    CGPoint(x: center.x+CGFloat(p.x*0.85-p.z*0.35)*scale,
                            y: center.y-CGFloat(p.y*0.85-p.z*0.25)*scale)
                }
                let shoulder = CGPoint(x: center.x+CGFloat(hand.sign)*9,y: center.y)
                context.fill(Path(ellipseIn: CGRect(x: center.x-9,y: center.y-36,width: 18,height: 20)),with: .color(ReachTheme.muted))
                var body = Path()
                body.move(to: CGPoint(x: center.x,y: center.y-11)); body.addLine(to: CGPoint(x: center.x,y: center.y+32))
                body.addLine(to: CGPoint(x: center.x+17,y: center.y+32)); body.addLine(to: CGPoint(x: center.x+17,y: center.y+56))
                context.stroke(body,with: .color(ReachTheme.muted),style: StrokeStyle(lineWidth: 8,lineCap: .round,lineJoin: .round))
                var chair = Path()
                chair.move(to: CGPoint(x: center.x-14,y: center.y+8)); chair.addLine(to: CGPoint(x: center.x-14,y: center.y+37))
                chair.addLine(to: CGPoint(x: center.x+19,y: center.y+37))
                context.stroke(chair,with: .color(ReachTheme.muted.opacity(0.35)),lineWidth: 3)
                if showPath {
                    var arc = Path()
                    for i in 0...50 {
                        let t = Float(i)/50
                        let p = project(route.illustrationPoint(returning ? 1-t : t,hand: hand))
                        if i == 0 { arc.move(to: p) } else { arc.addLine(to: p) }
                    }
                    context.stroke(arc,with: .color(ReachTheme.accent.opacity(0.55)),style: StrokeStyle(lineWidth: 2,dash: [4,4]))
                    let t: Float = 0.5, epsilon: Float = 0.03
                    let a = project(route.illustrationPoint(t+(returning ? epsilon : -epsilon),hand: hand))
                    let b = project(route.illustrationPoint(t+(returning ? -epsilon : epsilon),hand: hand))
                    let angle = atan2(b.y-a.y,b.x-a.x)
                    var arrow = Path(); arrow.move(to: CGPoint(x: b.x-9*cos(angle-0.55),y: b.y-9*sin(angle-0.55)))
                    arrow.addLine(to: b); arrow.addLine(to: CGPoint(x: b.x-9*cos(angle+0.55),y: b.y-9*sin(angle+0.55)))
                    context.stroke(arrow,with: .color(ReachTheme.accent),style: StrokeStyle(lineWidth: 3,lineCap: .round))
                }
                let palm = project(route.illustrationPoint(progress,hand: hand))
                var arm = Path(); arm.move(to: shoulder); arm.addLine(to: palm)
                context.stroke(arm,with: .color(ReachTheme.accent),style: StrokeStyle(lineWidth: 7,lineCap: .round))
                context.fill(Path(ellipseIn: CGRect(x: palm.x-7,y: palm.y-7,width: 14,height: 14)),with: .color(.white))
            }.frame(height: compact ? 100 : 180)
        }.frame(maxWidth: .infinity)
    }
}
