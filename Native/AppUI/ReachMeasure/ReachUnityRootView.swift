import SwiftUI
import UIKit
import UnityFramework
import QuartzCore
import Observation

// Process-local route survives closing the control Window, without restoring stale
// measurement state on the next application launch.
@MainActor @Observable final class ReachMeasurementWindowRoute {
    static let shared = ReachMeasurementWindowRoute()
    var resumesMeasurement = false
}

@MainActor struct ReachUnityRootView: View {
    var onReturnToTitle: (() -> Void)? = nil
    private let coordinator = ReachUnityCoordinator.shared
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openWindow) private var openWindow
    var body: some View {
        ContentView().environment(coordinator.session).environment(coordinator.measurement).preferredColorScheme(.dark)
            .onAppear {
                coordinator.activate(dismiss: { await dismissSpace() },
                    hideWindow: { dismissWindow(id: "rehab-settings") },
                    showWindow: {
                        if Bundle.main.object(forInfoDictionaryKey: "DevelopmentLauncher") as? Bool == true {
                            openWindow(id: "rehab-settings", value: "rehab-settings")
                        } else {
                            openWindow(id: "rehab-settings")
                        }
                    })
            }
            .safeAreaInset(edge: .top) {
                if let onReturnToTitle, coordinator.session.phase != .welcome && coordinator.session.phase != .setup, coordinator.session.phase != .completed, !coordinator.session.spaceIsOpen && !coordinator.session.isOpening {
                    Button("타이틀로") { onReturnToTitle() }.padding(8)
                }
            }
    }
}

