//
//  PatientSpaceView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

#if DEBUG
import SwiftUI
import RealityKit
import ARKit
import QuartzCore
import Spatial

struct PatientSpaceView: View {
    var store: ClinicalStore
    @State private var scene = DummyPatientScene()
    @Environment(\.dismissImmersiveSpace) private var dismissImmersiveSpace
    var body: some View {
        RealityView { content, attachments in
            content.add(scene.root)
            content.add(scene.headGuide.root)
            content.add(scene.skeleton.root)
            scene.attach(attachments, content: content)
        } update: { content, attachments in
            scene.attach(attachments, content: content)
        } attachments: {
            Attachment(id: "gear") {
                Button {
                    store.simulation.settingsExpanded.toggle()
                } label: {
                    Image(systemName: "gearshape.fill").font(.system(size: 25, weight: .medium))
                        .frame(width: 44, height: 44)
                }
                .buttonStyle(.bordered).buttonBorderShape(.circle).controlSize(.large)
                .padding(6).glassBackgroundEffect(in: .circle)
                .accessibilityLabel(L("3D 더미 설정 열기·닫기")).accessibilityIdentifier("dummySettingsToggle")
            }
            Attachment(id: "settings") {
                if store.simulation.settingsExpanded { DummyPatientControls(store: store) }
            }
        }
        .gesture(DragGesture(minimumDistance: 8).targetedToEntity(scene.patientTarget)
            .onChanged { value in
                let translation = value.convert(value.translation3D, from: .local, to: .scene)
                scene.drag(translation: translation, store: store)
            }
            .onEnded { _ in scene.endDrag(store: store) })
        .task { await scene.run(store: store) }
        .task(id: store.wantsPatientSpace) {
            if !store.wantsPatientSpace && !store.mainWindowVisible { await dismissImmersiveSpace() }
        }
        .onDisappear { scene.stop(); store.patientSpaceClosed() }
    }
}

