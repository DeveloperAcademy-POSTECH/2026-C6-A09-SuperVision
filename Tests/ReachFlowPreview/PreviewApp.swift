import SwiftUI
import RealityKit
import QuartzCore
import simd

// Geometry probes are injected only into temporary QA compiler copies by the builder.
@MainActor enum PreviewLayoutProbe {
    static var frames: [String: CGRect] = [:]
    static func record(_ name: String, _ rect: CGRect) { frames[name] = rect }
    static var json: [String: [Double]] {
        frames.mapValues { [Double($0.minX),Double($0.minY),Double($0.width),Double($0.height)] }
    }
}

// QA-only target, never copied to Native or Unity Assets. No real sensor permissions.
@MainActor enum ReachUnityTransport {
    // No Unity renderer in QA; its native preview host owns the window handoff.
    static func beginPresentation() -> Int64 { 0 }
    static func presentationIsReady(_ id: Int64) -> Bool { false }
    static func configure(right: Bool, running: Bool) {}
    static func render(_ data: Data) {}
    static func publishInstructionImage(_ image: Data) -> Int64 { 0 }
    static func readSensors() -> (Data,Double) { (Data(),0) }
}
final class PreviewDiskFault: @unchecked Sendable {
    private let lock = NSLock()
    private var fails = false
    private var delay = 0.0
    func set(fails: Bool, delay: Double = 0) { lock.lock(); self.fails=fails; self.delay=delay; lock.unlock() }
    func write() throws {
        lock.lock(); let fail=fails, wait=delay; lock.unlock()
        if wait > 0 { Thread.sleep(forTimeInterval:wait) }
        if fail { throw CocoaError(.fileWriteOutOfSpace) }
    }
}
@MainActor @Observable final class PreviewDriver {
    let session: ReachSession
    let measurement: ReachMeasurementCoordinator
    let store: ReachWorkspaceStore
    let folder: URL
    let disk: PreviewDiskFault
    private var lifecycle: Task<Void,Never>?
    private var finalizedAttempt: String?
    private let visualization=ReachVisualizationState()
    private(set) var displayFrame: UnityDisplayFrame?
    var nativeSpatialDiagnostics: [String:Double] = [:]
    var nativeWindowHidden = false
    func activate() {
        guard lifecycle == nil else { return }
        lifecycle=Task { await run() }
    }
    var closeSpaceForReentry: (() async -> Void)?
    var missingMedia = false
    var status = "실제 ContentView · 합성 입력 대기"
    private var events: [[String:String]] = []
    init() {
        session = ReachSession()
        folder = FileManager.default.urls(for:.documentDirectory,in:.userDomainMask)[0]
        let disk = PreviewDiskFault(); self.disk = disk
        store = ReachWorkspaceStore(root:folder.appendingPathComponent("SyntheticPreviewRecords"),beforeWrite:{ try disk.write() })
        measurement = ReachMeasurementCoordinator(session:session,store:store)
    }
    func note(_ message: String) {
        status = message
        events.append(["time":ISO8601DateFormatter().string(from:Date()),"state":message])
        if let data = try? JSONSerialization.data(withJSONObject:events,options:[.prettyPrinted,.sortedKeys]) {
            try? data.write(to:folder.appendingPathComponent("preview-trace.json"),options:.atomic)
        }
    }
    func run() async {
        if ProcessInfo.processInfo.arguments.contains("--flow-preview-ui-cases") {
            await runWindowUICases(); return
        }
        var choiceShownAt: Date?
        var lastPhase = ""
        var reentryAttempt: String?
        var reentryFinished = false
        var runner: Task<Void,Never>?
        defer { runner?.cancel() }
        note("QA source UI / simulated input / no Unity player")
        while !Task.isCancelled {
            let arguments = ProcessInfo.processInfo.arguments
            if arguments.contains("--flow-preview-select-left") || arguments.contains("--flow-preview-select-right") || arguments.contains("--flow-preview-reentry") {
                if measurement.protocolStage == .choosingAffectedSide {
                    if choiceShownAt == nil { choiceShownAt = Date() }
                    let elapsed = Date().timeIntervalSince(choiceShownAt!)
                    if elapsed >= 2 { measurement.selectedAffectedHand = arguments.contains("--flow-preview-select-right") ? .right : .left }
                    if elapsed >= 3 { measurement.confirmAffectedSelection() }
                } else { choiceShownAt = nil }
            }
            if ProcessInfo.processInfo.arguments.contains("--flow-preview-autoplay"), session.canRequestSpatialGuidance { session.requestSpatialGuidance() }
            if measurement.needsRunnerRestart {
                runner?.cancel(); if let runner { await runner.value }; runner = nil
                measurement.needsRunnerRestart = false
            }
            if session.spaceIsOpen && session.active && runner == nil {
                // Real production run(), including its synthetic sensor generator and timing.
                runner = Task { await session.run() }
            }
            if ProcessInfo.processInfo.arguments.contains("--flow-preview-reentry"), !reentryFinished {
                if reentryAttempt == nil && measurement.protocolStage == .choosingAffectedSide {
                    reentryAttempt = measurement.record?.attemptID
                    await closeSpaceForReentry?()
                    session.spaceClosed()
                    runner?.cancel(); if let runner { await runner.value }; runner = nil
                    _ = try? await measurement.completeArmOrSession().get()
                    measurement.reset()
                    note("REENTRY requested after leaving during recognition")
                } else if let previous = reentryAttempt, measurement.record?.attemptID != previous,
                          measurement.protocolStage == .affected, session.active, session.spaceIsOpen {
                    let data = try? JSONSerialization.data(withJSONObject:["passed":true,"newAttempt":true,"stage":"affected"],options:.prettyPrinted)
                    try? data?.write(to:folder.appendingPathComponent("reentry-result.json"),options:.atomic)
                    note("REENTRY PASS: same window restarted recognition and reached affected flow")
                    reentryFinished = true
                }
            }
            let phase = "\(session.phase) / \(session.hand.rawValue) / \(session.currentRoute.rawValue) / requests=\(measurement.movementSaveRequestCount)"
            if phase != lastPhase { note(phase); lastPhase = phase }
            if (session.spaceIsOpen || PreviewConfiguration.nativeSpatial) && [.completed,.failed].contains(session.phase) && measurement.record?.attemptID != finalizedAttempt {
                finalizedAttempt=measurement.record?.attemptID
                runner?.cancel()
                if let runner { await runner.value }
                runner = nil
                let next = await measurement.completeArmOrSession()
                if case .failure(let error) = next, PreviewConfiguration.nativeSpatial {
                    session.spaceIsOpen=false;note("SAVE FAILURE retained for retry: \(error)")
                }
                if case .success(false) = next {
                    session.spaceIsOpen = false
                    note("FINAL saved=\(measurement.storageState == .saved) synthetic=\(measurement.record?.isSynthetic == true) requests=\(measurement.movementSaveRequestCount)")
                    let output:[String:Any] = ["unaffectedSaved":measurement.unaffectedResult?.modeledReach != nil,"unaffectedPoints":measurement.unaffectedResult?.modeledReach?.points.count ?? 0,"unaffectedAttempt":measurement.unaffectedRecord?.attemptID ?? "","affectedAttempt":measurement.record?.attemptID ?? "","schemaVersion":measurement.record?.schemaVersion ?? 0,"measurementProtocol":measurement.record?.measurementProtocol?.rawValue ?? "legacy-bilateral","simulated":true,"unityPlayer":false,"requests":measurement.movementSaveRequestCount,"writes":await store.writeCount,"workspaceBuilds":await store.workspaceBuildCount,"saved":measurement.storageState == .saved,"leftRoutes":measurement.record?.arms[0].report?.routes.count ?? 0,"rightRoutes":measurement.record?.arms[1].report?.routes.count ?? 0,"automaticReasons":measurement.record?.arms.flatMap { $0.report?.routes.map { $0.endReason.rawValue } ?? [] } ?? []]
                    if PreviewConfiguration.nativeSpatial,
                       let data=try? JSONSerialization.data(withJSONObject:nativeSpatialDiagnostics,options:[.prettyPrinted,.sortedKeys]) {
                        try? data.write(to:folder.appendingPathComponent("native-spatial.json"),options:.atomic)
                    }
                    if let data=try? JSONSerialization.data(withJSONObject:output,options:[.prettyPrinted,.sortedKeys]) { try? data.write(to:folder.appendingPathComponent("preview-result.json"),options:.atomic) }
                }
            }
            if PreviewConfiguration.nativeSpatial {displayFrame=visualization.frame(session:session,includeSpatialProgress:measurement.protocolStage == .affected)}
            try? await Task.sleep(for:.milliseconds(33))
        }
    }
}
@main struct ReachFlowPreviewApp: App {
    @State private var driver = PreviewDriver()
    var body: some SwiftUI.Scene {
        WindowGroup(id:"reach-preview") {
            ContentView().environment(driver.session).environment(driver.measurement)
                .environment(\.reachMissingInstructionMedia, driver.missingMedia)
                .ornament(attachmentAnchor: .scene(.top), contentAlignment: .bottom) {
                    VStack(alignment:.leading,spacing:4) {
                        Text("QA · 합성 손/머리 입력 · 실측 아님 · Unity 플레이어 미포함").font(.headline).foregroundStyle(.yellow)
                        Text(driver.status).font(.caption.monospaced())
                    }.padding(14).frame(maxWidth:.infinity,alignment:.leading).background(.black.opacity(0.85))
                }
                .modifier(PreviewReentryBridge(driver: driver))
                .task { driver.activate() }
        }
        .windowStyle(.plain)
        .windowResizability(.contentSize)
        .defaultSize(width:880,height:750)
        // A transparent QA space satisfies the original ContentView open/close action.
        // This does NOT demonstrate production hand tracking in a Window-only app.
        ImmersiveSpace(id:"CompositorSpace") {
            if PreviewConfiguration.nativeSpatial {NativeReachSpace(driver:driver)}
            else {RealityView { _ in }}
        }
            .immersionStyle(selection:.constant(.mixed),in:.mixed)
    }
}

// The isolated measurement QA target intentionally has no Unity gameplay space.
@MainActor final class DevelopmentSessionRecovery {
    static let shared = DevelopmentSessionRecovery()
    var suspended = false
    func recoverToTitle() async {}
    func waitForUnityCleanup() async -> Bool { true }
}

@MainActor func openClimbingGame(result: ReachWorkspaceResult?, openSpace: OpenImmersiveSpaceAction,
    dismissSpace: DismissImmersiveSpaceAction, didDismiss: (() -> Void)? = nil, progress: (String) -> Void = { _ in }) async -> String? {
    "Unity 게임은 이 측정 전용 QA 앱에서 실행하지 않습니다."
}

private struct PreviewReentryBridge: ViewModifier {
    let driver: PreviewDriver
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    func body(content: Content) -> some View {
        content.onAppear { driver.closeSpaceForReentry = { await dismissSpace() } }
    }
}
