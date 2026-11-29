import SwiftUI

enum ReachTheme {
    static let paper = Color("ReachPaper")
    static let ink = Color("ReachInk")
    static let muted = Color("ReachMuted")
    static let accent = Color("AccentColor")
    static let amber = Color("ReachAmber")
    static let title = Font.system(size: 24, weight: .bold)
}

// Figma's 19pt SF Pro capsule controls, with native hover/disabled behavior.
struct ReachPrimaryButton: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 19, weight: .bold))
            .padding(.horizontal, 24).padding(.vertical, 16)
            .foregroundStyle(ReachTheme.ink)
            .background(.white.opacity(configuration.isPressed ? 0.22 : 0.12), in: .capsule)
            .overlay(Capsule().strokeBorder(.white.opacity(0.13)))
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .opacity(isEnabled ? 1 : 0.35)
            .hoverEffect()
    }
}

struct ReachWindowHeading: View {
    let title: String
    let subtitle: String
    var body: some View {
        VStack(spacing: 10) {
            Text(title).font(ReachTheme.title).lineSpacing(4)
            if !subtitle.isEmpty { Text(subtitle).font(.system(size: 17)).foregroundStyle(ReachTheme.muted).lineSpacing(3) }
        }.multilineTextAlignment(.center).frame(maxWidth: .infinity)
            .fixedSize(horizontal: false, vertical: true)
    }
}