struct DummyPatientControls: View {
    var store: ClinicalStore
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            HStack {
                Text(L("3D 더미 설정")).font(AppStyle.semibold(24))
                Spacer()
                Button {
                    store.simulation.settingsExpanded = false
                } label: { Image(systemName: "xmark").frame(width: 32, height: 32) }
                    .buttonBorderShape(.circle).frame(minWidth: 60, minHeight: 60)
                    .accessibilityLabel(L("더미 설정 닫기")).accessibilityIdentifier("closeDummySettings")
            }
            Text(L("더미를 핀치해서 이동하세요. 설정 변경 시 검사는 일시정지됩니다."))
                .font(AppStyle.regular(18)).foregroundStyle(AppStyle.muted)
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    Text(T(store.simulation.placementStatus)).font(AppStyle.caption)
                        .accessibilityIdentifier("dummyPlacementStatus")
                    Text(L("자세·행동")).font(AppStyle.semibold(20))
                    HStack(spacing: 20) {
                        Button(L("앉기")) { store.configureDummy { $0.setPose(standing: false) } }.accessibilityIdentifier("dummySit")
                        Button(L("서기")) { store.configureDummy { $0.setPose(standing: true) } }.accessibilityIdentifier("dummyStand")
                    }
                    LabeledContent(L("회전"), value: "\(Int(store.simulation.yawDegrees))°")
                    Slider(value: Binding(get: { store.simulation.yawDegrees }, set: { value in store.configureDummy { $0.yawDegrees = value } }), in: -90...90, step: 15)
                        .accessibilityLabel(L("더미 회전")).accessibilityIdentifier("dummyRotation")
                    Toggle(L("동작 미리보기"), isOn: Binding(get: { store.simulation.previewRepeating }, set: { value in store.configureDummy { $0.previewRepeating = value } }))
                        .accessibilityIdentifier("dummyPreview")
                    Text(L("미리보기만 반복합니다. 검사는 다섯 번째 기립에서 완료됩니다."))
                        .font(AppStyle.regular(18)).foregroundStyle(AppStyle.muted)
                    LabeledContent(L("동작 속도"), value: String(format: L("%.2f배"), store.simulation.speed))
                    Slider(value: Binding(get: { store.simulation.speed }, set: { value in store.configureDummy { $0.speed = value } }), in: 0.25...2, step: 0.25)
                        .accessibilityLabel(L("동작 속도")).accessibilityIdentifier("dummySpeed")
                    Toggle(L("인식 끊김 테스트"), isOn: Binding(get: { store.simulation.trackingInterrupted }, set: { store.setDummyTrackingInterrupted($0) }))
                        .accessibilityIdentifier("dummyTrackingInterrupted")
                    Text(store.simulation.trackingInterrupted ? L("인식 끊김 · 측정 재개 불가") : T(store.simulation.poseLabel))
                        .font(AppStyle.regular(18)).accessibilityIdentifier("dummyPoseStatus")
                    Button(L("인식 완료 테스트")) { store.simulation.recognize() }
                        .disabled(!store.canChangeRecognition || store.simulation.trackingInterrupted)
                        .accessibilityIdentifier("recognizeDummyPatient")
                    Divider()
                    Text(L("환자 자세 옵션")).font(AppStyle.semibold(20))
                    Text(T(store.simulation.postureValidationStatus)).font(AppStyle.caption)
                        .accessibilityIdentifier("dummyPostureStatus")
                    Text(L("좌우는 환자 기준입니다. 선택한 손으로 벤치를 짚습니다. 일어서면 손을 떼고, 앉을 때 다시 짚습니다."))
                        .font(AppStyle.caption).foregroundStyle(AppStyle.muted)
                    OptionPicker(title: "팔 지지", selection: Binding(get: { store.simulation.posture.armSupport }, set: { value in
                        store.configureDummy { $0.posture.armSupport = value }
                    }))
                    postureSlider(L("골반 좌우 기울기"), keyPath: \.pelvisTiltDegrees, range: -12...12, step: 1, unit: "°", id: "dummyPelvisTilt")
                    postureSlider(L("골반 회전"), keyPath: \.pelvisRotationDegrees, range: -20...20, step: 1, unit: "°", id: "dummyPelvisRotation")
                    postureSlider(L("좌우 체중 이동"), keyPath: \.weightShift, range: -0.08...0.08, step: 0.01, unit: "cm", id: "dummyWeightShift", multiplier: 100)
                    postureSlider(L("몸통 좌우 기울기"), keyPath: \.trunkLeanDegrees, range: -15...15, step: 1, unit: "°", id: "dummyTrunkLean")
                    Text(L("양수는 환자의 왼쪽 방향입니다.")).font(AppStyle.caption).foregroundStyle(AppStyle.muted)
                    Button(L("자세 옵션 초기화")) { store.configureDummy { $0.posture = DummyPosture() } }
                        .accessibilityIdentifier("resetDummyPosture")
                    Divider()
                    Text(T(store.simulation.windowProtectionStatus)).font(AppStyle.caption)
                        .accessibilityIdentifier("patientClearZoneStatus")
                    Text(L("측정 창 불투명도 \(Int(store.simulation.measurementPanelOpacity * 100))%"))
                        .font(AppStyle.caption).accessibilityIdentifier("measurementPanelOpacity")

                }.padding(.vertical, 8)
            }.frame(height: 450).accessibilityIdentifier("dummySettingsScroll")
            HStack {
                Button(L("디버그 모드"), systemImage: "slider.horizontal.3") {
                    store.debugVisible.toggle()
                    if store.debugVisible { openWindow(id: "debug", value: "debug") } else { dismissWindow(id: "debug") }
                }
                    .accessibilityIdentifier("spatialDebugToggle")
                if !store.mainWindowVisible {
                    Button(L("환자 명단 열기")) { store.openPatients(); openWindow(id: "main", value: "main") }
                        .accessibilityIdentifier("spatialRestoreMain")
                }
            }
        }.frame(width: 400).whitePanel()
    }
    private func postureSlider(_ title: String, keyPath: WritableKeyPath<DummyPosture, Double>, range: ClosedRange<Double>, step: Double, unit: String, id: String, multiplier: Double = 1) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            LabeledContent(title) {
                Text(String(format: "%+.0f%@", store.simulation.posture[keyPath: keyPath] * multiplier, unit))
                    .accessibilityIdentifier(id + "Value")
            }
            Slider(value: Binding(get: { store.simulation.posture[keyPath: keyPath] }, set: { value in
                store.configureDummy { $0.posture[keyPath: keyPath] = value }
            }), in: range, step: step).accessibilityLabel(title).accessibilityIdentifier(id)
        }
    }

}

