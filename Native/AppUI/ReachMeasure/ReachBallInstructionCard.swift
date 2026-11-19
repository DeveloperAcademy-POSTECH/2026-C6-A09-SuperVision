import SwiftUI
import UnityFramework

/// The Metal immersive space draws this SwiftUI card on a surface above the guide ball.
private struct ReachBallInstructionCard: View, Equatable {
    let instruction: String
    let stage: Int
    let confirmed: Bool
    let fillPercent: Int

    init(_ state: ReachSpatialProgressSnapshot) {
        instruction = state.instruction
        stage = state.stage + 1
        confirmed = ["startRecognized", "movementCompleted", "completed"].contains(state.state)
        let moving = ["measuring", "returning", "trackingLost"].contains(state.state)
        let progress = moving && state.motionProgress.isFinite ? min(1, max(0, state.motionProgress)) : 0
        fillPercent = confirmed ? 100 : Int((progress * 100).rounded())
    }

    private let lime = Color(red: 184 / 255, green: 1, blue: 0)
    var body: some View {
        ZStack {
            Color(white: 0.40).opacity(0.75)
            GeometryReader { proxy in
                let height = proxy.size.height * CGFloat(fillPercent) / 100
                VStack(spacing: 0) {
                    Spacer(minLength: 0)
                    lime.opacity(0.30).frame(height: height)
                }
            }
            if confirmed {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 52)).foregroundStyle(lime)
            } else {
                Text(verbatim: instruction)
                    .font(.system(size: 26, weight: .semibold))
                    .multilineTextAlignment(.center)
                    .lineLimit(5).minimumScaleFactor(0.75)
                    .padding(.horizontal, 24)
                    .padding(.top, 34)
            }
            VStack {
                HStack(spacing: 2) {
                    Text(verbatim: String(stage)).foregroundStyle(lime)
                    Text(verbatim: "/3").foregroundStyle(.white.opacity(0.8))
                }
                .font(.system(size: 20, weight: .semibold))
                .padding(.horizontal, 12).padding(.vertical, 5)
                .background(.black.opacity(0.35), in: Capsule())
                Spacer()
            }.padding(.top, 15)
        }
        .foregroundStyle(.white)
        .frame(width: 500, height: 250)
        .clipShape(RoundedRectangle(cornerRadius: 32))
        .overlay { RoundedRectangle(cornerRadius: 32).strokeBorder(.white.opacity(0.4)) }
    }
}

@MainActor final class ReachBallInstructionRenderer {
    private var lastCard: ReachBallInstructionCard?
    private var revision: Int64 = 0

    func revision(for state: ReachSpatialProgressSnapshot) -> Int64 {
        guard state.visible else { return 0 }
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
