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
