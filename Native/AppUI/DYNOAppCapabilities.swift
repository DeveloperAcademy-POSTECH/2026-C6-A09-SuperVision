import Foundation

/// Export-time capabilities that are shared by Debug and Release builds.
///
/// Keep production flow flags separate from compiler conditions: a Release build
/// must still open the measurement space and launch a game from a real result.
enum DYNOAppCapabilities {
    static var isAppStore: Bool {
#if DYNO_APP_STORE
        true
#else
        false
#endif
    }

    static var supportsMeasuredGame: Bool {
        Bundle.main.object(forInfoDictionaryKey: "MeasuredGameFlow") as? Bool == true
    }
}

enum DynoLanguage {
    static let storageKey = "DYNO.InterfaceLanguage"
    static var defaultSelection: String { DYNOAppCapabilities.isAppStore ? "system" : "ko" }

    static func resolve(_ selection: String?, preferences: [String] = Locale.preferredLanguages) -> String {
        switch selection ?? defaultSelection {
        case "en": return "en"
        case "ko": return "ko"
        default:
            for preference in preferences {
                let code = Locale(identifier: preference).language.languageCode?.identifier
                if let code, ["en", "ko"].contains(code) { return code }
            }
            return "ko"
        }
    }

    static var code: String { resolve(UserDefaults.standard.string(forKey: storageKey)) }
    static var isEnglish: Bool { code == "en" }

    private static let bundles = Dictionary(uniqueKeysWithValues: ["en", "ko"].compactMap { code in
        Bundle.main.url(forResource: code, withExtension: "lproj").flatMap(Bundle.init(url:)).map { (code, $0) }
    })

    static func localized(_ key: String) -> String {
        bundles[code]?.localizedString(forKey: key, value: key, table: "Interface") ?? key
    }

    static func formatted(_ key: String, _ values: String...) -> String {
        String(format: localized(key), locale: Locale(identifier: code), arguments: values)
    }

    // Recovery and planning can publish these status strings from UnityFramework.
    // Translate at the display boundary to support older cached values as well.
    static func status(_ value: String) -> String {
        localized(value)
    }
}
