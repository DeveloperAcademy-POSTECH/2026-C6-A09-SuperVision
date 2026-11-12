import Foundation

@main struct DebugMeasuredGameInputChecks {
    static func main() throws {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".bundle")
        defer { try? FileManager.default.removeItem(at: root) }
        let resources = root.appendingPathComponent("DebugGameFixtures")
        try FileManager.default.createDirectory(at: resources, withIntermediateDirectories: true)
        let source = URL(fileURLWithPath: "Native/Assets/DebugGameFixtures/measured-right.json")
        let destination = resources.appendingPathComponent("measured-right.json")
        try FileManager.default.copyItem(at: source, to: destination)
        guard let bundle = Bundle(url: root) else { fatalError("fixture bundle") }
        let result = try DebugMeasuredGameInput.load(bundle: bundle)
        precondition(result.affectedSide == .right && result.isSynthetic)
        let arm = result.affectedArm!
        let workspace = try JSONEncoder().encode(result)
        try MeasuredClimbInput.select(hand: "right", frameID: result.frame!.id, boundary: arm.boundaryModel, workspace: workspace)
        let size = readSelectedMeasurement(nil, 0)
        precondition(size == workspace.count)
        var bytes = [UInt8](repeating: 0, count: Int(size))
        precondition(readSelectedMeasurement(&bytes, size) == size && Data(bytes) == workspace)
        precondition(rcReachAmpLoadSelected(1) == 1)
        precondition(rcReachAmpModelHand() == 1)
        precondition(rcReachAmpLoadSelected(0) == -1)
        var invalid = result
        invalid.isSynthetic = false
        try JSONEncoder().encode(invalid).write(to: destination)
        do {
            _ = try DebugMeasuredGameInput.load(bundle: bundle)
            fatalError("unmarked fixture accepted")
        } catch {}
        try FileManager.default.removeItem(at: destination)
        do {
            _ = try DebugMeasuredGameInput.load(bundle: bundle)
            fatalError("missing fixture accepted")
        } catch {}
        print("PASS bundled measurement decoding, frame/boundary validation, selected-hand amplification, invalid/missing rejection")
    }
}
