import RealityKit
import SwiftUI

struct ROMResultSelection: Equatable {
    var hand: ROMHandSide
    var plane: ROMPlane?
    var showRawPaths = true
    var showVolume = true
}

struct ReachMeasuredResultView: View {
    let record: ReachRawRecord
    let result: ReachWorkspaceResult
    @State private var selection: ROMResultSelection
    @State private var summary: ROMCalibrationResult?
    @State private var loaded = false

    init(record: ReachRawRecord, result: ReachWorkspaceResult) {
        self.record = record
        self.result = result
        _selection = State(initialValue: ROMResultSelection(hand: result.affectedSide == .left ? .left : .right))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text("손 도달 범위").font(.title.bold()).accessibilityAddTraits(.isHeader)
            if let summary, let hand = summary.side(selection.hand) {
                if summary.sides.count > 1 {
                    Picker("측정한 손", selection: $selection.hand) {
                        ForEach(summary.sides, id: \.side) { Text($0.side.title).tag($0.side) }
                    }.pickerStyle(.segmented)
                } else { Text(hand.side.title).font(.headline) }
                Picker("측정 방향", selection: $selection.plane) {
                    Text("전체").tag(ROMPlane?.none)
                    ForEach(ROMPlane.allCases) { Text($0.title).tag(Optional($0)) }
                }.pickerStyle(.segmented)

                ReachROMMiniature(summary: summary, selection: selection)
                    .frame(height: 240)
                    .accessibilityLabel("손 경로와 도달 공간의 입체 모형")
                Text("모형을 좌우로 끌어 돌려보세요.").font(.caption).foregroundStyle(ReachTheme.muted)
                HStack {
                    Toggle("실제 손 경로", isOn: $selection.showRawPaths)
                    Toggle("추정 도달 범위", isOn: $selection.showVolume)
                }
                Text("굵은 선은 손이 움직인 경로예요. 가는 타원과 입체 윤곽은 세 방향의 기록에서 추정한 범위예요.")
                    .font(.callout).foregroundStyle(ReachTheme.muted)
                ForEach(ROMPlane.allCases.filter { selection.plane == nil || selection.plane == $0 }) { plane in
                    HStack {
                        Circle().fill(Self.color(plane)).frame(width: 10, height: 10)
                        Text(plane.title).font(.headline)
                        Spacer()
                        if let span = hand.capture(for: plane)?.summary.planarSpanMeters {
                            Text(Self.spanText(plane: plane, span: span)).monospacedDigit()
                        } else { Text("기록 없음") }
                    }
                }
                if !hand.hasValidVolume { Text("입체 도달 공간을 추정하기에는 세 방향의 기록이 부족해요.").font(.caption) }
            } else if loaded {
                Text("표시할 손 경로가 없어요.")
            } else {
                ProgressView("측정한 범위를 불러오고 있어요")
            }
        }
        .task(id: result.attemptID + result.generatedAt) {
            summary = ROMCalibrationResult.from(record: record, result: result)
            if let first = summary?.sides.first, summary?.side(selection.hand) == nil { selection.hand = first.side }
            loaded = true
        }
    }

    private static func color(_ plane: ROMPlane) -> Color {
        switch plane { case .horizontal: return Color(red: 184/255, green: 1, blue: 0); case .coronal: return .cyan; case .sagittal: return .orange }
    }
    private static func spanText(plane: ROMPlane, span: SIMD2<Float>) -> String {
        let axes: (String, String)
        switch plane {
        case .horizontal: axes = ("좌우", "앞뒤")
        case .coronal: axes = ("좌우", "위아래")
        case .sagittal: axes = ("위아래", "앞뒤")
        }
        return String(format: "%@ %.1f cm · %@ %.1f cm", axes.0, span.x * 100, axes.1, span.y * 100)
    }
}

/// The model is fit to the ordinary results window; it never anchors to a recorded world location.
private struct ReachROMMiniature: View {
    let summary: ROMCalibrationResult
    let selection: ROMResultSelection
    @State private var yaw: Float = -0.35
    @GestureState private var drag: CGFloat = 0
    @State private var scene = MiniatureScene()

    var body: some View {
        GeometryReader3D { proxy in
            RealityView { content in
                content.add(scene.pivot)
            } update: { content in
                let available = content.convert(proxy.frame(in: .local), from: .local, to: .scene)
                scene.update(summary: summary, selection: selection, available: available,
                             yaw: yaw + Float(drag) * 0.012)
            }
        }
        .contentShape(Rectangle())
        .gesture(DragGesture().updating($drag) { value, state, _ in state = value.translation.width }
            .onEnded { yaw += Float($0.translation.width) * 0.012 })
    }

    @MainActor private final class MiniatureScene {
        let pivot = Entity()
        let model = Entity()
        let renderer: ROMResultRenderer
        init() {
            renderer = ROMResultRenderer(root: model)
            pivot.addChild(model)
        }
        func update(summary: ROMCalibrationResult, selection: ROMResultSelection, available: BoundingBox, yaw: Float) {
            renderer.update(summary: summary, selection: selection)
            let bounds = model.visualBounds(relativeTo: model)
            let diameter = simd_length(bounds.extents)
            guard diameter.isFinite, diameter > 0, available.extents.x > 0, available.extents.y > 0 else { return }
            model.position = -bounds.center
            let displayDiameter = min(available.extents.x, available.extents.y) * 0.94
            pivot.scale = SIMD3(repeating: displayDiameter / diameter)
            pivot.position = available.center + SIMD3(0, 0, displayDiameter / 2)
            pivot.orientation = simd_quatf(angle: -0.22, axis: [1,0,0]) * simd_quatf(angle: yaw, axis: [0,1,0])
        }
    }
}
