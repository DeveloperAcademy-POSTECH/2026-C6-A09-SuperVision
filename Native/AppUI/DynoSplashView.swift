import SwiftUI

struct DynoSplashView: View {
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
        .offset(y: isFloating ? -12 : 12)
        .padding(34)
        .accessibilityElement(children: .combine)
        .accessibilityLabel("DYNO. 2026 SuperVision")
        .task {
            guard !isFloating else { return }
            withAnimation(.easeInOut(duration: 1.8).repeatForever(autoreverses: true)) {
                isFloating = true
            }
        }
    }
}
