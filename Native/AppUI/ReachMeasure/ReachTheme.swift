import SwiftUI

enum ReachTheme {
    static let paper = Color("ReachPaper")
    static let room = Color("ReachRoom")
    static let ink = Color("ReachInk")
    static let muted = Color("ReachMuted")
    static let accent = Color("AccentColor")
    static let amber = Color("ReachAmber")
}

struct ReachPrimaryButton: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 20, weight: .bold))
            .padding(.horizontal, 26).padding(.vertical, 15)
            .foregroundStyle(Color(red: 0.063, green: 0.173, blue: 0.161))
            .background(ReachTheme.accent.opacity(configuration.isPressed ? 0.7 : 1), in: .capsule)
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .opacity(isEnabled ? 1 : 0.35)
            .hoverEffect()
    }
}

struct ReachCard<Content: View>: View {
    @ViewBuilder var content: Content
    var body: some View {
        content.frame(maxWidth: .infinity, alignment: .leading)
            .padding(28)
            .background(ReachTheme.room.opacity(0.9), in: .rect(cornerRadius: 20))
    }
}
