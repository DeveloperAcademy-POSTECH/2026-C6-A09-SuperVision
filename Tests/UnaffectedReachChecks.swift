import Foundation
import simd

@main struct UnaffectedReachChecks {
    @MainActor static func main() async throws {
        let root = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        let exportRoot = CommandLine.arguments.count > 2 ? URL(fileURLWithPath:CommandLine.arguments[2],isDirectory:true) : nil
        var count = 0
        func check(_ value: Bool, _ name: String) { precondition(value,name); count += 1; print("PASS \(name)") }
        var countdown = ReachIntroductionCountdown()
        check(countdown.secondsRemaining == 5,"introduction starts at five seconds")
        check(!countdown.advance(seconds:4,active:true,ready:true),"introduction cannot start early")
        check(!countdown.advance(seconds:30,active:false,ready:true) && countdown.secondsRemaining == 1,"background or pause does not consume countdown")
        check(!countdown.advance(seconds:1,active:true,ready:false) && countdown.secondsRemaining == 0,"elapsed delay cannot bypass readiness")
        check(countdown.advance(seconds:0,active:true,ready:true),"ready introduction automatically requests guidance")
        check(!countdown.advance(seconds:1,active:true,ready:true),"guidance requested only once")
        check(ReachIntroductionCountdown().secondsRemaining == 5,"new introduction resets delay")
        let valid = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        var head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        var now = 100.0
        func world(_ local: SIMD3<Float>) -> SIMD3<Float> {
            SIMD3<Float>(head.columns.3.x,head.columns.3.y,head.columns.3.z) + SIMD3<Float>(head.columns.0.x,0,head.columns.0.z)*local.x + SIMD3<Float>(0,local.y,0) + SIMD3<Float>(head.columns.2.x,0,head.columns.2.z)*local.z
        }
        func hands() -> [AffectedHand:ReachHandObservation] {
            [.left:.init(position:world([-0.18,-0.3,-0.65]),time:now,tracking:valid),.right:.init(position:world([0.18,-0.3,-0.65]),time:now,tracking:valid)]
        }
        func tick(_ s: ReachSession) {
            now += 0.033
            s.tick(now:now,dt:0.033,palm:world([s.hand.sign*0.18,-0.3,-0.65]),device:head,environment:.demoClear,trackingState:valid,sourceTime:now)
        }
        func ready(_ s: ReachSession) {
            for _ in 0..<600 {
                if s.phase == .measuring { return }
                tick(s)
                if s.phase == .positioning { s.confirmSeatReference() }
                if s.phase == .calibrating { s.confirmMovementStart() }
            }
            preconditionFailure("measurement not ready")
        }
        func finish(_ s: ReachSession) { ready(s); for _ in 0..<110 { tick(s) }; s.requestDirectionComplete() }
        func export(_ raw: ReachRawRecord, _ result: ReachWorkspaceResult, _ name: String) throws {
            guard let exportRoot else { return }
            let folder = exportRoot.appendingPathComponent(name)
            try FileManager.default.createDirectory(at:folder,withIntermediateDirectories:true)
            var syntheticRaw = raw, syntheticResult = result
            syntheticRaw.isSynthetic = true; syntheticResult.isSynthetic = true
            try ReachWorkspaceIO.encoder().encode(syntheticRaw).write(to:folder.appendingPathComponent("raw.json"))
            try ReachWorkspaceIO.encoder().encode(syntheticResult).write(to:folder.appendingPathComponent("workspace.json"))
        }
        for selected in AffectedHand.allCases {
            let s = ReachSession(), store = ReachWorkspaceStore(root:root.appendingPathComponent("bilateral-first-"+selected.rawValue))
            let flow = ReachMeasurementCoordinator(session:s,store:store)
            flow.beginBilateralRecognitionThenSelection(demo:false); s.spaceIsOpen = true
            flow.selectedAffectedHand = selected; flow.confirmAffectedSelection()
            check(flow.protocolStage == .recognizingBothHands,"cannot select before bilateral capture")
            for _ in 0..<24 { now += 0.05; flow.observeHands(hands(),now:now,head:head) }
            check(flow.protocolStage == .choosingAffectedSide && flow.bilateralReachCaptured,"capture both arms before selection")
            check(!flow.hasUnsavedData && flow.unaffectedRecord == nil,"no guessed side or model saved before selection")
            now += 20
            flow.observeHands([:],now:now,head:head)
            flow.selectedAffectedHand = selected; flow.confirmAffectedSelection()
            let captured = flow.forwardReach!
            check(captured.monotonicTime < now-10 && captured.recognitionHands.count == 2,"selection reuses capture-time bilateral evidence")
            check(flow.affectedHand == selected && captured.hand != selected,"selected affected side determines opposite modeled arm")
            check(abs(captured.forwardDistance-0.65)<0.00001,"stored reach comes from original pose")
            let id = flow.record!.attemptID
            flow.confirmAffectedSelection()
            check(flow.record?.attemptID == id,"confirmation cannot enqueue twice")
            try await flow.flush().get()
            check(flow.protocolStage == .affected && s.hand == selected,"save then enter selected affected protocol")
            let (raw,_) = try await store.load(store.root.appendingPathComponent(id))
            check(raw.forwardReach!.recognitionHands.count == 2 && raw.affectedSide == flow.affectedSide,"both measured positions survive disk save")
        }
        let cancelledSession = ReachSession(), cancelledStore = ReachWorkspaceStore(root:root.appendingPathComponent("cancel-before-choice"))
        let cancelled = ReachMeasurementCoordinator(session:cancelledSession,store:cancelledStore)
        cancelled.beginBilateralRecognitionThenSelection(demo:false); cancelledSession.spaceIsOpen = true
        for _ in 0..<24 { now += 0.05; cancelled.observeHands(hands(),now:now,head:head) }
        cancelledSession.spaceClosed(); _ = try await cancelled.completeArmOrSession().get()
        let cancelledList = try await cancelledStore.list()
        check(cancelledList.isEmpty,"leaving before selection does not persist a guessed side")
        // #145 production sequential path; legacy simultaneous cases below stay unchanged.
        for firstHand in AffectedHand.allCases {
            let sequentialSession = ReachSession()
            sequentialSession.usesHeadFixedROM = true
            let sequential = ReachMeasurementCoordinator(session:sequentialSession,store:ReachWorkspaceStore(root:root.appendingPathComponent("sequential-"+firstHand.rawValue)))
            sequential.beginSequentialRecognition(demo:false); sequentialSession.spaceIsOpen = true
            var direct = valid; direct.positionSource = "trackedPalmCenter"; direct.positionEstimated = false; direct.trackedKnuckleCount = 3
            func input(_ which: [AffectedHand]) -> [AffectedHand:ReachHandObservation] {
                Dictionary(uniqueKeysWithValues:which.map { ($0,.init(position:world([$0.sign*0.18+Float(sin(now*10))*0.01,-0.3,-0.65]),time:now,tracking:direct)) })
            }
            for _ in 0..<20 { now += 0.05; sequential.observeHands(input(AffectedHand.allCases),now:now,head:head) }
            check(sequential.protocolStage == .recognizingAffectedHand,"simultaneous hands never choose a side")
            for _ in 0..<8 { now += 0.05; sequential.observeHands(input([firstHand]),now:now,head:head) }
            now += 0.05; sequential.observeHands([:],now:now,head:head)
            for _ in 0..<8 { now += 0.05; sequential.observeHands(input([firstHand]),now:now,head:head) }
            check(sequential.protocolStage == .recognizingAffectedHand,"loss restarts continuous hold")
            for _ in 0..<12 { now += 0.05; sequential.observeHands(input([firstHand]),now:now,head:head) }
            check(sequential.protocolStage == .recognizingAffectedHand,"0.95 seconds of moving hand is not enough")
            for _ in 0..<2 { now += 0.05; sequential.observeHands(input([firstHand]),now:now,head:head) }
            check(sequential.protocolStage == .affectedHandRecognized && sequential.affectedHand == firstHand,"one second accepts moving qualifying hand")
            now += 1; sequential.observeHands([:],now:now,head:head)
            check(sequential.protocolStage == .recognizingUnaffectedHand,"first check transitions to other arm")
            for _ in 0..<20 { now += 0.05; sequential.observeHands(input([firstHand]),now:now,head:head) }
            check(sequential.forwardReach == nil,"affected hand cannot satisfy unaffected stage")
            for _ in 0..<20 { now += 0.05; sequential.observeHands(input([sequential.unaffectedHand]),now:now,head:head) }
            check(sequential.forwardReach == nil,"unaffected also waits a full second")
            now += 0.05; sequential.observeHands([:],now:now,head:head)
            for _ in 0..<20 { now += 0.05; sequential.observeHands(input([sequential.unaffectedHand]),now:now,head:head) }
            check(sequential.forwardReach == nil,"loss just before one second restarts unaffected hold")
            for _ in 0..<2 { now += 0.05; sequential.observeHands(input([sequential.unaffectedHand]),now:now,head:head) }
            check(sequential.forwardReach != nil,"unaffected recognized without affected hand")
            let pose = sequential.forwardReach!
            try pose.validate()
            check(pose.recognitionProtocol == "sequential-affected-first-v1" && pose.affectedRecognitionTime! < pose.monotonicTime,"separate capture times retained")
            var legacy = pose; legacy.recognitionProtocol = nil; legacy.affectedRecognitionTime = nil
            check((try? legacy.validate()) == nil,"old simultaneous validator still rejects stale first hand")
            let attempt = sequential.record!.attemptID
            sequential.observeHands(input([firstHand]),now:now,head:head)
            check(sequential.record!.attemptID == attempt,"duplicate observations cannot advance twice")
            try await sequential.flush().get()
            check(sequential.protocolStage == .affected && sequentialSession.hand == firstHand,"save then starts affected protocol")
            try export(sequential.unaffectedRecord!,sequential.unaffectedResult!,"sequential-"+firstHand.rawValue)
            let entry = sequential.entryRequestID
            sequential.reset()
            check(sequential.entryRequestID != entry && sequentialSession.phase == .welcome,"reset requests a fresh UI startup on the existing window")
            let resetEntry = sequential.entryRequestID
            sequential.beginSequentialRecognition(demo:false)
            check(sequential.protocolStage == .recognizingAffectedHand && sequential.forwardReach == nil,"restart clears sequential state")
            check(sequential.entryRequestID == resetEntry,"begin does not invalidate its own opening task")
            sequential.reset(prepareNewEntry:false)
            check(sequential.entryRequestID == resetEntry,"game transition reset does not reopen measurement")
        }
        for side in ReachAffectedSide.allCases {
            let store = ReachWorkspaceStore(root:root.appendingPathComponent(side.rawValue)), s = ReachSession()
            let flow = ReachMeasurementCoordinator(session:s,store:store)
            flow.affectedSide = side; flow.beginWithUnaffected(demo:false); s.spaceIsOpen = true
            let healthyHand: AffectedHand = side == .left ? .right : .left
            check(s.hand == healthyHand && flow.protocolStage == .recognizingBothHands,"selected unaffected hand / recognition stage \(side)")
            var partial = hands(); partial[.left]?.time = now-0.26
            flow.observeHands(partial,now:now,head:head)
            check(!flow.handIsValid(.left) && flow.handIsValid(.right) && flow.forwardReach == nil,"left stale is independent")
            partial = hands(); partial[.right] = nil
            flow.observeHands(partial,now:now,head:head)
            check(flow.handIsValid(.left) && !flow.handIsValid(.right) && flow.forwardReach == nil,"right missing is independent")
            partial = hands(); partial[.right]?.time = now+0.01
            flow.observeHands(partial,now:now,head:head)
            check(flow.forwardReach == nil,"future source rejected")
            partial = hands(); partial[healthyHand]?.position = world([healthyHand.sign*0.18,-0.3,0.1])
            flow.observeHands(partial,now:now,head:head)
            check(flow.forwardReach == nil && flow.protocolStage == .recognizingBothHands,"behind-head forward input rejected")
            let before = await store.workspaceBuildCount
            check(before == 0,"invalid recognition never starts model")
            flow.observeHands(hands(),now:now,head:head)
            let measuredRaw = flow.record!, measurement = flow.forwardReach!
            check(flow.protocolStage == .recognitionComplete && s.waitingForBothHands,"same recognition pose captured before inference")
            check(measurement.hand == healthyHand && abs(measurement.forwardDistance-0.65)<0.00001 && !measurement.maximumExtensionVerified,"head-relative distance / no extension claim")
            check(s.rawObservations.isEmpty && s.samples.isEmpty && measuredRaw.arms.allSatisfy { $0.observations.isEmpty && $0.report == nil },"no healthy trajectory or three-movement report")
            try await flow.flush().get()
            let modelResult = flow.unaffectedResult!, model = modelResult.modeledReach!
            try model.validate()
            check(flow.protocolStage == .affected && s.hand.rawValue == side.rawValue && s.routeIndex == 0,"saved model transitions to affected route zero")
            check(flow.record!.attemptID != measuredRaw.attemptID && flow.record!.sessionID == measuredRaw.sessionID,"separate attempts / common group")
            check(flow.record!.schemaVersion == 2 && flow.record!.forwardReach == nil && flow.result == nil && flow.record!.arms.allSatisfy { $0.observations.isEmpty },"affected attempt has no healthy calibration or points")
            check(s.frameID == measurement.frame.id && flow.record!.frame?.worldEpochID == measurement.frame.worldEpochID,"consistent head frame across auto transition")
            check(model.hand == healthyHand && !model.clinicallyValidated && !model.fullDirectionalCoverage && model.upperArmLength+model.forearmHandProxyLength > measurement.forwardDistance,"model estimate / lengths not measured reach")
            let repeated = try ReachWorkspaceBuilder.build(measuredRaw)
            check(try ReachWorkspaceIO.encoder().encode(modelResult) == ReachWorkspaceIO.encoder().encode(repeated),"deterministic identical input estimate")
            for point in model.points {
                precondition((0..<4).allSatisfy { point.jointAngles[$0] >= model.parameters.lower[$0] && point.jointAngles[$0] <= model.parameters.upper[$0] })
            }
            check(!model.points.isEmpty && simd_distance(model.points[0].position.vector,measurement.position.vector)<0.00001,"FK witness cloud and reference calibration")
            var longer = measurement; longer.position.z *= 1.5; longer.forwardDistance = -longer.position.z; longer.headToHandDistance = simd_length(longer.position.vector)
            let targetIndex = longer.recognitionHands.firstIndex { $0.hand == longer.hand }!
            longer.recognitionHands[targetIndex].position = longer.position
            let scaled = try ReachKinematicBuilder.build(longer)
            check(abs(scaled.upperArmLength-model.upperArmLength*1.5)<0.00001 && abs(scaled.forearmHandProxyLength-model.forearmHandProxyLength*1.5)<0.00001,"forward input scales estimated links")
            var mirrored = measurement; mirrored.hand = healthyHand == .left ? .right : .left; mirrored.position.x *= -1
            mirrored.recognitionHands = mirrored.recognitionHands.map { original in
                var hand = original; hand.hand = hand.hand == .left ? .right : .left; hand.position.x *= -1; return hand
            }.sorted { $0.hand.rawValue < $1.hand.rawValue }
            let mirror = try ReachKinematicBuilder.build(mirrored)
            check(mirror.points.count == model.points.count && zip(model.points,mirror.points).allSatisfy { a,b in
                simd_distance(SIMD3<Float>(-a.position.x,a.position.y,a.position.z),b.position.vector)<0.00001
            },"left-right reflection in frozen head coordinates")
            let unity = try measurement.frame.unityWorld(measurement.position,registeredWorldEpochID:measurement.frame.worldEpochID)
            let local = try measurement.frame.measurementPosition(unityWorld:unity,registeredWorldEpochID:measurement.frame.worldEpochID)
            check(simd_distance(local.vector,measurement.position.vector)<0.00001,"Unity frame conversion roundtrip")
            var invalid = model; invalid.points[0].jointAngles[0] = model.parameters.upper[0]+1
            check((try? invalid.validate()) == nil,"out-of-range pose rejected")
            var invalidParameters = model.parameters; invalidParameters.lower[1] = -1
            check((try? ReachKinematicBuilder.build(measurement,parameters:invalidParameters)) == nil,"unsupported anatomical range rejected")
            var mixed = measuredRaw
            mixed.arms[mixed.arms.firstIndex { $0.hand == healthyHand }!].observations = [.init(id:"mixed",sequence:0,time:0,sourceTimeKnown:false,sourceTime:nil,hand:healthyHand,route:.horizontalSweep,phase:"measuring",frameID:measurement.frame.id,segmentID:0,position:measurement.position,tracking:valid,trackingFlags:ReachTrackingFlag.flags(valid),inclusion:"observed",reason:"valid")]
            check((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(mixed))) == nil,"raw pose rejects trajectory mixture")
            let modelJSON = try ReachWorkspaceIO.encoder().encode(modelResult)
            check(try ReachBoundaryStore.model(workspaceJSON:modelJSON,hand:healthyHand.rawValue) == nil,"model prior excluded from game boundary consumer")
            let healthyFolder = store.root.appendingPathComponent(measuredRaw.attemptID)
            let saved = try await store.loadSnapshot(healthyFolder)
            check(saved.mode == .final && saved.raw.forwardReach?.id == measurement.id && saved.result?.modeledReach?.measurementID == measurement.id,"independent measured/model data persisted")
            var overstated = measuredRaw; overstated.forwardReach!.maximumExtensionVerified = true
            check((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(overstated))) == nil,"unobserved full-extension claim rejected")
            var clinical = modelResult; clinical.modeledReach!.clinicallyValidated = true
            check((try? ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(clinical))) == nil,"unvalidated model cannot become clinical evidence")
            let recoveryStore = ReachWorkspaceStore(root:root.appendingPathComponent("recover-"+side.rawValue))
            let previous = try await recoveryStore.save(measuredRaw,mode:.final)
            let latest = try await recoveryStore.save(measuredRaw,mode:.final)
            let recoverFolder = recoveryStore.root.appendingPathComponent(measuredRaw.attemptID)
            try Data("{}".utf8).write(to:recoverFolder.appendingPathComponent(latest.revision).appendingPathComponent("workspace.json"))
            let recovered = try await recoveryStore.loadSnapshot(recoverFolder)
            check(recovered.recoveredPrevious && recovered.commitVerified && recovered.result?.modeledReach?.measurementID == measurement.id,"v3 previous committed revision recovers measured/model pair")
            try FileManager.default.removeItem(at:recoverFolder.appendingPathComponent(previous.revision).appendingPathComponent("state.json"))
            let oldStyle = try await recoveryStore.loadSnapshot(recoverFolder)
            check(oldStyle.result?.modeledReach?.measurementID == measurement.id,"v3 no-sidecar rebuild validates estimate against raw pose")
            try FileManager.default.removeItem(at:recoverFolder.appendingPathComponent("current.json"))
            let history = ReachMeasurementCoordinator(session:ReachSession(),store:recoveryStore)
            await history.load(recoverFolder)
            check(history.isViewingSavedRecord && !history.savedRecordCommitVerified && history.unaffectedResult == nil && history.result == nil,"unverified model history is not published as a final result")
            try export(measuredRaw,modelResult,side.rawValue+"-unaffected")
            for _ in ReachRoute.allCases { finish(s); try await flow.flush().get() }
            let next = try await flow.completeArmOrSession().get()
            check(!next && flow.result?.workflowStatus == "completed" && flow.movementSaveRequestCount == 3,"unchanged #69 three affected completions")
            let affectedRaw = flow.record!, affected = flow.result!, totalBuilds = await store.workspaceBuildCount
            check(totalBuilds == 2 && affected.modeledReach == nil && affectedRaw.forwardReach == nil,"one model + one affected graph build without mixing")
            check(affectedRaw.arms.flatMap(\.observations).allSatisfy { $0.hand.rawValue == side.rawValue } && affected.arm(healthyHand)?.workspace == nil,"healthy never enters affected observed geometry")
            for result in [modelResult, affected] {
                let isModel = result.measurementProtocol == .unaffectedForwardKinematicsV1
                guard let range = result.reachRange else { preconditionFailure("missing common range") }
                let positions = isModel ? model.points.map(\.position) : affected.affectedArm!.workspace!.points.map(\.position)
                check(range.hand == result.measuredHand && range.frameID == result.frame?.id && range.units == "m" &&
                      range.source == (isModel ? .kinematicEstimate : .observedTrajectory) && range.positions == positions,
                      "common range matches original evidence and frame")
                var legacy = result
                legacy.reachRange = nil
                check(try ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(legacy)).reachRange == range,
                      "legacy result projects the same common range")
                var mismatched = result
                mismatched.reachRange = isModel ? affected.reachRange : modelResult.reachRange
                check((try? ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(mismatched))) == nil,
                      "refuse mislabeled range")
            }
            try export(affectedRaw,affected,side.rawValue+"-affected")
            let countBefore = model.points.count
            check(flow.unaffectedResult?.modeledReach?.points.count == countBefore,"affected recording preserves independent prior result")
            // Same head-local input under a rotated/translated world produces the same measurement/model.
            let rotated = ReachSession(), rotationFlow = ReachMeasurementCoordinator(session:rotated,store:ReachWorkspaceStore(root:root.appendingPathComponent("rotated-"+side.rawValue)))
            head = simd_float4x4(simd_quatf(angle:.pi/2,axis:[0,1,0])); head.columns.3 = [2,1.5,3,1]
            rotationFlow.affectedSide = side; rotationFlow.beginWithUnaffected(demo:false); rotated.spaceIsOpen = true
            rotationFlow.observeHands(hands(),now:now,head:head); try await rotationFlow.flush().get()
            check(simd_distance(rotationFlow.forwardReach!.position.vector,measurement.position.vector)<0.00001,"head-local pose invariant under world yaw/translation")
            head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        }
        // Failure must retain the one captured pose and cache the same derivation for retry.
        let fault = DiskFault(); fault.set(true)
        let failureStore = ReachWorkspaceStore(root:root.appendingPathComponent("failure"),beforeWrite:{ try fault.write() })
        let failing = ReachSession(), failed = ReachMeasurementCoordinator(session:failing,store:failureStore)
        failed.beginWithUnaffected(demo:false); failing.spaceIsOpen = true; failed.observeHands(hands(),now:now,head:head)
        if case .success = await failed.flush() { preconditionFailure("disk fault swallowed") }
        let held = try ReachWorkspaceIO.encoder().encode(failed.record!), heldAttempt = failed.record!.attemptID
        let builds = await failureStore.workspaceBuildCount
        check(failed.canRetrySave && failed.protocolStage == .recognitionComplete && builds == 1,"save failure blocks affected transition and retains calibration")
        failed.reset(); check(failed.record?.attemptID == heldAttempt,"unsaved snapshot cannot be reset")
        check(try ReachWorkspaceIO.encoder().encode(failed.record!) == held,"failed pose unchanged")
        fault.set(false); try await failed.retrySave().get()
        let afterBuilds = await failureStore.workspaceBuildCount
        check(afterBuilds == 1 && failed.protocolStage == .affected && failed.unaffectedRecord?.attemptID == heldAttempt,"retry reuses model and transitions only after commit")
        // Stop before recognition never builds an estimate. Retake starts with a fresh attempt/frame.
        let stopStore = ReachWorkspaceStore(root:root.appendingPathComponent("stop")), stopped = ReachSession()
        let stop = ReachMeasurementCoordinator(session:stopped,store:stopStore); stop.beginWithUnaffected(demo:false)
        stopped.finish(completed:false); _ = try await stop.completeArmOrSession().get()
        let stopBuilds = await stopStore.workspaceBuildCount
        check(stop.record?.workflowStatus == "interrupted" && stop.forwardReach == nil && stopBuilds == 0,"interruption without valid pose has no model")
        let retake = ReachSession(), retryFlow = ReachMeasurementCoordinator(session:retake,store:stopStore)
        retryFlow.beginWithUnaffected(demo:false); retake.spaceIsOpen = true
        let oldAttempt = retryFlow.record!.attemptID
        retake.recalibrateSeat(); try await retryFlow.flush().get()
        check(retryFlow.record!.attemptID != oldAttempt && retryFlow.forwardReach == nil && retake.rawObservations.isEmpty,"retake isolates attempt and raw state")
        retryFlow.observeHands(hands(),now:now,head:head); try await retryFlow.flush().get()
        let archive = try await stopStore.loadSnapshot(stopStore.root.appendingPathComponent(oldAttempt))
        check(archive.raw.workflowStatus == "recalibrated" && archive.raw.forwardReach == nil && archive.result == nil,"retake archives unmeasured attempt without fabricated data")
        // Real v1 fixtures keep their original meaning; v2 snapshots above keep #69's layout.
        let repo = URL(fileURLWithPath:#filePath).deletingLastPathComponent().deletingLastPathComponent()
        for name in ["partial","bilateral"] {
            let base = repo.appendingPathComponent("Docs/ReachWorkspaceExamples/"+name)
            let raw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf:base.appendingPathComponent("raw.json")))
            let original = try ReachWorkspaceIO.decodeResult(Data(contentsOf:base.appendingPathComponent("workspace.json")))
            check(try ReachWorkspaceIO.encoder().encode(ReachWorkspaceBuilder.build(raw)) == ReachWorkspaceIO.encoder().encode(original),"v1 raw/result preserved \(name)")
        }
        // The parameter oracle is extracted from the pinned public model, not duplicated expected outputs.
        let source = try JSONSerialization.jsonObject(with:Data(contentsOf:repo.appendingPathComponent("Docs/UNAFFECTED-REACH-SOURCES.json"))) as! [String:Any]
        let coordinates = source["coordinates"] as! [String:[String:Any]], parameters = ReachKinematicParameters()
        for (i,name) in ["GH_y","GH_z","GH_yy","EL_x"].enumerated() {
            let range = coordinates[name]!["range"] as! [Double]
            check(abs(parameters.lower[i]-Float(range[0]))<0.000001 && abs(parameters.upper[i]-Float(range[1]))<0.000001,"published source range \(name)")
        }
        print("UNAFFECTED CHECKS: \(count), FAILURES: 0")
    }
}
