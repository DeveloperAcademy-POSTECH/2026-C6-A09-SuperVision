//
//  PersonalizedCourseBridge.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/03/26.
//
import Foundation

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
        return Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true &&
            d.bool(forKey: "DYNO.Personalized.syntheticExample") ? 1 : 0
    case 4: return d.integer(forKey: "DYNO.Personalized.difficulty") == 1 ? 1 : 0
    case 5: return Float(min(3, max(0, d.integer(forKey: "DYNO.Personalized.fixture"))))
    case 6:
        let seed = d.object(forKey:"DYNO.Personalized.seed") as? Int ?? 7
        return Float([1,7,42,73,97].contains(seed) ? seed : 7)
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
