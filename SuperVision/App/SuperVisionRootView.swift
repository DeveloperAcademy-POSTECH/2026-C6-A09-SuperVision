//
//  SuperVisionRootView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import UIKit
#if DEBUG
import Spatial
#endif

struct SuperVisionRootView: View {
    @Bindable var store: ClinicalStore
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.scenePhase) private var scenePhase
    @State private var windowInstance = UUID()
    @Environment(\.openImmersiveSpace) private var openImmersiveSpace
    @Environment(\.dismissImmersiveSpace) private var dismissImmersiveSpace
    @State private var openedSpatialSpace: String?
    @State private var changingSpatialSpace = false

    var body: some View {
        screen
            .frame(width: panelSize.width, height: panelSize.height)
            .background {
                MainWindowAnchor { scene in
                    MainWindowRegistry.shared.attach(scene, owner: windowInstance, store: store)
                }.frame(width: 0, height: 0).allowsHitTesting(false)
            }
            #if DEBUG
            .patientWindowProtection(id: "main", store: store)
            #endif
            .onAppear {
                store.mainWindowOwner = windowInstance
                store.mainWindowVisible = true
                syncAuxiliaryWindows()
                #if DEBUG
                if store.debugVisible { openWindow(id: "debug", value: "debug") } else { dismissWindow(id: "debug") }
                #endif
            }
            .onDisappear {
                guard store.mainWindowOwner == windowInstance else { return }
                store.mainWindowOwner = nil
                store.mainWindowClosed(); store.replay.closeLifeSize(); dismissWindow(id: "feedback")
                #if DEBUG
                // Keep the independent debug window available as a recovery surface.
                if store.debugVisible { openWindow(id: "debug", value: "debug") }
                #endif
            }
            .onChange(of: store.screen) { _, screen in
                if screen != .result { store.replay.closeLifeSize() }
            }
            .onChange(of: store.phase) { _, _ in syncAuxiliaryWindows() }
            .onChange(of: scenePhase) { _, phase in
                if phase == .background { store.suspendLiveTracking() }
            }
            .onChange(of: store.feedback) { _, _ in syncAuxiliaryWindows() }
            .onChange(of:store.replay.lifeSizeOpen) { _, _ in store.replayVisibilityChanged() }
            .onChange(of:store.desiredSpatialSpace, initial:true) { _, _ in
                Task { await syncSpatialSpace() }
            }
            #if DEBUG
            .onChange(of: store.patientSpaceOpen) { _, open in
                if !open && openedSpatialSpace == "dummy-patient" { openedSpatialSpace = nil }
                syncAuxiliaryWindows()
            }
            .onChange(of: store.debugVisible) { _, visible in
                if visible { openWindow(id: "debug", value: "debug") } else { dismissWindow(id: "debug") }
            }
            .ornament(visibility: .visible, attachmentAnchor: .scene(.bottom), contentAlignment: .top) {
                HStack(spacing: 20) {
                    Button(L("디버그 모드"), systemImage: "slider.horizontal.3") { store.debugVisible.toggle() }
                        .accessibilityLabel(L("디버그 창 열기·닫기")).accessibilityIdentifier("debugPanelToggle")
                }.font(AppStyle.medium(18)).buttonStyle(.bordered).controlSize(.large).padding(12).glassBackgroundEffect()
            }
            #endif
            .alert(L("확인해주세요"), isPresented: Binding(get: { store.errorMessage != nil }, set: { if !$0 { store.errorMessage = nil } })) {
                Button(L("확인")) { store.errorMessage = nil }
            } message: { Text(T(store.errorMessage ?? "")) }
    }
    @MainActor private func syncSpatialSpace() async {
        guard !changingSpatialSpace else { return }
        changingSpatialSpace = true
        defer { changingSpatialSpace = false }
        while openedSpatialSpace != store.desiredSpatialSpace {
            if openedSpatialSpace != nil {
                store.spatialTransitioning = true
                await dismissImmersiveSpace()
                openedSpatialSpace = nil
                store.spatialTransitioning = false
            }
            guard let wanted = store.desiredSpatialSpace else { return }
            #if DEBUG
            if wanted == "dummy-patient", store.patientSpaceOpen {
                openedSpatialSpace = wanted; return
            }
            store.patientSpaceOpening = wanted == "dummy-patient"
            #endif
            let result = await openImmersiveSpace(id:wanted)
            #if DEBUG
            store.patientSpaceOpening = false
            #endif
            switch result {
            case .opened: openedSpatialSpace = wanted
            case .userCancelled, .error:
                if wanted == "patient-tracking" && store.wantsLivePatientSpace { store.liveSpaceOpenFailed() }
                store.replay.closeLifeSize()
                #if DEBUG
                if !store.patientSpaceOpen {
                    store.patientSpaceSuppressed = true
                    store.simulation.trackingStatus = "공간 열기 취소·실패 · 디버그에서 다시 열기"
                } else { openedSpatialSpace = "dummy-patient" }
                #endif
                return
            @unknown default: store.replay.closeLifeSize(); return
            }
        }
    }
    private func syncAuxiliaryWindows() {
        #if DEBUG
        if store.debugVisible { openWindow(id: "debug", value: "debug") } else { dismissWindow(id: "debug") }
        #endif
        if store.phase == .recording { openWindow(id: "record", value: "record") } else { dismissWindow(id: "record") }
        if store.canEditMeasurement && store.feedback != .normal { openWindow(id: "feedback", value: "feedback") } else { dismissWindow(id: "feedback") }
    }
    private var panelSize: CGSize { ClinicalMainPanel.size(store: store) }
    private var screen: some View { ClinicalMainPanel(store: store) }

}

