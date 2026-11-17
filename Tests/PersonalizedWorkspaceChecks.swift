//
//  PersonalizedWorkspaceChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/03/26.
//
import Foundation
@main struct PersonalizedWorkspaceChecks {
    static func main() throws {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        func save(_ date: String, _ synthetic: Bool, _ status: String) throws {
            let folder = root.appendingPathComponent(UUID().uuidString), revision = UUID().uuidString
            try FileManager.default.createDirectory(at: folder.appendingPathComponent(revision), withIntermediateDirectories: true)
            try JSONSerialization.data(withJSONObject: ["revision": revision]).write(to: folder.appendingPathComponent("current.json"))
            try JSONSerialization.data(withJSONObject: ["generatedAt": date, "isSynthetic": synthetic, "workflowStatus": status]).write(to: folder.appendingPathComponent(revision).appendingPathComponent("workspace.json"))
        }
        do { _ = try PersonalizedWorkspaceStore.latest(root: root); fatalError("empty store accepted") } catch {}
        try save("2026-01-01", false, "completed")
        try save("2026-01-02", false, "inProgress")
        try save("2026-01-03", true, "completed")
        let latest = try JSONSerialization.jsonObject(with: PersonalizedWorkspaceStore.latest(root: root)) as! [String: Any]
        precondition(latest["generatedAt"] as? String == "2026-01-02", "must not silently use older completed revision or synthetic data")
        precondition(latest["workflowStatus"] as? String == "inProgress", "caller must refuse incomplete latest snapshot")
        UserDefaults.standard.set(0.65,forKey:"DYNO.Personalized.chestDrop")
        precondition(personalizedSetting(2) == 0.4,"legacy chest setting ignored")
        UserDefaults.standard.set(0.15,forKey:"DYNO.Personalized.chestDrop")
        precondition(personalizedSetting(2) == 0.4,"fixed offset at either old extreme")
        UserDefaults.standard.removeObject(forKey:"DYNO.Personalized.chestDrop")
        UserDefaults.standard.set(0,forKey:"DYNO.Personalized.difficulty")
        precondition(personalizedSetting(4) == 1,"legacy short preference cannot shorten a game")
        UserDefaults.standard.removeObject(forKey:"DYNO.Personalized.difficulty")
        UserDefaults.standard.set(97,forKey:"DYNO.Personalized.seed")
        precondition(personalizedSetting(6) == 0,"legacy pattern preference cannot select a course")
        UserDefaults.standard.set(-1,forKey:"DYNO.Personalized.seed")
        precondition(personalizedSetting(6) == 0,"legacy seed slot stays reserved")
        UserDefaults.standard.removeObject(forKey:"DYNO.Personalized.seed")
        let profileKey = "DYNO.Release.demoHeightProfile"
        let priorProfile = UserDefaults.standard.object(forKey: profileKey)
        defer {
            if let priorProfile { UserDefaults.standard.set(priorProfile, forKey: profileKey) }
            else { UserDefaults.standard.removeObject(forKey: profileKey) }
        }
        for (id, expected): (String, Float) in [("petite", 0.14), ("short", 0.16), ("medium", 0.18), ("tall", 0.20), ("extraTall", 0.22)] {
            UserDefaults.standard.set(id, forKey: profileKey)
            precondition(abs(personalizedSetting(7) - expected) < 0.000001, "title height spacing \(id)")
        }
        UserDefaults.standard.removeObject(forKey: profileKey)
        precondition(abs(personalizedSetting(7) - 0.18) < 0.000001, "title's initial 160s default")
        UserDefaults.standard.set("obsolete-profile", forKey: profileKey)
        precondition(abs(personalizedSetting(7) - 0.18) < 0.000001, "unknown title profile default")
        print("TITLE_HEIGHT_SPACING_PASSED: 140s=14,150s=16,160s=18,170s=20,180s=22cm")
        precondition(personalizedReadWorkspace(nil, 0) == 0)
        let fixture = URL(fileURLWithPath: "DYNO unity/Assets/Scenes/PersonalizedSyntheticWorkspace.json")
        let json = try String(contentsOf: fixture, encoding: .utf8)
        precondition(json.withCString { personalizedInstallAmplification($0) } == 1, "same snapshot model installed")
        var invalid = try JSONSerialization.jsonObject(with: Data(json.utf8)) as! [String: Any]
        var frame = invalid["frame"] as! [String: Any]; frame["id"] = "other"; invalid["frame"] = frame
        let mismatch = String(data: try JSONSerialization.data(withJSONObject: invalid), encoding: .utf8)!
        precondition(mismatch.withCString { personalizedInstallAmplification($0) } == 0, "cross-frame model rejected")
        precondition(rcReachAmpModelHand() == -1, "old amplifier removed on rejection")
        print("PERSONALIZED_WORKSPACE_CHECKS_PASSED: missing input, latest revision, incomplete and synthetic separation, invalid buffer")
    }
}
