import SwiftUI

enum ReachTheme {
    static let paper = Color("ReachPaper")
    static let room = Color("ReachRoom")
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

struct ReachCard<Content: View>: View {
    @ViewBuilder var content: Content
    var body: some View {
        content.frame(maxWidth: .infinity, alignment: .leading)
            .padding(20)
            .background(ReachTheme.room, in: .rect(cornerRadius: 20))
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

struct ReachWindowProgress: View {
    let hand: AffectedHand
    let routeIndex: Int
    var body: some View {
        HStack(spacing: 14) {
            Text(DynoLanguage.formatted("%1$@ · %2$@/3 동작", DynoLanguage.isEnglish ? hand.title : (hand == .left ? "왼팔" : "오른팔"), "\(routeIndex + 1)")).font(.system(size: 15, weight: .semibold))
            Spacer()
            ForEach(0..<3) { index in
                let current = routeIndex
                Capsule().fill(index <= current ? ReachTheme.ink : .white.opacity(0.18))
                    .frame(width: index == current ? 24 : 8, height: 6)
            }
        }.foregroundStyle(ReachTheme.muted)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(DynoLanguage.formatted("%1$@, %2$@번째 동작. 선택한 환측의 세 동작", DynoLanguage.isEnglish ? hand.title : (hand == .left ? "왼팔" : "오른팔"), "\(routeIndex + 1)"))
    }
}

// Supporting actions keep native targets while leaving the demonstration dominant.
struct ReachAuxiliaryButton: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(.system(size: 17, weight: .semibold))
            .padding(.horizontal, 18).padding(.vertical, 10).frame(minHeight: 44)
            .foregroundStyle(ReachTheme.ink)
            .background(.white.opacity(configuration.isPressed ? 0.20 : 0.08), in: .capsule)
            .opacity(isEnabled ? 1 : 0.35).hoverEffect()
    }
}
