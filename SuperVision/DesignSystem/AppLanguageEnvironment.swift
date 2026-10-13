//
//  AppLanguageEnvironment.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import SwiftUI

private struct AppLanguageEnvironment: ViewModifier {
    func body(content: Content) -> some View {
        content.environment(\.locale, AppLanguageSettings.shared.language.locale)
    }
}

extension View {
    func appLanguage() -> some View { modifier(AppLanguageEnvironment()) }
}
