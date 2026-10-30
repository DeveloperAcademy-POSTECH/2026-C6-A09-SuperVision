import SwiftUI

enum ReachPalette {
    static func color(_ route: ReachRoute) -> Color {
        switch route {
        case .horizontalSweep: ReachTheme.accent
        case .frontalArc: .cyan
        case .sagittalArc: .purple
        case .reachForward, .reachUp, .reachOutward, .reachInward, .reachDown: ReachTheme.accent
        case .verticalFront: ReachTheme.accent
        case .verticalOutward: .cyan
        case .verticalSide: .blue
        case .verticalInward: .pink
        case .horizontalLow: ReachTheme.amber
        case .horizontalMiddle: .green
        case .horizontalHigh: .purple
        }
    }
}

struct LiveMeasurementFeedback: View {
    @Environment(ReachSession.self) private var session
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Circle().fill(session.recording ? ReachTheme.accent : ReachTheme.amber).frame(width: 9, height: 9)
                Text(session.feedback).font(.headline)
            }
            if [.measuring, .returning].contains(session.phase) {
                HStack(spacing: 20) {
                    value("머리에서 손", "\(Int(session.currentDistance * 100)) cm")
                    value("관찰 거리", "\(Int(session.observedDistance * 100)) cm")
                    value("기록", "\(session.samples.count)개")
                    value("내 손 속도", String(format: "%.1f cm/s", session.handSpeed * 100))
                }
            }
            if !session.environmentWarning.isEmpty && session.phase != .spaceChecking {
                Text(session.environmentWarning).font(.caption).foregroundStyle(ReachTheme.amber)
            }
            if session.phase != .spaceChecking {
                Text(session.phase == .movementPreview ? "안내가 끝나면 자동으로 시작해요 · 준비가 더 필요하면 잠시 쉬기" : (session.phase == .returning ? "기록 완료 · 다음 동작의 예시로 넘어갑니다" : "시간 제한 없음 · 다음 동작 한 번으로 이동 · 마지막은 결과 보기"))
                    .font(.caption).foregroundStyle(ReachTheme.muted)
                Text("초록 공 = 내 손 · 흰 궤적 = 실제 움직임 · 예시의 크기와 끝점은 성공 조건이 아니에요")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            }
        }
    }
    private func value(_ title: String, _ number: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.caption).foregroundStyle(ReachTheme.muted)
            Text(number).font(.title3.bold()).monospacedDigit()
        }
    }
}

struct ReachResultDetails: View {
    let report: ReachReport
    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            if report.schemaVersion >= 11 {
                Text("시작 머리를 기준으로 관찰한 위치").font(.title3.bold())
                Text("좌우 좌표 \(Int(report.sweepLevels.left*100)) ~ \(Int(report.sweepLevels.right*100)) cm · 높이 좌표 \(Int(report.sweepLevels.low*100)) ~ \(Int(report.sweepLevels.high*100)) cm")
                    .font(.title3).monospacedDigit()
                Text("머리가 0이에요. 좌우는 오른쪽이 +, 높이는 위쪽이 +예요. 예: 높이 −30 cm는 시작 머리보다 30 cm 아래예요. 처음 손을 놓은 위치는 원점으로 쓰지 않아요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            } else {
                Text("이전 기록 · 손 시작점 기준").font(.title3.bold())
            }
            let total = report.validTrackingSeconds + report.missingTrackingSeconds
            HStack {
                Text("손 인식 유지 \(total > 0 ? Int(report.validTrackingSeconds / total * 100) : 0)%")
                Text("인식 대기 \(Int(report.missingTrackingSeconds))초")
                Text("기록 \(report.samples.count)개")
            }.font(.callout).foregroundStyle(ReachTheme.muted)
            Text("인식 유지율은 센서 추적의 유지 시간 비율이며, 동작 정확도나 임상 신뢰도가 아닙니다.")
                .font(.caption).foregroundStyle(ReachTheme.muted)
            ForEach(report.routes) { route in
                HStack(alignment: .top) {
                    Circle().fill(ReachPalette.color(route.route)).frame(width: 8, height: 8).padding(.top, 7)
                    VStack(alignment: .leading, spacing: 4) {
                        Text("\(route.route.title) · \(route.endReason.title)").font(.callout.bold())
                        Text(route.route.isRangeFinding ? "방향 탐색 · \(route.sampleCount)개 관찰" : "머리 기준 관찰 거리 \(Int(route.observedDistance * 100)) cm · \(route.sampleCount)개 관찰")
                            .font(.caption).foregroundStyle(ReachTheme.muted)
                    }
                    Spacer()
                }
            }
            Text("실제 관찰: 좌우 폭 \(Int((report.sweepLevels.right - report.sweepLevels.left)*100))cm · 높이 차이 \(Int((report.sweepLevels.high-report.sweepLevels.low)*100))cm. 각 끝점을 연결한 중간 위치까지 도달했다고 가정하지 않습니다.")
                .font(.caption).foregroundStyle(ReachTheme.muted)
            Text("주변 면 확인 \(report.environmentChecks.filter { $0.outcome == "detectedPlanesNoConflict" }.count)회 · 겹침 안내 \(report.environmentChecks.filter { $0.outcome == "blocked" }.count)회")
                .font(.caption).foregroundStyle(ReachTheme.muted)
            Text("주변 면과 겹칠 수 있는 기록 \(report.samples.filter(\.environmentConflict).count)개")
                .font(.caption).foregroundStyle(ReachTheme.muted)
            Text("감지된 책상·벽 등 평면을 확인한 결과이며, 작은 물건이나 팔 전체의 충돌을 보장하지 않습니다.")
                .font(.caption).foregroundStyle(ReachTheme.muted)
            Text("관찰 종료는 신체적 최대치 판정이 아닙니다. 주의·자세·추적 상태를 함께 확인해주세요. 세 평면에서 관찰한 손의 궤적이며, 어깨·팔 길이로 보정한 임상 RWS가 아닙니다. 부족한 방향은 도달 불가로 판정하지 않습니다.")
                .font(.caption).foregroundStyle(ReachTheme.amber)
        }
    }
}

