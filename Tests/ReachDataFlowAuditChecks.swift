import Foundation
import simd
import Darwin
import QuartzCore

// The real adapter consumes this fake transport. No real tracking/permission claims.
@MainActor enum ReachUnityTransport {
    static var reads = 0
    static var configures = 0
    static var packet = Data()
    static var received = 0.0
    static func configure(right: Bool, running: Bool) { configures += 1 }
    static func readSensors() -> (Data, Double) { reads += 1; return (packet, received) }
}
final class AuditGate: @unchecked Sendable {
    let entered = DispatchSemaphore(value: 0), release = DispatchSemaphore(value: 0)
    private let lock = NSLock()
    private var enabled = true
    func awaitEntry() -> Bool { entered.wait(timeout:.now()+5) == .success }
    func block() { lock.lock(); let wait = enabled; enabled = false; lock.unlock(); if wait { entered.signal(); release.wait() } }
}
struct AuditRow: Codable { var id: String; var status: String; var detail: String }
struct AuditMetric: Codable {
    var scenario: String; var simulatedSeconds: Double; var rawCount: Int
    var generationSeconds: Double; var captureSeconds: Double; var encodeSeconds: Double
    var saveSeconds: Double; var finalSeconds: Double; var writes: Int; var builds: Int
    var jsonBytes: Int; var peakRSSBytes: Int64; var memoryCheckpoints: [String:Int64]; var listSeconds: Double; var listCount: Int
}
@main struct ReachDataFlowAuditChecks {
    @MainActor static var rows: [AuditRow] = []
    @MainActor static var now = 0.0
    @MainActor static var head: simd_float4x4 = { var h = matrix_identity_float4x4; h.columns.3 = [0,1.35,0,1]; return h }()
    static let palm = SIMD3<Float>(-0.12,1.1,-0.45)
    static let valid = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true, wristTracked: true, middleFingerKnuckleTracked: true)
    @MainActor static func check(_ id: String, _ good: Bool, _ detail: String) {
        let row = AuditRow(id:id,status:good ? "PASS":"FAIL",detail:detail); rows.append(row)
        print("\(row.status) \(id): \(detail)")
    }
    static func clock() -> Double { ProcessInfo.processInfo.systemUptime }
    static func rss() -> Int64 { var usage = rusage(); getrusage(RUSAGE_SELF, &usage); return Int64(usage.ru_maxrss) }
    @MainActor static func tick(_ s: ReachSession, _ p: SIMD3<Float>? = palm, dt: Double = 1.0/30) {
        now += dt
        s.tick(now:now,dt:dt,palm:p,device:head,environment:.demoClear,trackingState:p == nil ? HandTrackingState(handTracked:false):valid)
    }
    @MainActor static func ready(_ s: ReachSession) {
        for _ in 0..<600 {
            if s.phase == .measuring { return }
            tick(s)
            if s.phase == .positioning { s.confirmSeatReference() }
            if s.phase == .calibrating { s.confirmMovementStart() }
        }
        fatalError("precondition: measurement entry failed")
    }
    @MainActor static func finish(_ s: ReachSession, ticks: Int = 100, moving: Bool = false) {
        ready(s)
        for i in 0..<ticks {
            // Continuous, spatially distinct, small steps; never returns to the start.
            let p = moving ? palm + SIMD3<Float>(0.00001 * Float(i),0.015 * sin(Float(i)*0.01),0):palm
            tick(s,p)
        }
        s.requestDirectionComplete()
    }
    @MainActor static func count(_ raw: ReachRawRecord) -> Int { raw.arms.reduce(0) { $0+$1.observations.count } }
    @MainActor static func make(_ root: URL) -> (ReachSession,ReachMeasurementCoordinator,ReachWorkspaceStore) {
        let store = ReachWorkspaceStore(root:root), s = ReachSession(), c = ReachMeasurementCoordinator(session:s,store:store)
        c.begin(demo:false); s.spaceIsOpen = true; return (s,c,store)
    }
    @MainActor static func main() async throws {
        setbuf(stdout,nil)
        let folder = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        let mode = CommandLine.arguments.count > 2 ? CommandLine.arguments[2]:"audit"
        if mode == "benchmark" {
            try await benchmark(folder,scenario:CommandLine.arguments[3],seconds:Int(CommandLine.arguments[4])!); return
        }
        if mode == "crash-write" {
            let data = try Data(contentsOf:folder.appendingPathComponent(CommandLine.arguments[3]+".json"))
            let raw = try ReachWorkspaceIO.decodeRaw(data)
            let store = ReachWorkspaceStore(root:folder.appendingPathComponent("crash-store"))
            let isFinal = raw.workflowStatus == "completed"
            _ = try await store.save(raw,mode:isFinal ? .final:.checkpoint); return
        }
        if mode == "crash-read" {
            let store = ReachWorkspaceStore(root:folder.appendingPathComponent("crash-store"))
            let attempts = try FileManager.default.contentsOfDirectory(at:store.root,includingPropertiesForKeys:nil)
            do {
                let result = try await store.loadSnapshot(attempts.first!)
                print("SNAPSHOT \(result.mode.rawValue) \(result.raw.arms.reduce(0) { $0+ReachSession.completedRouteCount($1.report) }) \(result.recoveredPrevious)")
            } catch {
                print("LOAD_ERROR \(error)"); exit(2)
            }
            return
        }
        // Actual run/adapter path, with synthetic transport and real scheduler (short wall time).
        let runSession = ReachSession(); runSession.prepare(demo:false); runSession.spaceIsOpen = true
        let handPacket:[String:Any] = ["sourceAge":0,"tracked":true,"skeletonKnown":true,"skeletonAvailable":true,"wristValid":true,"knuckleValid":true,"wrist":["x":-0.12,"y":1.08,"z":-0.45],"knuckle":["x":-0.12,"y":1.12,"z":-0.45]]
        let sensor:[String:Any] = ["immersiveReady":true,"providerRunning":true,"headValid":true,"head":[1,0,0,0,0,1,0,0,0,0,1,0,0,1.35,0,1],"left":handPacket,"right":handPacket,"planesRunning":true,"planes":[],"handPermission":1,"worldPermission":1,"error":""]
        ReachUnityTransport.packet = try JSONSerialization.data(withJSONObject:sensor)
        let feeder = Task { while !Task.isCancelled { ReachUnityTransport.received = CACurrentMediaTime(); try? await Task.sleep(for:.milliseconds(10)) } }
        let runner = Task { await runSession.run() }
        for phase in [ReachSession.Phase.positioning,.calibrating,.movementPreview] {
            runSession.phase = phase
            let before = ReachUnityTransport.reads
            try await Task.sleep(for:.milliseconds(160))
            check("sensor-\(phase)",ReachUnityTransport.reads > before && runSession.rawObservations.isEmpty,"real run + real HandTrackingService: reads increased; nonmeasurement ledger flat")
        }
        runSession.phase = .measuring; runSession.toggleUserPause()
        let restReads = ReachUnityTransport.reads
        try await Task.sleep(for:.milliseconds(160))
        check("sensor-rest",ReachUnityTransport.reads > restReads && runSession.rawObservations.isEmpty,"paused measurement still polls actual adapter")
        runner.cancel(); feeder.cancel(); await runner.value; await feeder.value
        now = 0
        // Auto-completion final-tick boundary and loss recovery cannot complete a stationary task.
        let auto = ReachSession(); auto.prepare(demo:false); ready(auto)
        let startCount = auto.rawObservations.count
        tick(auto)
        check("entry-boundary",startCount == 0 && auto.rawObservations.count == 1,"transition tick is preparation; next measuring tick recorded exactly once")
        for _ in 0..<120 { tick(auto,nil) }; for _ in 0..<120 { tick(auto) }
        check("loss-no-false-completion",auto.phase == .measuring,"loss/recovery plus stationary dwell does not complete")
        var callbackCount = -1, callbackTime = -1.0, callbackTickTime = -1.0
        auto.onMovementCompleted = { _ in callbackCount = auto.rawObservations.count; callbackTime = auto.rawObservations.last!.time; callbackTickTime = now }
        for i in 1...110 { tick(auto,palm+SIMD3<Float>(Float(i)*0.002,0,0)) }
        for i in (0..<110).reversed() { tick(auto,palm+SIMD3<Float>(Float(i)*0.002,0,0)) }
        for _ in 0..<40 { if auto.phase == .measuring { tick(auto) } }
        check("auto-final-tick",callbackCount == auto.rawObservations.count && callbackCount > 0 && callbackTime == callbackTickTime,"callback sees last tick in ledger; time=\(callbackTime), completionTick=\(callbackTickTime)")
        let finalCount = auto.rawObservations.count
        auto.requestDirectionComplete(); for _ in 0..<30 { tick(auto) }
        check("exit-boundary",auto.rawObservations.count == finalCount,"post-completion UI actions/introduction do not duplicate ledger")
        // Loss-only abandoned route: sample count does not change, quality totals still must be trimmed.
        let (s,c,store) = make(folder.appendingPathComponent("quality"))
        finish(s); try await c.flush().get()
        let first = c.record!.arms[0].report!
        ready(s); for _ in 0..<90 { tick(s,nil) }
        c.capture()
        let partial = c.record!
        let priorSamples = first.samples.count
        let partialReport = partial.arms[0].report!
        check("quality-loss-only-preserved",partialReport.samples.count == priorSamples && abs(partialReport.missingTrackingSeconds-3)<0.001,
              "unfinished loss-only route stays in diagnostic history with its own 90 frames/3s; never relabelled as completed-only")
        _ = try await store.save(partial,mode:.checkpoint)
        let attempt = store.root.appendingPathComponent(partial.attemptID)
        let historySession = ReachSession(), history = ReachMeasurementCoordinator(session:historySession,store:store)
        await history.load(attempt)
        let historyBefore = try ReachWorkspaceIO.encoder().encode(history.record!)
        let noResume = try await history.completeArmOrSession().get()
        history.capture(); history.recalibrate()
        let historyAfter = try ReachWorkspaceIO.encoder().encode(history.record!)
        check("quality-no-resume-path",!noResume && history.isViewingSavedRecord && historySession.phase == .completed && historyBefore == historyAfter,
              "loaded record cannot advance/capture/recalibrate; raw, report and quality totals unchanged")
        check("quality-history-consistent",history.selectedReport!.trackingFrames!.count == 190 && abs(history.selectedReport!.missingTrackingSeconds-3)<0.001,
              "full historical quality describes 100 valid + 90 missing frames, not a trimmed completed-only report")
        // Discovery and loader use identical validation, while commit provenance stays explicit.
        try FileManager.default.removeItem(at:attempt.appendingPathComponent("current.json"))
        let direct = try await store.loadSnapshot(attempt)
        let listed = try await store.listEntries()
        check("missing-pointer-direct",ReachSession.completedRouteCount(direct.raw.arms[0].report) == 1 && !direct.commitVerified,"direct load finds intact revision as unverified history")
        check("missing-pointer-discovery",listed.contains { $0.folder == attempt && !$0.commitVerified && $0.mode == .checkpoint },"normal revision is discoverable, labelled unverified; not a committed final")
        try Data("broken pointer".utf8).write(to:attempt.appendingPathComponent("current.json"))
        let malformedList = try await store.listEntries()
        check("corrupt-pointer-discovery",malformedList.contains { $0.folder == attempt && !$0.commitVerified },"malformed pointer also exposes only validated, unverified history")
        // A decodable JSON edit must fail the hash check, not just a parsing check.
        let candidates = try FileManager.default.contentsOfDirectory(at:attempt,includingPropertiesForKeys:nil).filter { UUID(uuidString:$0.lastPathComponent) != nil }
        for candidate in candidates {
            let file = candidate.appendingPathComponent("raw.json")
            var tampered = try ReachWorkspaceIO.decodeRaw(Data(contentsOf:file))
            tampered.arms[0].report!.missingTrackingSeconds += 0.1
            try ReachWorkspaceIO.encoder().encode(tampered).write(to:file)
        }
        let tamperedEntries = try await store.listEntries()
        check("valid-json-tamper-not-listed",!tamperedEntries.contains { $0.folder == attempt },"all revision files remain schema-valid but hash-mismatched: neither loader nor list trusts them")
        // Restore original data through the writer for the coordinate isolation checks below.
        _ = try await store.save(partial,mode:.checkpoint)
        let broken = store.root.appendingPathComponent(UUID().uuidString)
        let pendingOnly = store.root.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at:broken,withIntermediateDirectories:true)
        try Data("broken".utf8).write(to:broken.appendingPathComponent("current.json"))
        try FileManager.default.createDirectory(at:pendingOnly.appendingPathComponent(".pending-"+UUID().uuidString),withIntermediateDirectories:true)
        let filtered = try await store.listEntries()
        check("invalid-pending-not-listed",!filtered.contains { $0.folder == broken || $0.folder == pendingOnly },"corrupt pointer without valid revision and pending-only directories excluded")
        // Negative transform cases now exercise history isolation instead of removed registration.
        for (name,translation,angle) in [("registration-translation",Float(0.2),Float(0)),("registration-yaw",Float(0),Float.pi/6)] {
            let hs = ReachSession(), hc = ReachMeasurementCoordinator(session:hs,store:store)
            await hc.load(attempt)
            let old = hc.record!, oldFrame = old.frame!, oldWorld = try oldFrame.unityWorld(old.arms[0].observations.first { $0.position != nil }!.position!,registeredWorldEpochID:oldFrame.worldEpochID)
            hc.begin(demo:false)
            head = simd_float4x4(simd_quatf(angle:angle,axis:[0,1,0])); head.columns.3 = [translation,1.35,0,1]
            tick(hs); hs.confirmSeatReference()
            let fresh = hc.record!
            check(name,fresh.sessionID != old.sessionID && fresh.attemptID != old.attemptID && fresh.frame!.id != oldFrame.id && fresh.frame!.worldEpochID != oldFrame.worldEpochID && fresh.arms.allSatisfy { $0.observations.isEmpty && $0.report == nil } && hs.hand == .left && hs.routeIndex == 0,
                  "new head pose starts fresh left route 0 with new IDs/frame and no old raw; old history stays separate")
            let reread = try await store.loadSnapshot(attempt)
            let keptWorld = try reread.raw.frame!.unityWorld(reread.raw.arms[0].observations.first { $0.position != nil }!.position!,registeredWorldEpochID:oldFrame.worldEpochID)
            check(name+"-metadata-preserved",simd_distance(oldWorld.vector,keptWorld.vector)<0.00001,"historical frame/origin/axes unchanged on disk")
        }
        head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        // Real filesystem failures reach UI/Result and keep memory; retry after removing obstruction.
        let errorRoot = folder.appendingPathComponent("file-blocks-directory")
        try Data("block".utf8).write(to:errorRoot)
        let (es,ec,_) = make(errorRoot); finish(es)
        if case .failure = await ec.flush() { check("mkdir-error",ec.canRetrySave && ec.hasUnsavedData,"actual ENOTDIR-like createDirectory error reaches caller, raw retained") }
        else { check("mkdir-error",false,"unexpected success") }
        let held = count(ec.record!); try FileManager.default.removeItem(at:errorRoot)
        try await ec.retrySave().get()
        check("mkdir-retry",count(ec.record!)==held && ec.storageState == .saved,"same snapshot successfully retried after filesystem repair")
        let writeAttempt = errorRoot.appendingPathComponent(ec.record!.attemptID)
        try FileManager.default.removeItem(at:writeAttempt.appendingPathComponent("current.json"))
        try FileManager.default.createDirectory(at:writeAttempt.appendingPathComponent("current.json"),withIntermediateDirectories:true)
        finish(es)
        if case .failure = await ec.flush() { check("pointer-write-error",ec.canRetrySave && ec.storageState != .saved,"actual atomic file write to directory fails after revision move") }
        else { check("pointer-write-error",false,"unexpected success") }
        try FileManager.default.removeItem(at:writeAttempt.appendingPathComponent("current.json"))
        try await ec.retrySave().get()
        let afterWrite = try await ReachWorkspaceStore(root:errorRoot).loadSnapshot(writeAttempt)
        check("pointer-write-retry",ReachSession.completedRouteCount(afterWrite.raw.arms[0].report)==2,"retry restores valid pointer and cumulative 2-route raw")
        var invalid = afterWrite.raw; invalid.arms[0].report!.validTrackingSeconds = .nan
        do { _ = try await store.save(invalid,mode:.checkpoint); check("json-nonfinite",false,"unexpected NaN serialization success") }
        catch { check("json-nonfinite",error is EncodingError,"nonfinite report scalar rejected via throws: \(error)") }
        // Cancellation does not interrupt synchronous actor save; it still commits atomically.
        let gate = AuditGate(), cancelStore = ReachWorkspaceStore(root:folder.appendingPathComponent("cancel"),beforeWrite:{ gate.block() })
        let raw = afterWrite.raw
        let cancelled = Task { try await cancelStore.save(raw,mode:.checkpoint) }
        let entered = await Task.detached { gate.awaitEntry() }.value
        cancelled.cancel(); gate.release.signal()
        let receipt = try await cancelled.value
        let cancelledLoaded = try await cancelStore.loadSnapshot(cancelStore.root.appendingPathComponent(raw.attemptID))
        check("cancel-atomic",entered && !receipt.revision.isEmpty && cancelledLoaded.raw.attemptID == raw.attemptID,"cancelled task still commits: no cooperative Task.checkCancellation in synchronous save")
        // Deterministically blocked writer: same-attempt queue coalesces while MainActor stays live.
        let qgate = AuditGate(), qstore = ReachWorkspaceStore(root:folder.appendingPathComponent("queue"),beforeWrite:{ qgate.block() })
        let qs = ReachSession(), qc = ReachMeasurementCoordinator(session:qs,store:qstore); qc.begin(demo:false); qs.spaceIsOpen = true; finish(qs)
        _ = await Task.detached { qgate.awaitEntry() }.value
        check("ui-saving-before-commit",qc.storageState == .saving && qc.hasUnsavedData,"blocked writer cannot report saved; MainActor remains available")
        finish(qs); finish(qs)
        check("same-attempt-pending-bound",qc.auditPendingCount == 1,"pending cumulative requests=\(qc.auditPendingCount), active write=1")
        qgate.release.signal(); try await qc.flush().get()
        let qlatest = try await qstore.loadSnapshot(qstore.root.appendingPathComponent(qc.record!.attemptID))
        let qwriteCount = await qstore.writeCount
        check("coalesced-integrity",ReachSession.completedRouteCount(qlatest.raw.arms[0].report)==3 && qwriteCount==2,"3 completion requests become 2 writes, latest cumulative snapshot wins")
        // Distinct attempts are deliberately not coalesced. Characterize the lack of global bound.
        let agate = AuditGate(), astore = ReachWorkspaceStore(root:folder.appendingPathComponent("attempt-queue"),beforeWrite:{ agate.block() })
        let ass = ReachSession(), ac = ReachMeasurementCoordinator(session:ass,store:astore); ac.begin(demo:false); ass.spaceIsOpen = true; finish(ass)
        _ = await Task.detached { agate.awaitEntry() }.value
        for _ in 0..<20 { ass.recalibrateSeat(); ready(ass) }
        check("cross-attempt-retention",ac.auditPendingCount == 20,"20 recalibrations queue 20 distinct archival snapshots; no global cap, not a same-attempt coalescing failure")
        agate.release.signal(); try await ac.flush().get()
        // Space closes exactly after the left arm finishes, before coordinator switches arms.
        let (closed,closedFlow,_) = make(folder.appendingPathComponent("close-boundary"))
        closed.spaceIsOpen = true
        for _ in ReachRoute.allCases { finish(closed) }
        closed.spaceClosed()
        let advancesClosed = try await closedFlow.completeArmOrSession().get()
        check("closed-space-arm-switch",!advancesClosed && closed.hand == .left && !closed.spaceIsOpen && closedFlow.record!.workflowStatus == "interrupted" && closedFlow.record!.arms[1].workflowStatus == "notStarted","closed space archives left completion; right arm never starts; UIKit timing remains device-only")
        try await closedFlow.flush().get()
        // Full six-task fixture is emitted from the actual Swift store for parser/crash tests.
        let (fs,fc,fstore) = make(folder.appendingPathComponent("fixtures"))
        var checkpoints:[ReachRawRecord] = []
        for _ in AffectedHand.allCases {
            for _ in ReachRoute.allCases { finish(fs); try await fc.flush().get(); checkpoints.append(fc.record!) }
            _ = try await fc.completeArmOrSession().get()
        }
        let finalBuilds = await fstore.workspaceBuildCount
        check("six-boundary-final",fc.movementSaveRequestCount == 6 && finalBuilds==1 && fc.storageState == .saved,"six tasks, final flush and exactly one workspace calculation")
        let finalFolder = fstore.root.appendingPathComponent(fc.record!.attemptID)
        let finalView = ReachMeasurementCoordinator(session:ReachSession(),store:fstore)
        await finalView.load(finalFolder)
        check("final-history-readable",finalView.isViewingSavedRecord && finalView.savedRecordCommitVerified && finalView.result?.workflowStatus == "completed","committed historical final remains available to existing Unity result consumers")
        try FileManager.default.removeItem(at:finalFolder.appendingPathComponent("current.json"))
        let unknownView = ReachMeasurementCoordinator(session:ReachSession(),store:fstore)
        await unknownView.load(finalFolder)
        check("unverified-final-history-only",unknownView.isViewingSavedRecord && !unknownView.savedRecordCommitVerified && unknownView.result == nil && unknownView.storageState != .saved,"pointerless final-shaped data remains history, never a published final result")
        for (name,value) in [("one",checkpoints[0]),("two",checkpoints[1]),("five",checkpoints[4]),("six",checkpoints[5])] {
            try ReachWorkspaceIO.encoder().encode(value).write(to:folder.appendingPathComponent(name+".json"))
        }
        for (label,value,saveMode) in [("checkpoint",checkpoints[0],ReachWorkspaceStore.SaveMode.checkpoint),("final",checkpoints[5],.final)] {
            let output = folder.appendingPathComponent("unity/"+label)
            try FileManager.default.createDirectory(at:output,withIntermediateDirectories:true)
            let exportStore = ReachWorkspaceStore(root:output.appendingPathComponent("store"))
            let written = try await exportStore.save(value,mode:saveMode)
            let revision = exportStore.root.appendingPathComponent(value.attemptID).appendingPathComponent(written.revision)
            for file in ["raw.json","workspace.json","state.json"] { try FileManager.default.copyItem(at:revision.appendingPathComponent(file),to:output.appendingPathComponent(file)) }
        }
        try JSONEncoder().encode(rows).write(to:folder.appendingPathComponent("cases.json"))
        print("AUDIT COMPLETE: \(rows.filter {$0.status == "FAIL"}.count) failures / \(rows.count) assertions (report preserved; Python --strict controls exit)")
    }
    @MainActor static func benchmark(_ folder: URL, scenario: String, seconds: Int) async throws {
        let (s,c,store) = make(folder.appendingPathComponent("bench-store"))
        var generated = 0.0, capture = 0.0, encoding = 0.0, saved = 0.0, final = 0.0, jsonBytes = 0
        var memory: [String:Int64] = ["baseline":rss()]
        let started = clock()
        if ["preparation","guidance","rest"].contains(scenario) {
            tick(s); s.confirmSeatReference()
            for _ in 0..<400 { tick(s); if s.phase == .calibrating { break } }
            if scenario == "preparation" { s.confirmMovementStart() }
            if scenario == "rest" { ready(s); s.toggleUserPause() }
            for _ in 0..<(seconds*30) {
                // Keep preview pending by withholding hand; avoid crossing into measurement.
                tick(s,scenario == "preparation" ? nil:palm)
            }
            generated = clock()-started
        } else if scenario == "six" {
            for hand in AffectedHand.allCases {
                for _ in ReachRoute.allCases {
                    finish(s,ticks:seconds*30,moving:true)
                    let t=clock(); try await c.flush().get(); saved += clock()-t
                    memory["afterBoundary-\(c.movementSaveRequestCount)"]=rss()
                }
                _ = try await c.completeArmOrSession().get()
                if hand == .left { head.columns.3.x = 0 }
            }
            generated = clock()-started-saved
        } else {
            ready(s)
            for i in 0..<(seconds*30) {
                let p: SIMD3<Float>? = scenario == "loss" && i%60 < 15 ? nil : (scenario == "stationary" ? palm:palm+SIMD3<Float>(0.00001*Float(i),0.015*sin(Float(i)*0.01),0))
                tick(s,p)
                if i%1800 == 1799 { memory["generationSample-\(i+1)"]=rss() }
            }
            generated = clock()-started
            memory["afterGeneration"]=rss()
            let t=clock(); c.capture(); capture=clock()-t
            memory["afterCapture"]=rss()
            let e=clock(); jsonBytes=try ReachWorkspaceIO.encoder().encode(c.record!).count; encoding=clock()-e
            memory["afterIsolatedEncode"]=rss()
            let w=clock(); _=try await store.save(c.record!,mode:.checkpoint); saved=clock()-w
            memory["afterCheckpointSave"]=rss()
            let f=clock(); _=try ReachWorkspaceBuilder.build(c.record!); final=clock()-f
            memory["afterIsolatedBuild"]=rss()
        }
        memory["beforeExtraEncode"]=rss()
        if let raw=c.record, jsonBytes==0 { jsonBytes=try ReachWorkspaceIO.encoder().encode(raw).count }
        let listStart = clock(); let entries = try await store.listEntries(); let listTime = clock()-listStart
        let row = AuditMetric(scenario:scenario,simulatedSeconds:Double(seconds*(scenario == "six" ? 6:1)),rawCount:s.rawObservations.count+(scenario == "six" ? c.record!.arms[0].observations.count:0),generationSeconds:generated,captureSeconds:capture,encodeSeconds:scenario == "six" ? (await store.auditEncodeSeconds):encoding,saveSeconds:saved,finalSeconds:scenario == "six" ? (await store.auditWorkspaceSeconds):final,writes:await store.writeCount,builds:await store.workspaceBuildCount,jsonBytes:jsonBytes,peakRSSBytes:rss(),memoryCheckpoints:memory,listSeconds:listTime,listCount:entries.count)
        try JSONEncoder().encode(row).write(to:folder.appendingPathComponent("metric-\(scenario)-\(seconds).json"))
        print(String(data:try JSONEncoder().encode(row),encoding:.utf8)!)
    }
}