/// A window group can retain a backgrounded launch scene when another one is recovered.
/// Close the prior main scene after its replacement attaches; auxiliary windows are unaffected.
@MainActor private final class MainWindowRegistry {
    static let shared = MainWindowRegistry()
    private weak var mainScene: UIWindowScene?
    func attach(_ scene: UIWindowScene, owner: UUID, store: ClinicalStore) {
        guard mainScene !== scene else { return }
        let previous = mainScene
        mainScene = scene
        store.mainWindowOwner = owner
        store.mainWindowVisible = true
        if let previous {
            let request = UISceneSessionActivationRequest(session: scene.session)
            UIApplication.shared.activateSceneSession(for: request)
            Task { @MainActor in
                for _ in 0..<20 {
                    guard self.mainScene === scene else { return }
                    if scene.activationState == .foregroundActive {
                        UIApplication.shared.requestSceneSessionDestruction(previous.session, options: nil)
                        return
                    }
                    try? await Task.sleep(for: .milliseconds(100))
                }
            }
        }
    }
}

private struct MainWindowAnchor: UIViewRepresentable {
    var onAttach: (UIWindowScene) -> Void
    func makeUIView(context: Context) -> AnchorView {
        let view = AnchorView(); view.isUserInteractionEnabled = false; view.onAttach = onAttach
        return view
    }
    func updateUIView(_ view: AnchorView, context: Context) {
        view.onAttach = onAttach; view.attachIfNeeded()
    }
    final class AnchorView: UIView {
        var onAttach: ((UIWindowScene) -> Void)?
        private var attachedSession: String?
        override func didMoveToWindow() { super.didMoveToWindow(); attachIfNeeded() }
        func attachIfNeeded() {
            guard let scene = window?.windowScene, attachedSession != scene.session.persistentIdentifier else { return }
            attachedSession = scene.session.persistentIdentifier
            onAttach?(scene)
        }
    }
}

/// Clinical screens always stay in an independently movable system window.
struct ClinicalMainPanel: View {
    var store: ClinicalStore
    static func size(store: ClinicalStore) -> CGSize {
        switch store.screen {
        case .home: return CGSize(width: 300, height: 240)
        case .patients, .addPatient, .patient: return CGSize(width: 840, height: 660)
        case .measurement:
            let controlsVisible = [.ready, .running, .stopped, .recording].contains(store.phase)
            return CGSize(width: 460, height: controlsVisible ? (store.requiresPostureCalibration ? 870 : 650) : 430)
        case .result: return CGSize(width: 840, height: 800)
        }
    }
    @ViewBuilder var body: some View {
        switch store.screen {
        case .home:
            Button(L("슈퍼비전")) { store.openPatients() }.primaryAction().accessibilityIdentifier("launchSuperVision")
        case .patients: PatientListView(store: store, onAdd: { store.openAddPatient() }).whitePanel()
        case .addPatient: AddPatientView(store: store).whitePanel()
        case .patient: PatientDetailView(store: store).whitePanel()
        case .measurement: MeasurementView(store: store)
        case .result:
            if let session = store.selectedSession { MeasurementResultView(store: store, session: session).whitePanel() }
        }
    }
}

#if DEBUG
/// Uses the shared world reference introduced in visionOS 26, rather than treating
/// a window's local/global layout points as immersive-space meters. Window chrome
/// remains owned by the system; only app content fades and remains interactive.
private struct PatientWindowProtection: ViewModifier {
    let id: String
    let store: ClinicalStore
    func body(content: Content) -> some View {
        if #available(visionOS 26.0, *) {
            content
                .onGeometryChange3D(for: [SIMD3<Float>]?.self) { proxy in
                    let space = proxy.coordinateSpace3D()
                    let size = proxy.size
                    let corners = [Point3D(x: 0, y: 0, z: 0), Point3D(x: size.width, y: 0, z: 0),
                                   Point3D(x: 0, y: size.height, z: 0), Point3D(x: size.width, y: size.height, z: 0)]
                    guard let world = try? corners.map({ try space.convert(value: $0, to: .worldReference) }) else { return nil }
                    let points = world.map { SIMD3<Float>(Float($0.x), Float($0.y), Float($0.z)) }
                    return points.allSatisfy { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite } ? points : nil
                } action: { points in
                    store.simulation.windowCorners[id] = points
                    if points == nil {
                        store.simulation.windowOpacity.removeValue(forKey: id)
                        if id == "main" { store.simulation.measurementPanelOpacity = 1 }
                    }
                }
                .opacity(store.simulation.windowOpacity[id, default: 1])
                .onDisappear {
                    store.simulation.windowCorners.removeValue(forKey: id)
                    store.simulation.windowOpacity.removeValue(forKey: id)
                }
        } else { content }
    }
}
#endif
extension View {
    @ViewBuilder func patientWindowProtection(id: String, store: ClinicalStore) -> some View {
        #if DEBUG
        modifier(PatientWindowProtection(id: id, store: store))
        #else
        self
        #endif
    }
}
