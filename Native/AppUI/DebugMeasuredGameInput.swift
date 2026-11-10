import Foundation

#if DYNO_DEVELOPMENT_LAUNCHER
enum DebugMeasuredGameInput {
    static func load(bundle: Bundle = .main) throws -> ReachWorkspaceResult {
        guard let url = bundle.url(forResource: "measured-right", withExtension: "json",
                                   subdirectory: "DebugGameFixtures") else {
            throw CocoaError(.fileNoSuchFile)
        }
        let result = try JSONDecoder().decode(ReachWorkspaceResult.self, from: Data(contentsOf: url))
        guard result.isSynthetic, result.workflowStatus == "completed",
              result.measurementProtocol == .affectedThreePlaneV1,
              let frame = result.frame, let arm = result.affectedArm,
              arm.workflowStatus == "completed", arm.workspace?.frameID == frame.id,
              let boundary = arm.boundaryModel, boundary.hand == arm.hand.rawValue,
              boundary.frameID == frame.id, boundary.isUsable else {
            throw CocoaError(.fileReadCorruptFile)
        }
        try frame.validate()
        try boundary.validate()
        return result
    }
}
#endif
