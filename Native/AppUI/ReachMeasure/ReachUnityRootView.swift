import SwiftUI
import UIKit
import UnityFramework
import QuartzCore

@MainActor struct ReachUnityRootView: View {
    var onReturnToTitle: (() -> Void)? = nil
    private let coordinator = ReachUnityCoordinator.shared
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    var body: some View {
        ContentView().environment(coordinator.session).environment(coordinator.measurement).preferredColorScheme(.dark)
            .onAppear { coordinator.activate { await dismissSpace() } }
            .safeAreaInset(edge: .top) {
                if let onReturnToTitle, !coordinator.session.spaceIsOpen && !coordinator.session.isOpening {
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
    private var sawSpace = false
    private var sawSystemSpace = false
    func activate(dismiss: @escaping () async -> Void) {
        self.dismiss = dismiss
        if !session.spaceIsOpen { ReachMeasurementImmersion.setMeasuring(false) }
        guard lifecycle == nil else { return }
        lifecycle = Task {
            while !Task.isCancelled {
                if session.spaceIsOpen {
                    if measurement.needsRunnerRestart {
                        runner?.cancel(); if let runner { await runner.value }; runner = nil
                        measurement.needsRunnerRestart = false
                    }
                    let (data, received) = ReachUnityTransport.readSensors()
                    let frame = try? JSONDecoder().decode(UnitySensorFrame.self,from: data)
                    let now = CACurrentMediaTime()
                    measurement.observeHands(frame.map { HandTrackingService.observations(frame:$0,received:received,now:now) } ?? [:], now:now, head:frame.flatMap { $0.headValid ? unityMatrix($0.head) : nil })
                    let fresh = now-received >= 0 && now-received < 0.25
                    let ready = fresh && frame?.immersiveReady == true
                    if ready { sawSpace = true }
                    // Unity can stop sending frames when the system closes its space.
                    // Use UIKit's real connected scene lifecycle, not frame age, to end it.
                    let systemSpaceConnected = UIApplication.shared.connectedScenes.contains {
                        $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" && $0.activationState != .unattached
                    }
                    if systemSpaceConnected { sawSystemSpace = true }
                    if sawSystemSpace && !systemSpaceConnected && !session.isOpening {
                        session.spaceClosed()
                    } else if sawSpace && fresh && frame?.immersiveReady == false && !session.isOpening {
                        session.spaceClosed()
                    } else if session.active && runner == nil {
                        runner = Task { await session.run() }
                    }
                    if session.phase == .completed || session.phase == .failed {
                        publishDisplay() // Clear movement visuals before awaiting final persistence.
                        runner?.cancel()
                        if let runner { await runner.value }; runner = nil
                        let completion = await measurement.completeArmOrSession()
                        switch completion {
                        case .success(true): break // Next arm uses the same frozen reference.
                        case .success(false), .failure:
                            // A failure is already exposed to the UI; retain the snapshot for retry.
                            await self.dismiss?(); session.spaceIsOpen = false
                        }
                    }
                }
                if !session.spaceIsOpen {
                    runner?.cancel()
                    if let runner { await runner.value }
                    runner = nil; sawSpace = false; sawSystemSpace = false
                    if !session.isOpening { ReachMeasurementImmersion.setMeasuring(false) }
                }
                ReachDeviceDiagnostics.heartbeat(session: session)
                publishDisplay()
                try? await Task.sleep(for: .milliseconds(33))
            }
        }
    }
    private func publishDisplay() {
        let packet = ReachVisualizationState.shared.frame(session: session, includeSpatialProgress:measurement.protocolStage == .affected && !measurement.isViewingSavedRecord)
        if let data = try? JSONEncoder().encode(packet) { ReachUnityTransport.render(data) }
    }
}