// Own the run loop independently of the ordinary SwiftUI window, just as the original
// immersive MeasurementSpace did. Moving/closing a control window must not freeze sensors.
@MainActor private final class ReachUnityCoordinator {
    static let shared = ReachUnityCoordinator()
    let session = ReachSession()
    lazy var measurement = ReachMeasurementCoordinator(session:session)
    private var lifecycle: Task<Void,Never>?
    private var runner: Task<Void,Never>?
    private var dismiss: (() async -> Void)?
    private var hideWindow: (() -> Void)?
    private var showWindow: (() -> Void)?
    private let guidanceVoice = ReachGuidanceVoice.shared
    private var terminalHandled = false
    private var publishedReview: (key: String, selection: Int)?
    private var sawSystemSpace = false
    private var systemSpaceDisconnectedSince: CFTimeInterval?
    func activate(dismiss: @escaping () async -> Void, hideWindow: @escaping () -> Void, showWindow: @escaping () -> Void) {
        self.dismiss = dismiss
        self.hideWindow = hideWindow; self.showWindow = showWindow
        if !session.spaceIsOpen { ReachMeasurementImmersion.setMeasuring(false) }
        if session.mainWindowHidden && session.active { hideWindow() }
        guard lifecycle == nil else { return }
        guidanceVoice.bind(to: session, attemptID: { [weak self] in self?.measurement.record?.attemptID })
        lifecycle = Task {
            while !Task.isCancelled {
                if session.active { terminalHandled = false }
                if session.spaceIsOpen {
                    if measurement.needsRunnerRestart {
                        runner?.cancel(); if let runner { await runner.value }; runner = nil
                        measurement.needsRunnerRestart = false
                    }
                    let (data, received) = ReachUnityTransport.readSensors()
                    let frame = try? JSONDecoder().decode(UnitySensorFrame.self,from: data)
                    let now = CACurrentMediaTime()
                    measurement.observeHands(frame.map { HandTrackingService.observations(frame:$0,received:received,now:now) } ?? [:], now:now, head:frame.flatMap { $0.headValid ? unityMatrix($0.head) : nil })
                    // A provider can briefly restart while visionOS changes spaces.
                    // That is not a closed measurement session.  Only a sustained
                    // UIKit immersive-scene disconnect closes the measurement.
                    let systemSpaceConnected = UIApplication.shared.connectedScenes.contains {
                        $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" && $0.activationState != .unattached
                    }
                    if systemSpaceConnected {
                        sawSystemSpace = true
                        systemSpaceDisconnectedSince = nil
                    } else if sawSystemSpace && !session.isOpening {
                        if systemSpaceDisconnectedSince == nil { systemSpaceDisconnectedSince = now }
                        if let disconnectedAt = systemSpaceDisconnectedSince, now - disconnectedAt >= 0.75 {
                            session.spaceClosed()
                        }
                    }
                    // Keep the sensor loop independent from lifecycle observation.
                    // Otherwise a connected immersive scene prevents hand ticks.
                    if session.active && runner == nil {
                        runner = Task { await session.run() }
                    }
                    if !terminalHandled && (session.phase == .completed || session.phase == .failed) {
                        terminalHandled = true
                        publishDisplay() // Clear movement visuals before awaiting final persistence.
                        runner?.cancel()
                        if let runner { await runner.value }; runner = nil
                        let completion = await measurement.completeArmOrSession()
                        switch completion {
                        case .success(true): terminalHandled = false
                        case .success(false), .failure:
                            if case .success(false) = completion, session.spaceIsOpen, !measurement.isViewingSavedRecord,
                               measurement.savedRecordCommitVerified, let raw = measurement.record, let result = measurement.result,
                               let savedFrame = raw.frame, savedFrame.id == session.frameID,
                               savedFrame.worldEpochID == measurement.currentWorldEpochID {
                                ReachPathReview.shared.prepare(record: raw, result: result, inOriginalSpace: true)
                            }
                            // A failure is already exposed to the UI; retain the snapshot for retry.
                            if session.mainWindowHidden {
                                ReachMeasurementWindowRoute.shared.resumesMeasurement = true
                                session.mainWindowHidden = false
                                self.showWindow?()
                            }
                            if !ReachPathReview.shared.inOriginalSpace {
                                await self.dismiss?(); session.spaceIsOpen = false
                            }
                        }
                    }
                }
                if !session.spaceIsOpen {
                    if ReachPathReview.shared.inOriginalSpace { ReachPathReview.shared.leaveSpace() }
                    runner?.cancel()
                    if let runner { await runner.value }
                    runner = nil; sawSystemSpace = false; systemSpaceDisconnectedSince = nil
                    if !session.isOpening { ReachMeasurementImmersion.setMeasuring(false) }
                }
                // Hide as soon as the first Start opens spatial preparation. Keep the
                // Window closed through subsequent preparation/tracking gaps.
                if session.usesBallGuidance && measurement.protocolStage == .affected && session.spatialGuidanceRequested && session.active && !session.mainWindowHidden {
                    ReachMeasurementWindowRoute.shared.resumesMeasurement = true
                    session.mainWindowHidden = true
                    self.hideWindow?()
                } else if session.mainWindowHidden && (!session.active || !session.spaceIsOpen) {
                    session.mainWindowHidden = false
                    ReachMeasurementWindowRoute.shared.resumesMeasurement = true
                    self.showWindow?()
                }
                ReachDeviceDiagnostics.heartbeat(session: session)
                publishDisplay()
                try? await Task.sleep(for: .milliseconds(33))
            }
        }
    }
    private struct ReviewFrame: Encodable {
        let hasResultReview = true
        let resultReview: ReachPalmPathResult
        let resultSelection: Int
        let demo: Bool
    }
    private func publishDisplay() {
        let review = ReachPathReview.shared
        if session.spaceIsOpen, review.inOriginalSpace, let paths = review.result {
            if publishedReview?.key != paths.key || publishedReview?.selection != review.selection {
                let packet = ReviewFrame(resultReview: paths, resultSelection: review.selection, demo: session.isDemo)
                if let data = try? JSONEncoder().encode(packet) {
                    ReachUnityTransport.render(data)
                    publishedReview = (paths.key, review.selection)
                }
            }
            return
        }
        publishedReview = nil
        let packet = ReachVisualizationState.shared.frame(session: session, includeSpatialProgress:measurement.protocolStage == .affected && !measurement.isViewingSavedRecord)
        let interrupted = session.phase == .failed || (session.phase == .completed && session.report?.completed != true)
        let liveAttempt = measurement.protocolStage == .affected && !measurement.isViewingSavedRecord && !interrupted
        guidanceVoice.update(packet.spatialProgress, attemptID: liveAttempt ? measurement.record?.attemptID : nil)
        if let data = try? JSONEncoder().encode(packet) { ReachUnityTransport.render(data) }
    }
}
