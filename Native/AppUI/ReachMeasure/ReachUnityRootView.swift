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
    var gamePreparationMessage: String?

    func beginNewMeasurement() {
        // A title action starts a fresh attempt, rather than reopening an old result
        // or failure. reset preserves pending/failed saves for the recovery UI.
        ReachUnityCoordinator.shared.measurement.reset(prepareNewEntry: false)
        resumesMeasurement = true
    }
}

@MainActor struct ReachUnityRootView: View {
    var onReturnToTitle: (() -> Void)? = nil
    private let coordinator = ReachUnityCoordinator.shared
    @Environment(\.openImmersiveSpace) private var openSpace
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openWindow) private var openWindow
    var body: some View {
        ContentView(onReturnToTitle: onReturnToTitle, onRetryGame: { coordinator.retryGame() })
            .environment(coordinator.session).environment(coordinator.measurement).preferredColorScheme(.dark)
            .onAppear {
                coordinator.activate(dismiss: { await dismissSpace() },
                    hideWindow: { dismissWindow(id: "rehab-settings") },
                    showWindow: {
                        // Measurement exports always register the typed settings
                        // window.  This no longer depends on a development-launcher
                        // plist switch, so Release resumes the same measured flow.
                        openWindow(id: "rehab-settings", value: "rehab-settings")
                    }, openGame: { result, didDismiss, beforeOpeningSpace, progress in
                        await openClimbingGame(result: result, openSpace: openSpace,
                                               dismissSpace: dismissSpace, didDismiss: didDismiss,
                                               beforeOpeningSpace: beforeOpeningSpace, progress: progress)
                    })
            }
            .safeAreaInset(edge: .top) {
                if let onReturnToTitle, coordinator.session.phase != .welcome && coordinator.session.phase != .setup, coordinator.session.phase != .completed, !coordinator.session.spaceIsOpen && !coordinator.session.isOpening {
                    Button(DynoLanguage.localized("타이틀로")) { onReturnToTitle() }.padding(8)
                }
            }
    }
}