struct ReachCloud: View {
    enum Projection: String, CaseIterable, Identifiable {
        case front = "정면 · 좌우/높이", top = "위에서 · 좌우/깊이", side = "옆에서 · 깊이/높이"
        var id: String { rawValue }
    }
    var samples: [ReachSample]
    @State private var projection = Projection.front
    @State private var selectedRoute: ReachRoute?
    private var visibleSamples: [ReachSample] { samples.filter { selectedRoute == nil || $0.route == selectedRoute } }
    var body: some View {
        VStack(spacing: 10) {
            Picker("동작별 궤적", selection: $selectedRoute) {
                Text("전체 동작").tag(nil as ReachRoute?)
                ForEach(ReachRoute.allCases) { Text($0.title).tag(Optional($0)) }
            }.pickerStyle(.menu)
            Picker("보는 방향", selection: $projection) {
                ForEach(Projection.allCases) { Text($0.rawValue).tag($0) }
            }.pickerStyle(.segmented)
            Canvas { context, size in
                func vertical(_ p: Position3D) -> Float { projection == .top ? -p.z : p.y }
                func horizontal(_ p: Position3D) -> Float { projection == .side ? -p.z : p.x }
                let xValues = visibleSamples.map { horizontal($0.position) } + [Float.zero]
                let yValues = visibleSamples.map { vertical($0.position) } + [Float.zero]
                let minX = min(xValues.min() ?? 0, -0.08) - 0.03
                let maxX = max(xValues.max() ?? 0, 0.08) + 0.03
                let minY = min(yValues.min() ?? 0, -0.04) - 0.03
                let maxY = max(yValues.max() ?? 0, 0.12) + 0.03
                let scale = min((size.width - 64) / CGFloat(maxX - minX), (size.height - 48) / CGFloat(maxY - minY))
                func point(_ x: Float, _ y: Float) -> CGPoint {
                    CGPoint(x: 32 + CGFloat(x - minX) * scale, y: size.height - 26 - CGFloat(y - minY) * scale)
                }
                for i in Int(floor(minX * 10))...Int(ceil(maxX * 10)) {
                    let x = Float(i) / 10
                    guard x >= minX, x <= maxX else { continue }
                    var line = Path(); line.move(to: point(x, minY)); line.addLine(to: point(x, maxY))
                    context.stroke(line, with: .color(ReachTheme.muted.opacity(i == 0 ? 0.7 : 0.15)), lineWidth: 1)
                    context.draw(Text("\(i * 10)").font(.system(size: 10)).foregroundColor(ReachTheme.muted), at: CGPoint(x: point(x, minY).x, y: size.height - 10))
                }
                for i in Int(floor(minY * 10))...Int(ceil(maxY * 10)) {
                    let y = Float(i) / 10
                    guard y >= minY, y <= maxY else { continue }
                    var line = Path(); line.move(to: point(minX, y)); line.addLine(to: point(maxX, y))
                    context.stroke(line, with: .color(ReachTheme.muted.opacity(i == 0 ? 0.7 : 0.15)), lineWidth: 1)
                    context.draw(Text("\(i * 10)").font(.system(size: 10)).foregroundColor(ReachTheme.muted), at: CGPoint(x: 12, y: point(minX, y).y))
                }
                for (i, sample) in visibleSamples.enumerated() where i % 2 == 0 {
                    let p = point(horizontal(sample.position), vertical(sample.position))
                    context.fill(Path(ellipseIn: CGRect(x: p.x - 2.2, y: p.y - 2.2, width: 4.4, height: 4.4)), with: .color((sample.environmentConflict ? ReachTheme.amber : ReachPalette.color(sample.route)).opacity(0.7)))
                }
                let origin = point(0, 0)
                context.draw(Text(samples.first?.positionReference == "initialHead" ? "머리" : "시작").font(.system(size: 11, weight: .bold)).foregroundColor(.white), at: CGPoint(x: origin.x + 14, y: origin.y + 12))
                context.draw(Text("cm").font(.system(size: 11)).foregroundColor(ReachTheme.muted), at: CGPoint(x: size.width - 15, y: size.height - 12))
            }
        }
        .accessibilityLabel("측정한 좌표 기준 센티미터 눈금의 손 궤적. 보기 방향을 바꿔 높이와 깊이를 확인할 수 있습니다.")
    }
}

struct EnvironmentFeedback: View {
    @Environment(ReachSession.self) private var session
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if !session.blockedRoutes.isEmpty {
                Label("손 주변 물건을 치워주세요", systemImage: "exclamationmark.triangle")
                    .foregroundStyle(ReachTheme.amber)
            } else {
                ProgressView(value: session.scanProgress).tint(ReachTheme.accent)
                Text(session.environmentHasObservation ? "주변 공간 확인 중" : "바닥과 주변을 천천히 둘러보세요")
            }
        }
    }
}
