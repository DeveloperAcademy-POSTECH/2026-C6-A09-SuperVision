//
//  PersonalizedCourseBridge.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/03/26.
//
import Foundation
import CryptoKit

/// Game-only spacing for title height choices. Direct measurements keep Unity's 20cm default.
public enum DemoChallengeSpacing {
    public static func extraRise(profileID: String?) -> Float {
        switch profileID {
        case "petite": return 0.14
        case "short": return 0.16
        case "medium": return 0.18
        case "tall": return 0.20
        case "extraTall": return 0.22
        default: return 0.18 // Same 160–170cm default as ProductionTitleView.
        }
    }
}

/// Read-only Release catalog. Its identifiers are the title's height choices;
/// each resource is a derived, non-synthetic completed measurement with an
/// integrity hash. This is deliberately separate from the app's private
/// measurement history and from development fixtures.
public enum ReleaseGameProfileStore {
    private struct Catalog: Decodable {
        let schemaVersion: Int
        let profiles: [Profile]
    }
    private struct Profile: Decodable {
        let id: String
        let resource: String
        let workspaceSHA256: String
    }
    enum Error: Swift.Error { case unavailable, invalid }

    public static func selectedData(bundle: Bundle = .main, defaults: UserDefaults = .standard) throws -> Data {
#if DYNO_APP_STORE
        throw Error.unavailable
#else
        guard let catalogURL = bundle.url(forResource: "profiles", withExtension: "json", subdirectory: "ReleaseGameProfiles"),
              let catalog = try? JSONDecoder().decode(Catalog.self, from: Data(contentsOf: catalogURL)),
              catalog.schemaVersion == 1,
              let id = defaults.string(forKey: "DYNO.Release.demoHeightProfile"),
              let profile = catalog.profiles.first(where: { $0.id == id }),
              let url = bundle.url(forResource: profile.resource, withExtension: "json", subdirectory: "ReleaseGameProfiles") else {
            throw Error.unavailable
        }
        let data = try Data(contentsOf: url)
        let digest = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        guard digest == profile.workspaceSHA256, try isUsableMeasuredWorkspace(data) else { throw Error.invalid }
        return data
#endif
    }

    private static func isUsableMeasuredWorkspace(_ data: Data) throws -> Bool {
        guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              root["workflowStatus"] as? String == "completed",
              root["measurementProtocol"] as? String == "affected-three-plane-v1",
              root["isSynthetic"] as? Bool == false,
              let affectedSide = root["affectedSide"] as? String,
              let arms = root["arms"] as? [[String: Any]],
              let affected = arms.first(where: { $0["hand"] as? String == affectedSide }),
              affected["workflowStatus"] as? String == "completed",
              affected["workspace"] as? [String: Any] != nil,
              affected["boundaryModel"] as? [String: Any] != nil else { return false }
        return true
    }
}

/// Experiment only. Select one current revision; never silently fall back to older usable arms.
public enum PersonalizedWorkspaceStore {
    public static func latest(root: URL) throws -> Data {
        var best: (String, Data)?
        for folder in try FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil) {
            guard UUID(uuidString: folder.lastPathComponent) != nil,
                  let pointer = try? Data(contentsOf: folder.appendingPathComponent("current.json")),
                  let object = try? JSONSerialization.jsonObject(with: pointer) as? [String: Any],
                  let revision = object["revision"] as? String, UUID(uuidString: revision) != nil,
                  let data = try? Data(contentsOf: folder.appendingPathComponent(revision).appendingPathComponent("workspace.json")),
                  let workspace = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  workspace["isSynthetic"] as? Bool == false,
                  let date = workspace["generatedAt"] as? String else { continue }
            if best == nil || date > best!.0 { best = (date, data) }
        }
        guard let best else { throw CocoaError(.fileNoSuchFile) }
        return best.1
    }
}
@_cdecl("RC_PersonalizedReadBundledMeasurement")
public func personalizedReadBundledMeasurement(_ buffer: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
#if DYNO_APP_STORE
    return 0
#else
#if DYNO_DEVELOPMENT_LAUNCHER
    guard let buffer, capacity > 0,
          let url = Bundle.main.url(forResource: "measured-right", withExtension: "json",
                                    subdirectory: "DebugGameFixtures"),
          let data = try? Data(contentsOf: url), data.count <= capacity else { return 0 }
#else
    guard let buffer, capacity > 0,
          let data = try? ReleaseGameProfileStore.selectedData(), data.count <= capacity else { return 0 }
#endif
    data.copyBytes(to: buffer, count: data.count)
    return Int32(data.count)
#endif
}

@_cdecl("RC_PersonalizedReadWorkspace")
public func personalizedReadWorkspace(_ buffer: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
    guard let buffer, capacity > 1,
          let data = try? PersonalizedWorkspaceStore.latest(root: ReachBoundaryStore.defaultRoot()),
          data.count < capacity else { return 0 }
    data.copyBytes(to: buffer, count: data.count); buffer[data.count] = 0
    return Int32(data.count)
}
@_cdecl("RC_PersonalizedSetting")
public func personalizedSetting(_ setting: Int32) -> Float {
    let d = UserDefaults.standard
    switch setting {
    case 0: return Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true ? 1 : 0
    case 1: return d.object(forKey: "DYNO.Personalized.amplification") == nil || d.bool(forKey: "DYNO.Personalized.amplification") ? 1 : 0
    case 2: return 0.4 // Fixed start-eye offset; ignore legacy chestDrop.
    case 3:
#if DYNO_DEVELOPMENT_LAUNCHER
        return Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true &&
            d.bool(forKey: "DYNO.Personalized.syntheticExample") ? 1 : 0
#else
        return 0 // Never use a synthetic measurement fixture in Release.
#endif
    case 4: return 1 // Legacy slot; course length is now a Unity code-only development setting.
    case 5:
#if DYNO_DEVELOPMENT_LAUNCHER
        return Float(min(3, max(0, d.integer(forKey: "DYNO.Personalized.fixture"))))
#else
        // Release reads the measured workspace selected by demoHeightProfile.
        // This old numeric setting only remains for Unity's legacy fixture name.
        return 0
#endif
    case 6: return 0 // Reserved. Unity chooses and captures the seed once per new game.
    case 7: return DemoChallengeSpacing.extraRise(profileID: d.string(forKey: "DYNO.Release.demoHeightProfile"))
    default: return 0
    }
}
@_cdecl("RC_PersonalizedStatus")
public func personalizedStatus(_ text: UnsafePointer<CChar>?) {
    UserDefaults.standard.set(text.map { String(cString: $0) } ?? "", forKey: "DYNO.Personalized.status")
}

@_cdecl("RC_PersonalizedInstallAmplification")
public func personalizedInstallAmplification(_ json: UnsafePointer<CChar>?) -> Int32 {
    guard let json else { return ReachAmplificationRuntime.install(nil) }
    let data = Data(bytes: json, count: strlen(json))
    guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
          let frame = object["frame"] as? [String: Any], let frameID = frame["id"] as? String,
          let model = try? ReachBoundaryStore.model(workspaceJSON: data), model.frameID == frameID else {
        return ReachAmplificationRuntime.install(nil)
    }
    return ReachAmplificationRuntime.install(model)
}
