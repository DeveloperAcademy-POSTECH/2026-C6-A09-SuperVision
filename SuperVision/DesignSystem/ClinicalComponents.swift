//
//  ClinicalComponents.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI

/// The white Figma panel stays editorial; only interactive controls use the system glass treatment.
@MainActor enum AppStyle {
    static let field = Color(white: 0.90)
    static let separator = Color(white: 0.89)
    static let muted = Color(white: 0.45)
    static let dark = Color(white: 0.20)
    static let title = semibold(26)
    static let body = regular(20)
    static let label = medium(18)
    static let caption = regular(16)
    static func regular(_ size: CGFloat) -> Font { .custom("Pretendard-Regular", size: size, relativeTo: .body) }
    static func medium(_ size: CGFloat) -> Font { .custom("Pretendard-Medium", size: size, relativeTo: .body) }
    static func semibold(_ size: CGFloat) -> Font { .custom("Pretendard-SemiBold", size: size, relativeTo: .body) }
    static func date(_ date: Date) -> String {
        let formatter = DateFormatter(); formatter.locale = AppLanguageSettings.shared.language.locale; formatter.dateFormat = "yyyy. MM. dd"
        return formatter.string(from: date)
    }
}

struct WhitePanel: ViewModifier {
    func body(content: Content) -> some View {
        content.padding(30).font(AppStyle.body).foregroundStyle(.black)
            .buttonStyle(.bordered).buttonBorderShape(.capsule).controlSize(.large)
            .background(.white, in: RoundedRectangle(cornerRadius: 20))
            .environment(\.colorScheme, .light)
    }
}
extension View {
    func whitePanel() -> some View { modifier(WhitePanel()) }
    func primaryAction() -> some View {
        buttonStyle(.borderedProminent).buttonBorderShape(.capsule).controlSize(.large)
            .tint(AppStyle.dark).font(AppStyle.medium(20)).foregroundStyle(.white)
            .frame(minHeight: 60)
    }
}

struct PanelHeading<Actions: View>: View {
    var title: String
    var back: (() -> Void)? = nil
    @ViewBuilder var actions: Actions
    var body: some View {
        HStack(spacing: 12) {
            if let back {
                Button(action: back) { Image(systemName: "chevron.left").font(.system(size: 22, weight: .medium)).frame(width: 32, height: 32) }
                    .buttonStyle(.bordered).buttonBorderShape(.circle).controlSize(.large)
                    .frame(minWidth: 60, minHeight: 60)
                    .accessibilityLabel(L("뒤로")).accessibilityIdentifier("panelBack")
            }
            Text(T(title)).font(AppStyle.title).lineLimit(1)
            Spacer(minLength: 12)
            actions.font(AppStyle.label)
        }.frame(minHeight: 60)
    }
}

struct FormField<Content: View>: View {
    var title: String
    @ViewBuilder var content: Content
    var body: some View { VStack(alignment: .leading, spacing: 12) { Text(T(title)).font(AppStyle.semibold(20)); content } }
}

struct OptionPicker<Option: CaseIterable & RawRepresentable & Hashable & Identifiable>: View where Option.RawValue == String, Option.AllCases: RandomAccessCollection {
    var title: String
    @Binding var selection: Option
    var body: some View {
        FormField(title: title) {
            HStack(spacing: 8) {
                ForEach(Option.allCases) { option in
                    if selection == option {
                        choice(option).buttonStyle(.borderedProminent).tint(AppStyle.dark).foregroundStyle(.white)
                            .accessibilityAddTraits(.isSelected)
                    } else {
                        choice(option).buttonStyle(.bordered).foregroundStyle(.black)
                    }
                }
            }.font(AppStyle.label).buttonBorderShape(.capsule).controlSize(.large)
        }
    }
    private func choice(_ option: Option) -> some View {
        Button { selection = option } label: {
            Text(T(option.rawValue)).frame(maxWidth: .infinity, minHeight: 32)
        }.accessibilityIdentifier("choice-\(title)-\(option.rawValue)")
            .accessibilityLabel("\(T(title)): \(T(option.rawValue))")
    }
}