// Own the run loop independently of the ordinary SwiftUI window, just as the original
// immersive MeasurementSpace did. Moving/closing a control window must not freeze sensors.
@MainActor private final class ReachUnityCoordinator {
    static let shared = ReachUnityCoordinator()
    let session = ReachSession()
    private let instructionRenderer = ReachBallInstructionRenderer()
    lazy var measurement = ReachMeasurementCoordinator(session:session)
    private var lifecycle: Task<Void,Never>?
    private var runner: Task<Void,Never>?
    private var dismiss: (() async -> Void)?
    private var hideWindow: (() -> Void)?
    private var showWindow: (() -> Void)?
    typealias GameEntry = (ReachWorkspaceResult, @escaping () -> Void, @escaping () async -> Bool,
                           @escaping (String) -> Void) async -> String?
    private var openGame: GameEntry?
    private var handoffAttempt: String?
    private var spokenAttempt: String?
    private var completedCue = -1
    private var terminalHandled = false
    private var publishedReview: (key: String, selection: Int)?
    private var presentationID: Int64 = 0
    private var presentationAttempt: String?
    private var sawSystemSpace = false
    private var systemSpaceDisconnectedSince: CFTimeInterval?
    func activate(dismiss: @escaping () async -> Void, hideWindow: @escaping () -> Void, showWindow: @escaping () -> Void,
                  openGame: @escaping GameEntry) {
        self.dismiss = dismiss
        self.hideWindow = hideWindow; self.showWindow = showWindow
        self.openGame = openGame
        if !session.spaceIsOpen { ReachMeasurementImmersion.setMeasuring(false) }
        if session.mainWindowHidden { hideWindow() }
        guard lifecycle == nil else { return }
        session.narrationFinished = { [weak self] cue in
            guard let self, let attempt = session.presentationAttemptID, spokenAttempt == attempt else { return false }
            return completedCue >= cue
        }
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
                    // Keep Unity narration completion in sync with the current
                    // measurement attempt.  It is a presentation signal only:
                    // transient provider restarts must not close the space.
                    let fresh = now-received >= 0 && now-received < 0.25
                    spokenAttempt = fresh ? frame?.narrationAttempt : nil
                    completedCue = fresh ? frame?.completedCue ?? -1 : -1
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
                            if !ReachPathReview.shared.inOriginalSpace && measurement.completedBilateralResult == nil {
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
                // Dismiss the transparent control window once Unity has presented
                // this attempt's ball and instruction image with valid spatial tracking.
                publishDisplay()
                if let result = measurement.completedBilateralResult, measurement.automaticGameLaunchError == nil {
                    if ReachMeasurementWindowRoute.shared.gamePreparationMessage == nil && !session.mainWindowHidden {
                        session.mainWindowHidden = true
                        self.hideWindow?()
                    }
                    beginResultHandoff(result)
                } else if measurement.protocolStage == .affected && session.spatialGuidanceRequested && session.active && !session.mainWindowHidden && ReachUnityTransport.presentationIsReady(presentationID) {
                    ReachMeasurementWindowRoute.shared.resumesMeasurement = true
                    session.mainWindowHidden = true
                    self.hideWindow?()
                } else if session.mainWindowHidden && (!session.active || !session.spaceIsOpen) {
                    session.mainWindowHidden = false
                    ReachMeasurementWindowRoute.shared.resumesMeasurement = true
                    self.showWindow?()
                }
                ReachDeviceDiagnostics.heartbeat(session: session)
                try? await Task.sleep(for: .milliseconds(33))
            }
        }
    }
    func retryGame() {
        guard measurement.automaticGameLaunchError != nil, let result = measurement.completedBilateralResult else { return }
        measurement.automaticGameLaunchError = nil
        handoffAttempt = nil
        beginResultHandoff(result, announceGame: false)
    }

    private func beginResultHandoff(_ result: ReachWorkspaceResult, announceGame: Bool = true) {
        guard handoffAttempt != result.attemptID, let openGame else { return }
        handoffAttempt = result.attemptID
        let requiresSpace = session.spaceIsOpen
        let startsGame = DYNOAppCapabilities.supportsMeasuredGame && !result.isSynthetic
        let reviewDuration: Duration = startsGame ? .zero : .seconds(10)
        Task {
            let clock = ContinuousClock()
            var elapsed: Duration = .zero
            var previousActiveTick: ContinuousClock.Instant?
            defer {
                if !startsGame { ReachGuidanceVoice.shared.stopResultCue() }
            }
            while true {
                guard measurement.completedBilateralResult?.attemptID == result.attemptID else { return }
                let appActive = UIApplication.shared.applicationState == .active
                if appActive && requiresSpace && !session.spaceIsOpen {
                    if startsGame {
                        measurement.automaticGameLaunchError = DynoLanguage.localized("게임 공간 열기를 취소했어요. 다시 시작할 수 있어요.")
                    } else {
                        finishResultHandoff()
                        showWindow?()
                    }
                    return
                }
                if appActive {
                    let now = clock.now
                    if let previousActiveTick {
                        elapsed += previousActiveTick.duration(to: now)
                    } else if !startsGame || announceGame {
                        ReachGuidanceVoice.shared.resultPresented(attemptID: result.attemptID, startsGame: startsGame)
                    }
                    previousActiveTick = clock.now
                    if elapsed >= reviewDuration { break }
                } else {
                    previousActiveTick = nil
                }
                do { try await clock.sleep(for: .milliseconds(50)) } catch { return }
            }

            if startsGame {
                if let error = await openGame(result, { self.closeMeasurementPresentation() }, {
                    var switchAfter: ContinuousClock.Instant?
                    while self.measurement.completedBilateralResult?.attemptID == result.attemptID &&
                        (!requiresSpace || self.session.spaceIsOpen) {
                        if UIApplication.shared.applicationState == .active {
                            if !announceGame { return !Task.isCancelled }
                            if !ReachGuidanceVoice.shared.isPlayingGameEntryCue(attemptID: result.attemptID) {
                                let now = clock.now
                                let deadline = switchAfter ?? now.advanced(by: .seconds(3))
                                switchAfter = deadline
                                if now >= deadline { return !Task.isCancelled }
                            }
                        }
                        do { try await clock.sleep(for: .milliseconds(50)) } catch { return false }
                    }
                    return false
                }, { message in
                    self.showGamePreparation(message, attemptID: result.attemptID)
                }) {
                    guard measurement.completedBilateralResult?.attemptID == result.attemptID else { return }
                    ReachGuidanceVoice.shared.stopResultCue()
                    if session.spaceIsOpen { await dismiss?() }
                    closeMeasurementPresentation()
                    measurement.automaticGameLaunchError = error
                    ReachMeasurementWindowRoute.shared.gamePreparationMessage = nil
                    return
                }
            } else {
                if session.spaceIsOpen { await dismiss?() }
                closeMeasurementPresentation()
            }
            finishResultHandoff()
        }
    }

    private func showGamePreparation(_ message: String, attemptID: String) {
        guard measurement.completedBilateralResult?.attemptID == attemptID else { return }
        let route = ReachMeasurementWindowRoute.shared
        route.gamePreparationMessage = message
        if session.mainWindowHidden {
            session.mainWindowHidden = false
            showWindow?()
        }
    }

    private func closeMeasurementPresentation() {
        ReachPathReview.shared.leaveSpace()
        session.spaceIsOpen = false
        publishDisplay()
    }

    private func finishResultHandoff() {
        let route = ReachMeasurementWindowRoute.shared
        if route.gamePreparationMessage != nil {
            hideWindow?()
            route.gamePreparationMessage = nil
        }
        session.mainWindowHidden = false
        measurement.reset(prepareNewEntry: false)
        route.resumesMeasurement = false
    }

    private struct ReviewFrame: Encodable {
        let hasResultReview = true
        let resultReview: ReachPalmPathResult
        let resultSelection: Int
        let demo: Bool
    }
    private var sentClosedSpaceDisplay = false

    private func publishDisplay() {
        if !session.spaceIsOpen {
            guard !sentClosedSpaceDisplay else { return }
            publishedReview = nil
            presentationID = 0
            presentationAttempt = nil
            if let empty = try? JSONEncoder().encode(UnityDisplayFrame()) {
                ReachUnityTransport.render(empty)
                sentClosedSpaceDisplay = true
            }
            return
        }
        sentClosedSpaceDisplay = false
        let review = ReachPathReview.shared
        if session.spaceIsOpen, review.inOriginalSpace, let paths = review.result {
            if publishedReview?.key != paths.key || publishedReview?.selection != review.selection {
                let packet = ReviewFrame(resultReview: paths, resultSelection: review.selection, demo: session.isDemo)
                if let data = try? JSONEncoder().encode(packet) {
                    ReachUnityTransport.render(data)
                    publishedReview = (paths.key, review.selection)
                    review.markRenderedInOriginalSpace()
                }
            }
            return
        }
        publishedReview = nil
        var packet = ReachVisualizationState.shared.frame(
            session: session,
            includeSpatialProgress: measurement.protocolStage == .affected && !measurement.isViewingSavedRecord,
            previewFirstBall: measurement.protocolStage == .recognitionComplete && measurement.bilateralReachCaptured
        )
        if session.spatialGuidanceRequested && session.active && session.spaceIsOpen {
            if presentationID == 0 || presentationAttempt != session.presentationAttemptID {
                presentationID = ReachUnityTransport.beginPresentation()
                presentationAttempt = session.presentationAttemptID
            }
            packet.presentationID = presentationID
        } else {
            presentationID = 0
            presentationAttempt = nil
        }
        if let state = packet.spatialProgress {
            packet.spatialProgress?.panelRevision = instructionRenderer.revision(for: state)
        }
        if let data = try? JSONEncoder().encode(packet) { ReachUnityTransport.render(data) }
    }
}
