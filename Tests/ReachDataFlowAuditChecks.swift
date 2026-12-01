import Foundation
import Darwin

@main struct ReachDataFlowAuditChecks {
    static func main() async throws {
        let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let store = ReachWorkspaceStore(root: root)
        if CommandLine.arguments[2] == "write" {
            let raw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[3])))
            _ = try await store.save(raw, mode: raw.workflowStatus == "completed" ? .final : .checkpoint)
            return
        }
        let attempt = root.appendingPathComponent(CommandLine.arguments[3])
        do {
            let snapshot = try await store.loadSnapshot(attempt)
            let completedArms = snapshot.raw.arms.filter { $0.report?.completed == true }.count
            print("SNAPSHOT \(snapshot.mode.rawValue) \(completedArms) \(snapshot.commitVerified)")
        } catch {
            print("LOAD_ERROR \(error)")
            exit(2)
        }
    }
}
