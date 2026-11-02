import SwiftUI
import UIKit
import UnityFramework
import QuartzCore

private struct UnityDisplayFrame: Encodable {
    var hasTarget: Bool; var hasPalm: Bool; var hasStart: Bool
    var target: UnityVector?; var palm: UnityVector?; var start: UnityVector?
    var radius: Float; var trail: [UnityVector]; var guides: [UnityVector]
    var route: Int; var demo: Bool
}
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
                    let fresh = CACurrentMediaTime()-received < 0.25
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
        let targetVisible = session.palmWorld != nil &&
            [.positioning,.calibrating,.checking,.spaceChecking,.movementPreview,.measuring,.returning].contains(session.phase)
        let route = session.currentRoute
        let current = session.samples.filter { $0.route == route }
        let trail = current.count > 120 ? (0..<120).map { current[$0*(current.count-1)/119] } : current
        let guidesVisible = !session.guideObstructed && !route.isThreePlane && !route.isRangeFinding &&
            session.sweeps.hasObservedRange && [.measuring,.returning].contains(session.phase)
        let packet = UnityDisplayFrame(hasTarget: targetVisible, hasPalm: session.palmWorld != nil,
            hasStart: [.movementPreview,.measuring].contains(session.phase) && session.movementStartWorld != nil, target: targetVisible ? UnityVector(session.targetWorld) : nil,
            palm: session.palmWorld.map(UnityVector.init),
            start: [.movementPreview,.measuring].contains(session.phase) ? session.movementStartWorld.map(UnityVector.init) : nil,
            radius: session.movementReturnRadius,
            trail: session.active ? trail.map { UnityVector(session.worldPosition($0.position.vector)) } : [],
            guides: guidesVisible ? (0..<48).map { UnityVector(session.worldPosition(route.offset(progress: Float($0)/47,hand:session.hand,sweeps:session.sweeps))) } : [],
            route: session.routeIndex,demo: session.isDemo)
        if let data = try? JSONEncoder().encode(packet) { ReachUnityTransport.render(data) }
    }
}
