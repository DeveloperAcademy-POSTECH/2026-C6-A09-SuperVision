import Foundation

@main struct UnaffectedReachChecks {
    @MainActor static func main() async throws {
        let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let fixtures = URL(fileURLWithPath: CommandLine.arguments[2], isDirectory: true)
        let encoder = ReachWorkspaceIO.encoder()

        for hand in AffectedHand.allCases {
            for kind in ["affected", "unaffected"] {
                let fixture = fixtures.appendingPathComponent("\(hand.rawValue)-\(kind)")
                let raw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf: fixture.appendingPathComponent("raw.json")))
                let result = try ReachWorkspaceIO.decodeResult(Data(contentsOf: fixture.appendingPathComponent("workspace.json")))
                let isModeled = kind == "unaffected"
                let expectedProtocol: ReachMeasurementProtocol = isModeled ? .unaffectedForwardKinematicsV1 : .affectedThreePlaneV1
                let expectedHand: AffectedHand = isModeled ? (hand == .left ? .right : .left) : hand
                precondition(raw.isSynthetic && raw.measurementProtocol == expectedProtocol)
                precondition(result.isSynthetic && result.measurementProtocol == expectedProtocol && result.measuredHand == expectedHand)
                let derived = try ReachWorkspaceBuilder.build(raw)
                let derivedBytes = try encoder.encode(derived)
                let originalBytes = try encoder.encode(result)
                precondition(derivedBytes == originalBytes, "old evidence still produces the saved workspace")
                precondition((result.modeledReach != nil) == isModeled)
                precondition(result.reachRange?.source == (isModeled ? .kinematicEstimate : .observedTrajectory))

                var historical = result
                historical.reachRange = nil
                let reread = try ReachWorkspaceIO.decodeResult(encoder.encode(historical))
                precondition(reread.reachRange == result.reachRange)
                if let range = result.reachRange {
                    historical.reachRange = .init(hand: range.hand, frameID: "different", units: range.units,
                                                   source: range.source, positions: range.positions)
                }
                let unverifiedRange = try encoder.encode(historical)
                precondition((try? ReachWorkspaceIO.decodeResult(unverifiedRange)) == nil)

                let store = ReachWorkspaceStore(root: root.appendingPathComponent("\(hand.rawValue)-\(kind)"))
                let older = try await store.save(raw, mode: .final)
                let latest = try await store.save(raw, mode: .final)
                let attempt = store.root.appendingPathComponent(raw.attemptID)
                try Data("{}".utf8).write(to: attempt.appendingPathComponent(latest.revision).appendingPathComponent("workspace.json"))
                let recovered = try await store.loadSnapshot(attempt)
                precondition(recovered.recoveredPrevious && recovered.commitVerified)
                let recoveredBytes = try encoder.encode(recovered.result)
                precondition(recoveredBytes == originalBytes)
                try FileManager.default.removeItem(at: attempt.appendingPathComponent(older.revision).appendingPathComponent("state.json"))
                let legacyPair = try await store.loadSnapshot(attempt)
                precondition(legacyPair.result?.reachRange == result.reachRange)

                if isModeled {
                    var invalid = raw
                    invalid.forwardReach?.maximumExtensionVerified = true
                    let invalidRaw = try encoder.encode(invalid)
                    precondition((try? ReachWorkspaceIO.decodeRaw(invalidRaw)) == nil)
                    historical = result
                    historical.modeledReach?.clinicallyValidated = true
                    let invalidModel = try encoder.encode(historical)
                    precondition((try? ReachWorkspaceIO.decodeResult(invalidModel)) == nil)
                    try FileManager.default.removeItem(at: attempt.appendingPathComponent("current.json"))
                    let history = ReachMeasurementCoordinator(session: ReachSession(), store: store)
                    await history.load(attempt)
                    precondition(history.isViewingSavedRecord && !history.savedRecordCommitVerified && history.result == nil)
                } else {
                    precondition(recovered.result?.gameArm?.hand == hand)
                    let playable = try await store.playableMeasurements()
                    precondition(playable.isEmpty, "synthetic history cannot be used as a real measurement")
                }

                print("PASS saved \(hand.rawValue) \(expectedProtocol.rawValue) decoding, provenance and recovery")
            }
        }
    }
}