/// All dimensions are in meters. The fixed feet and two-bone leg solver prevent sliding.
@MainActor final class DummyPatientScene {
    let root = Entity()
    private let person = Entity()
    private var session: SpatialTrackingRuntime?
    var panels: [String: Entity] = [:]
    let headGuide = PatientGuideRenderer()
    let skeleton = PoseSkeletonRenderer(overlay:true)
    private var basePosition = SIMD3<Float>(-1.15, 0, -3.2)
    private var placementRight = SIMD3<Float>(1, 0, 0)
    private var baseYaw: Float = 0
    private var lastHead = SIMD3<Float>(0, 1.6, 0)
    private var dragOrigin: SIMD3<Float>?
    private var panelOpacity: [String: Float] = [:]
    private var panelOverlaps: [String: Bool] = [:]
    var patientTarget: Entity { person }
    private var revision = -1
    init() {
        root.name = "debug-patient-space"
        root.position = [-1.15, 0, -3.2]
        root.addChild(person)
        let skin = SimpleMaterial(color: .init(red: 0.76, green: 0.60, blue: 0.46, alpha: 1), roughness: 0.8, isMetallic: false)
        let shirt = SimpleMaterial(color: .init(red: 0.18, green: 0.56, blue: 0.65, alpha: 1), roughness: 0.8, isMetallic: false)
        let pants = SimpleMaterial(color: .init(white: 0.24, alpha: 1), roughness: 0.8, isMetallic: false)
        for (name, radius, material) in [("thighL", Float(0.085), pants), ("thighR", 0.085, pants), ("shinL", 0.06, pants), ("shinR", 0.06, pants), ("upperL", 0.047, shirt), ("upperR", 0.047, shirt), ("foreL", 0.038, skin), ("foreR", 0.038, skin)] {
            let e = ModelEntity(mesh: .generateCylinder(height: 1, radius: radius), materials: [material]); e.name = name; person.addChild(e)
        }
        add("torso", mesh: .generateBox(size: [0.38, 0.46, 0.22], cornerRadius: 0.08), material: shirt)
        add("pelvis", mesh: .generateBox(size: [0.32, 0.18, 0.22], cornerRadius: 0.06), material: pants)
        add("neck", mesh: .generateCylinder(height: 0.12, radius: 0.045), material: skin)
        add("head", mesh: .generateSphere(radius: 0.12), material: skin)
        for side in ["L", "R"] {
            add("hand" + side, mesh: .generateSphere(radius: 0.05), material: skin)
            person.findEntity(named: "hand" + side)?.scale = [0.9, 0.4, 1.2]
            add("foot" + side, mesh: .generateBox(size: [0.13, 0.09, 0.27], cornerRadius: 0.035), material: pants)
        }
        // Small front-facing facial features make the body's facing direction clear.
        let eyes = SimpleMaterial(color: .black, isMetallic: false)
        for x: Float in [-0.042, 0.042] {
            let eye = ModelEntity(mesh: .generateSphere(radius: 0.012), materials: [eyes]); eye.position = [x, 0.025, 0.108]
            person.findEntity(named: "head")?.addChild(eye)
        }
        let benchMaterial = SimpleMaterial(color: .init(white: 0.48, alpha: 1), roughness: 0.8, isMetallic: false)
        let frameMaterial = SimpleMaterial(color: .init(white: 0.30, alpha: 1), roughness: 0.6, isMetallic: true)
        let seat = ModelEntity(mesh: .generateBox(size: DummyBenchGeometry.size, cornerRadius: 0.015), materials: [benchMaterial])
        seat.name = "support-bench"; seat.position = DummyBenchGeometry.center; root.addChild(seat)
        let legHeight = DummyBenchGeometry.top-DummyBenchGeometry.size.y
        for x: Float in [-0.45, 0.45] { for z: Float in [-0.49, -0.07] {
            let leg = ModelEntity(mesh: .generateCylinder(height: legHeight, radius: 0.025), materials: [frameMaterial])
            leg.position = [x, legHeight/2, z]; root.addChild(leg)
        }}
        person.name = "dummy-patient-target"
        person.components.set(CollisionComponent(shapes: [.generateBox(size: [0.65, 1.8, 0.85]).offsetBy(translation: [0, 0.95, 0])]))
        person.components.set(InputTargetComponent())
        // Hover on the rendered body's ancestor highlights the human, not an invisible hit box.
        person.components.set(HoverEffectComponent())
        var accessibility = AccessibilityComponent()
        accessibility.isAccessibilityElement = true
        accessibility.label = LocalizedStringResource(stringLiteral: L("3D 더미 환자 몸체"))
        accessibility.value = LocalizedStringResource(stringLiteral: L("핀치해서 바닥 위로 이동"))
        person.findEntity(named: "torso")?.components.set(accessibility)
        apply(progress: 0)
    }
    private func add(_ name: String, mesh: MeshResource, material: SimpleMaterial) {
        let e = ModelEntity(mesh: mesh, materials: [material]); e.name = name; person.addChild(e)
    }
    private func bone(_ name: String, _ a: SIMD3<Float>, _ b: SIMD3<Float>) {
        guard let entity = person.findEntity(named: name) else { return }
        let d = b - a; entity.position = (a + b) / 2; entity.scale.y = simd_length(d)
        entity.orientation = simd_quatf(from: [0, 1, 0], to: simd_normalize(d))
    }
    func apply(progress: Double, posture: DummyPosture = DummyPosture()) {
        let pose = DummyPoseKinematics.sample(progress: progress, posture: posture)
        let p = pose.points
        let hip = p[.pelvis]!, up = pose.torsoRotation.act(SIMD3<Float>(0,1,0))
        person.findEntity(named: "pelvis")?.position = hip
        person.findEntity(named: "pelvis")?.orientation = pose.pelvisRotation
        person.findEntity(named: "torso")?.position = hip + up * 0.24
        person.findEntity(named: "torso")?.orientation = pose.torsoRotation
        for (name,id): (String,JointID) in [("head",.head),("neck",.neck),("handL",.leftWrist),("handR",.rightWrist),("footL",.leftFoot),("footR",.rightFoot)] {
            person.findEntity(named: name)?.position = p[id]!
        }
        for name in ["head","neck"] { person.findEntity(named: name)?.orientation = pose.torsoRotation }
        for (side,wrist,elbow): (String,JointID,JointID) in [("L",.leftWrist,.leftElbow),("R",.rightWrist,.rightElbow)] {
            let hanging = simd_quatf(from: [0,0,1], to: simd_normalize(p[wrist]!-p[elbow]!))
            person.findEntity(named: "hand"+side)?.orientation = simd_slerp(hanging,simd_quatf(angle:0,axis:[0,1,0]),pose.handSupport[wrist] ?? 0)
        }
        for (side,hip,knee,ankle,shoulder,elbow,wrist): (String,JointID,JointID,JointID,JointID,JointID,JointID) in [
            ("L",.leftHip,.leftKnee,.leftAnkle,.leftShoulder,.leftElbow,.leftWrist),
            ("R",.rightHip,.rightKnee,.rightAnkle,.rightShoulder,.rightElbow,.rightWrist)] {
            bone("thigh"+side,p[hip]!,p[knee]!); bone("shin"+side,p[knee]!,p[ankle]!)
            bone("upper"+side,p[shoulder]!,p[elbow]!); bone("fore"+side,p[elbow]!,p[wrist]!)
        }
    }
    /// Read the rendered rig, so debug checks catch missed pose application as well as UI changes.
    private func updatePostureStatus(store: ClinicalStore) {
        let supported = ["L", "R"].filter { store.simulation.posture.armSupport.supports($0) }
        let contactCount = supported.filter { side in
            guard let hand = person.findEntity(named: "hand" + side), let bench = root.findEntity(named: "support-bench") else { return false }
            let handPosition = hand.position(relativeTo:root), benchPosition = bench.position(relativeTo:root)
            let onTop = abs(handPosition.y-DummyBenchGeometry.handHalfThickness-(benchPosition.y+DummyBenchGeometry.size.y/2)) < 0.001
            return onTop && abs(handPosition.x-benchPosition.x) < DummyBenchGeometry.size.x/2-0.05
                && abs(handPosition.z-benchPosition.z) < DummyBenchGeometry.size.z/2-0.06
        }.count
        let grounded = ["L", "R"].allSatisfy { side in
            guard let foot = person.findEntity(named: "foot" + side) else { return false }
            return abs(foot.position(relativeTo: nil).y - 0.045) < 0.001
        }
        let status = "\(store.simulation.posture.armSupport.rawValue) 지지 · 벤치 접촉 \(contactCount)/\(supported.count) · \(grounded ? "발 바닥 고정" : "발 위치 확인 필요")"
        if store.simulation.postureValidationStatus != status { store.simulation.postureValidationStatus = status }
    }
    func attach(_ attachments: RealityViewAttachments, content: RealityViewContent) {
        if let torso = person.findEntity(named: "torso"), var accessibility = torso.components[AccessibilityComponent.self] {
            accessibility.label = LocalizedStringResource(stringLiteral: L("3D 더미 환자 몸체"))
            accessibility.value = LocalizedStringResource(stringLiteral: L("핀치해서 바닥 위로 이동"))
            torso.components.set(accessibility)
        }

        for id in ["gear", "settings"] {
            if let entity = attachments.entity(for: id) {
                panels[id] = entity
                if entity.parent == nil {
                    root.addChild(entity)
                }
            }
        }
    }
    func drag(translation: SIMD3<Float>, store: ClinicalStore) {
        if dragOrigin == nil {
            store.configureDummy { _ in }
            dragOrigin = root.position
        }
        guard let dragOrigin else { return }
        let candidate = dragOrigin + translation
        basePosition = DummyPlacement.constrained(candidate, around: lastHead)
        root.position = basePosition
        store.simulation.offsetX = 0; store.simulation.offsetZ = 0
        let distance = simd_length(SIMD2(basePosition.x - lastHead.x, basePosition.z - lastHead.z))
        store.simulation.placementStatus = String(format: "바닥 고정 · 거리 %.1fm · 이동 범위 1.2~3.5m", distance)
    }
    func endDrag(store: ClinicalStore) { dragOrigin = nil }
    private func scalePanel(_ entity: Entity, width desired: Float) {
        entity.scale = .one
        let width = entity.visualBounds(relativeTo: entity).extents.x
        if width > 0.001 { entity.scale = SIMD3(repeating: desired / width) }
    }
    /// Only the gear and its expanded settings are parented to the patient and follow each move.
    private func placePatientControls(head: SIMD3<Float>) {
        for (id, offset, width): (String, SIMD3<Float>, Float) in [
            ("gear", [-0.55, 1.3, 0.25], 0.18), ("settings", [-1.35, 1.25, 0.25], 1.10)
        ] {
            guard let entity = panels[id] else { continue }
            entity.position = offset
            let world = entity.position(relativeTo: nil)
            entity.setOrientation(simd_quatf(angle: atan2(head.x - world.x, head.z - world.z), axis: [0, 1, 0]), relativeTo: nil)
            scalePanel(entity, width: width)
        }
    }
    private func corners(min: SIMD3<Float>, max: SIMD3<Float>) -> [SIMD3<Float>] {
        [min.x, max.x].flatMap { x in [min.y, max.y].flatMap { y in [min.z, max.z].map { z in SIMD3<Float>(x, y, z) } } }
    }
    private func protectPatient(deviceTransform: simd_float4x4, delta: Double, store: ClinicalStore) {
        let camera = simd_inverse(deviceTransform)
        func inCamera(_ point: SIMD3<Float>) -> SIMD3<Float> {
            let v = camera * SIMD4<Float>(point, 1); return [v.x, v.y, v.z]
        }
        let patient: [PatientClearZone.Region] = person.children.compactMap { part in
            guard let model = part as? ModelEntity, let mesh = model.model?.mesh else { return nil }
            let bounds = mesh.bounds
            let points = corners(min: bounds.min, max: bounds.max).map { inCamera(part.convert(position: $0, to: nil)) }
            guard let projection = PatientClearZone.project(points) else { return nil }
            return PatientClearZone.Region(projection: projection, isCore: ["head", "torso", "pelvis"].contains(part.name))
        }
        var overlapping = false
        // Only patient settings are RealityView attachments; clinical windows never move here.
        for (id, panel) in panels where panel.isEnabled && id != "gear" {
            let b = panel.visualBounds(relativeTo: panel)
            let projected = PatientClearZone.project(corners(min: b.min, max: b.max).map { inCamera(panel.convert(position: $0, to: nil)) })
            let key = "attachment-" + id
            let overlaps = PatientClearZone.mustHide(patient: patient, panel: projected, alreadyFaded: panelOverlaps[key, default: false])
            panelOverlaps[key] = overlaps
            let opacity = PatientClearZone.fade(panelOpacity[id, default: 1], overlapping: overlaps, delta: delta)
            panelOpacity[id] = opacity
            panel.components.set(OpacityComponent(opacity: opacity))
            overlapping = overlapping || overlaps
        }
        if #available(visionOS 26.0, *) {
            var convertedWindows = 0
            for (id, worldCorners) in store.simulation.windowCorners {
                // Convert world reference -> this entity -> scene meters, then camera.
                // A failed conversion restores content instead of trapping an invisible window.
                let local = try? worldCorners.map { point in
                    try root.convert(value: Point3D(x: Double(point.x), y: Double(point.y), z: Double(point.z)), from: .worldReference)
                }
                var overlaps = false
                if let local, local.allSatisfy({ $0.x.isFinite && $0.y.isFinite && $0.z.isFinite }) {
                    convertedWindows += 1
                    let cameraPoints = local.map { point in
                        inCamera(root.convert(position: [Float(point.x), Float(point.y), Float(point.z)], to: nil))
                    }
                    overlaps = PatientClearZone.mustHide(patient: patient, panel: PatientClearZone.project(cameraPoints), alreadyFaded: panelOverlaps[id, default: false])
                }
                panelOverlaps[id] = overlaps
                let opacity = Double(PatientClearZone.fade(Float(store.simulation.windowOpacity[id, default: 1]), overlapping: overlaps, delta: delta))
                if abs(opacity - store.simulation.windowOpacity[id, default: 1]) > 0.001 { store.simulation.windowOpacity[id] = opacity }
                if id == "main" && abs(store.simulation.measurementPanelOpacity - opacity) > 0.002 { store.simulation.measurementPanelOpacity = opacity }
                overlapping = overlapping || overlaps
            }
            let status = convertedWindows == 0 ? "창 좌표 확인 대기 · 일반 창 이동 가능" : (overlapping ? "겹친 창 반투명" : "환자 영역 비움")
            if store.simulation.windowProtectionStatus != status { store.simulation.windowProtectionStatus = status }
        } else { store.simulation.windowProtectionStatus = "일반 창 자동 반투명은 visionOS 26 이상에서 지원" }
        if store.simulation.panelsHiddenForPatient != overlapping {
            store.simulation.panelsHiddenForPatient = overlapping
            if overlapping { store.simulation.occlusionAvoidanceCount += 1 }
        }
    }

    func stop() { session?.stop(); session = nil }
    func run(store: ClinicalStore) async {
        store.patientSpaceOpen = true
        revision = -1
        root.isEnabled = false
        let tracking = SpatialTrackingRuntime(); session = tracking
        let provider = tracking.world
        if WorldTrackingProvider.isSupported {
            do { try await tracking.start(); store.simulation.trackingStatus = "기기 방향 추적 준비 중" }
            catch { store.simulation.trackingStatus = "추적 불가 · 더미 선택 또는 수동 인식 사용" }
        } else { store.simulation.trackingStatus = "기기 추적 미지원 · 더미 선택으로 인식" }
        var last = CACurrentMediaTime()
        var initialTrackingTime = 0.0
        while !Task.isCancelled {
            let time = CACurrentMediaTime(); let delta = time - last; last = time
            await tracking.update(store:store)
            store.simulation.preview(delta: delta)
            apply(progress: store.simulation.progress, posture: store.simulation.posture)
            if provider.state == .running, let device = provider.queryDeviceAnchor(atTimestamp: time), device.isTracked {
                // ARKit can briefly return the preceding session's origin while starting.
                // Place once after tracking settles, then leave the patient world-anchored.
                initialTrackingTime += min(delta, 0.1)
                if initialTrackingTime < 0.8 {
                    try? await Task.sleep(for: .milliseconds(20))
                    continue
                }
                root.isEnabled = true
                let m = device.originFromAnchorTransform
                store.spatialCamera = m
                let head = SIMD3<Float>(m.columns.3.x, m.columns.3.y, m.columns.3.z)
                lastHead = head
                let forward = -SIMD3<Float>(m.columns.2.x, m.columns.2.y, m.columns.2.z)
                let horizontalVector = SIMD3<Float>(forward.x, 0, forward.z)
                let horizontal = simd_length(horizontalVector) > 0.1 ? simd_normalize(horizontalVector) : SIMD3<Float>(0, 0, -1)
                let right = simd_normalize(simd_cross(horizontal, SIMD3<Float>(0, 1, 0)))
                if revision != store.placementRevision {
                    // Leave room for the native list window and the patient's full standing bounds.
                    basePosition = head + horizontal * 2.7 - right * 1.75; basePosition.y = 0
                    placementRight = right
                    baseYaw = atan2(head.x - basePosition.x, head.z - basePosition.z)
                    revision = store.placementRevision
                }
                root.position = basePosition + placementRight * Float(store.simulation.offsetX) + simd_cross(placementRight, SIMD3<Float>(0, 1, 0)) * Float(store.simulation.offsetZ)
                root.orientation = simd_quatf(angle: baseYaw + Float(store.simulation.yawDegrees) * .pi / 180, axis: [0, 1, 0])
                store.simulation.worldTransform = root.transformMatrix(relativeTo:nil)
                let bounds = person.visualBounds(relativeTo:nil)
                store.simulatedPatientBounds = ReplayBounds(low:bounds.min-SIMD3(repeating:0.12),high:bounds.max+SIMD3(repeating:0.12))
                if !store.simulation.running { store.simulation.publishPose() }
                store.updateViewpoint(m,delta:delta)
                headGuide.update(camera:m,frame:store.poseTrackingReady ? store.latestPose:nil,mode:store.patientGuideMode,attention:store.guideAttention,delta:delta,adjustment:store.guideDisplayAdjustment,revision:store.guideDisplayRevision)
                skeleton.update(store.patientOverlayVisible && store.poseTrackingReady ? store.latestPose : nil)
                panels["settings"]?.isEnabled = store.simulation.settingsExpanded
                placePatientControls(head: head)
                updatePostureStatus(store: store)
                protectPatient(deviceTransform: m, delta: delta, store: store)
                let status = store.simulation.trackingInterrupted ? "인식 끊김 테스트 중" : "기기 방향 추적 중 · 중앙 가이드"
                if store.simulation.trackingStatus != status { store.simulation.trackingStatus = status }
            } else {
                headGuide.root.isEnabled = false; skeleton.root.isEnabled = false
                store.spatialCamera = nil
                store.viewpointLost()
            }
            try? await Task.sleep(for: .milliseconds(20))
        }
        tracking.stop(); store.spatialCamera = nil; store.simulatedPatientBounds = nil
        store.replayFloors = []; store.replayObstacles = []
    }
}
#endif
