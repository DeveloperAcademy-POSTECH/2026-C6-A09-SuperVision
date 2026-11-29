import Foundation

@main struct AppStoreModeChecks {
    static func main() throws {
        let bundle = Bundle(path: CommandLine.arguments[1])!
        let defaults = UserDefaults(suiteName: "AppStoreModeChecks-" + UUID().uuidString)!
        defaults.set("medium", forKey: "DYNO.Release.demoHeightProfile")
#if DYNO_APP_STORE
        precondition(DYNOAppCapabilities.isAppStore)
        precondition(DynoLanguage.resolve(nil, preferences: ["de-DE", "en-GB", "ko"]) == "en")
        precondition(DynoLanguage.resolve("system", preferences: ["ko-KR", "en-US"]) == "ko")
        precondition(DynoLanguage.resolve("system", preferences: ["en-AU", "ko-KR"]) == "en")
        precondition(DynoLanguage.resolve("system", preferences: ["ja-JP"]) == "ko")
        precondition(DynoLanguage.resolve("en", preferences: ["ko-KR"]) == "en")
        precondition(DynoLanguage.resolve("ko", preferences: ["en-US"]) == "ko")
        do {
            _ = try ReleaseGameProfileStore.selectedData(bundle: bundle, defaults: defaults)
            preconditionFailure("AppStore must refuse even a present demo catalog")
        } catch {}
        var buffer = [UInt8](repeating: 0, count: 1024)
        precondition(personalizedReadBundledMeasurement(&buffer, 1024) == 0)
        print("APP_STORE_MODE_PASSED catalog-refused/bundled-bridge-disabled")
#else
        precondition(!DYNOAppCapabilities.isAppStore)
        precondition(DynoLanguage.resolve(nil, preferences: ["en-US"]) == "ko")
        let data = try ReleaseGameProfileStore.selectedData(bundle: bundle, defaults: defaults)
        precondition(!data.isEmpty)
        print("RELEASE_DEMO_MODE_PASSED selected-height-profile-preserved")
#endif
    }
}
