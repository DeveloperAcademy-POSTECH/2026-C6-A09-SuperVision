import SwiftUI

/// The app root can be rebuilt when a measurement or game space closes. Keep the
/// launch splash scoped to one app process rather than to one SwiftUI view instance.
@MainActor
enum DynoSplashPresentation {
    private static var hasPresented = false

    static func claim() -> Bool {
        guard !hasPresented else { return false }
        hasPresented = true
        return true
    }
}

struct DynoSplashView: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var isFloating = false

    var body: some View {
        VStack(spacing: 22) {
            Image("DynoSplash")
                .resizable()
                .scaledToFit()
                .frame(width: 470)

            Text("© 2026 SuperVision All Rights Reserved.")
                .font(.system(size: 21, weight: .medium))
                .foregroundStyle(.white)
        }
        .offset(y: reduceMotion ? 0 : (isFloating ? -12 : 12))
        .padding(34)
        .accessibilityElement(children: .combine)
        .accessibilityLabel("DYNO. 2026 SuperVision")
        .task(id: reduceMotion) {
            guard !reduceMotion else { isFloating = false; return }
            guard !isFloating else { return }
            withAnimation(.easeInOut(duration: 1.8).repeatForever(autoreverses: true)) {
                isFloating = true
            }
        }
        .transaction { if reduceMotion { $0.disablesAnimations = true } }
    }
}
