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
    static var isEnglish: Bool { UserDefaults.standard.string(forKey: storageKey) == "en" }

    // Recovery and planning can publish these status strings from UnityFramework.
    // Translate at the display boundary to support older cached values as well.
    static func status(_ value: String) -> String {
        guard isEnglish else { return value }
        return englishStatus[value] ?? value
    }

    private static let englishStatus = [
        "실제/증폭 손 경로를 연결할 수 없어 시작을 보류했습니다. 측정을 재확인해 주세요.": "The tracked and amplified hand paths couldn’t connect. Check your measurement.",
        "코스 측정 좌표/손 경로를 재확인해 주세요.": "Check the measured positions and hand paths for this course.",
        "증폭 꺼짐 · 양손 1:1": "Amplification off · Both hands at 1:1",
        "증폭 사용 불가 · 측정 경계 모델 없음": "Amplification unavailable · No reach boundary",
        "환측 증폭 켜짐 · 건측 1:1": "Affected side amplified · Other hand at 1:1"
    ]
}

/// Runtime-selected copy. Spoken Korean instructions use their original strings.
func dynoText(_ korean: @autoclosure () -> String, _ english: @autoclosure () -> String) -> String {
    DynoLanguage.isEnglish ? english() : korean()
}
