import SwiftUI
import UnityFramework

/// The highlight follows the guide upward. The soft leading edge hardens
/// into a full-panel gradient only when measurement is confirmed.
struct ReachPanelProgressFill: View {
    let progress: Double

    var body: some View {
        GeometryReader { proxy in
            let height = proxy.size.height * CGFloat(progress)
            if height > 0 {
                LinearGradient(
                    colors: [Color("ReachGuideLime").opacity(0.30), Color(red: 247/255, green: 1, blue: 225/255).opacity(0.20)],
                    startPoint: .top, endPoint: .bottom
                )
                .mask {
                    if progress >= 1 {
                        Rectangle()
                    } else {
                        LinearGradient(stops: [.init(color: .clear, location: 0),
                                               .init(color: .black, location: min(1, 8 / height)),
                                               .init(color: .black, location: 1)],
                                       startPoint: .top, endPoint: .bottom)
                    }
                }
                .frame(height: height)
                .frame(maxHeight: .infinity, alignment: .bottom)
            }
        }
        .accessibilityHidden(true)
    }
}

/// The Metal immersive space draws this SwiftUI card on a surface above the guide ball.
private struct ReachBallInstructionCard: View, Equatable {
    let instruction: String
    let handLabel: String
    let confirmed: Bool
    let fillPercent: Int
    let retryingSweep: Bool

    init(_ state: ReachSpatialProgressSnapshot) {
        instruction = state.instruction
        handLabel = state.handLabel
        confirmed = state.showsPanelCheck
        fillPercent = Int((state.panelFill * 100).rounded())
        retryingSweep = state.state == "sweepRetry"
    }

    var body: some View {
        ZStack {
            Color(white: 0.40).opacity(0.75)
            ReachPanelProgressFill(progress: Double(fillPercent) / 100)
            if confirmed {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 36)).foregroundStyle(.white)
                    .offset(y: 12)
            } else if !instruction.isEmpty {
                Text(verbatim: instruction)
                    .font(.system(size: 24, weight: .bold))
                    .multilineTextAlignment(.center)
                    .lineSpacing(retryingSweep ? 7 : 0)
                    .lineLimit(5).minimumScaleFactor(0.75)
                    .padding(.horizontal, 24)
                    .offset(y: retryingSweep ? 10 : (DynoLanguage.isEnglish ? 12 : 0))
            }
            Text(verbatim: handLabel)
                .font(.system(size: 17, weight: .bold))
                .padding(.horizontal, 16).padding(.vertical, 6)
                .background(.black.opacity(0.25), in: Capsule())
                .padding(20)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
        .foregroundStyle(.white)
        .frame(width: 500, height: 250)
        .clipShape(RoundedRectangle(cornerRadius: 36))
        .overlay { RoundedRectangle(cornerRadius: 36).strokeBorder(.white.opacity(0.4)) }
    }
}

@MainActor final class ReachBallInstructionRenderer {
    private var lastCard: ReachBallInstructionCard?
    private var revision: Int64 = 0

    func revision(for state: ReachSpatialProgressSnapshot) -> Int64 {
        guard state.visible, !state.hideInstructionPanel else { return 0 }
        let card = ReachBallInstructionCard(state)
        if card != lastCard {
            let renderer = ImageRenderer(content: card)
            renderer.scale = 1.5
            guard let png = renderer.uiImage?.pngData() else { return 0 }
            revision = ReachUnityTransport.publishInstructionImage(png)
            lastCard = card
        }
        return revision
    }
}
