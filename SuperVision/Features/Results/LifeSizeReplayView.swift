//
//  LifeSizeReplayView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import SwiftUI
import RealityKit
import Spatial
import QuartzCore

/// A companion in the existing mixed space, sharing world coordinates with the patient.
struct LifeSizeReplayView: View {
    var store: ClinicalStore
    @State private var scene = FloorReplayRenderer()
    var body: some View {
        RealityView { content, attachments in
            content.add(scene.root)
            scene.attach(attachments, content:content)
        } update: { content, attachments in
            scene.attach(attachments, content:content)
        } attachments: {
            Attachment(id:"floor-replay-controls") {
                if store.replay.lifeSizeOpen {
                    VStack(spacing:12) {
                        Text(L("관절 기록 · 실제 크기 1:1")).font(.headline)
                        Text(store.replay.wholeSession ? L("전체") : L("\(store.replay.selectedRep)회 동작"))
                            .accessibilityIdentifier("lifeSizeReplayScope")
                        HStack(spacing:12) {
                            Button { store.replay.toggle() } label: {
                                Label(store.replay.playing ? L("일시정지") : L("재생"),systemImage:store.replay.playing ? "pause.fill":"play.fill")
                            }.disabled(!store.replay.available).accessibilityIdentifier("lifeSizeReplayPlay")
                            Button(L("처음"),systemImage:"backward.end.fill") { store.replay.restart() }
                                .accessibilityIdentifier("lifeSizeReplayRestart")
                            Button(L("닫기"),systemImage:"xmark") { store.replay.closeLifeSize() }
                                .accessibilityIdentifier("closeLifeSizeReplay")
                        }
                        Text("\(store.replay.position.secondsText) / \(store.replay.duration.secondsText)")
                            .monospacedDigit().accessibilityIdentifier("lifeSizeReplayTime")
                        Text(L("잡아서 이동 · 두 손으로 회전")).font(.caption)
                    }.padding(18).frame(width:330).glassBackgroundEffect()
                        .buttonStyle(.bordered).controlSize(.large)
                }
            }
        }
        .gesture(DragGesture(minimumDistance:8).targetedToEntity(scene.stage).onChanged { value in
            scene.move(translation:value.convert(value.translation3D,from:.local,to:.scene),store:store)
        }.onEnded { _ in scene.endMove() })
        .simultaneousGesture(RotateGesture3D(constrainedToAxis:.y).targetedToEntity(scene.stage).onChanged { value in
            scene.rotate(radians:Float(value.rotation.angle.radians))
        }.onEnded { _ in scene.endRotation() })
        .task {
            var last = CACurrentMediaTime()
            while !Task.isCancelled {
                let now = CACurrentMediaTime()
                scene.update(store:store,delta:now-last); last = now
                try? await Task.sleep(for:.milliseconds(20))
            }
        }
        .onDisappear { if !store.spatialTransitioning { store.replay.closeLifeSize() } }
    }
}

@MainActor private final class FloorReplayRenderer {
    let root = Entity(), stage = Entity()
    private let skeleton = PoseSkeletonRenderer()
    private let footprint = ModelEntity()
    private var panel: Entity?
    private var placement: ReplayPlacement?
    private var revision = -1
    private var opacity: Float = 1
    private var dragOrigin: SIMD3<Float>?
    private var rotationOrigin: Float?

    init() {
        root.addChild(stage); stage.addChild(skeleton.root); stage.addChild(footprint)
        stage.components.set(InputTargetComponent())
        stage.components.set(HoverEffectComponent())
        var material = UnlitMaterial(color:.cyan.withAlphaComponent(0.12))
        material.blending = .transparent(opacity:0.12)
        footprint.model = ModelComponent(mesh:.generatePlane(width:0.9,depth:0.9),materials:[material])
        footprint.position.y = 0.004
        root.isEnabled = false
    }
    func attach(_ attachments: RealityViewAttachments, content: RealityViewContent) {
        if let entity = attachments.entity(for:"floor-replay-controls") {
            panel = entity
            if entity.parent == nil { root.addChild(entity) }
        }
    }
    func update(store: ClinicalStore, delta: Double) {
        let replay = store.replay
        guard replay.lifeSizeOpen, replay.available, let camera = store.spatialCamera else {
            root.isEnabled = false; placement = nil; revision = -1; return
        }
        if revision != replay.placementRevision {
            placement = nil; revision = replay.placementRevision; opacity = 1
        }
        guard let recording = replay.recording else { root.isEnabled = false; return }
        let take = replay.takeBounds
        if placement == nil {
            placement = ReplayPlacementPolicy.initial(camera:camera,floors:store.replayFloors,take:take,
                patient:store.replayPatientBounds,obstacles:store.replayObstacles)
        }
        guard let placement else {
            root.isEnabled = false
            if !store.replayFloors.isEmpty, replay.placementStatus != "비어 있는 바닥을 바라보고 다시 열어주세요" {
                replay.placementStatus = "비어 있는 바닥을 바라보고 다시 열어주세요"
            }
            return
        }
        root.isEnabled = true
        stage.position = placement.ground
        stage.orientation = simd_quatf(angle:placement.yaw,axis:[0,1,0])
        stage.scale = .one
        let body = ReplayPlacementPolicy.body(at:placement.ground,take:take)
        stage.components.set(CollisionComponent(shapes:[.generateBox(size:[body.high.x-body.low.x,body.high.y-body.low.y,body.high.z-body.low.z]).offsetBy(translation:[0,(body.high.y-body.low.y)/2,0])]))
        if let frame = recording.sample(at:replay.position) {
            skeleton.update(recording.normalized(frame))
            skeleton.root.position = [-take.center.x,-take.low.y,-take.center.z]
            skeleton.root.scale = .one
        }
        let panelBounds = ReplayPlacementPolicy.panelBounds(at:placement.panel,camera:camera)
        let floorStillValid = store.replayFloors.contains { $0.contains(body) }
        let uncertain = !store.dummyEnabled && store.hasPoseSource && !store.poseTrackingReady
        let obscured = !floorStillValid || uncertain || ReplayPlacementPolicy.obscures(body,patient:store.replayPatientBounds,camera:camera)
            || ReplayPlacementPolicy.obscures(panelBounds,patient:store.replayPatientBounds,camera:camera)
            || ReplayPlacementPolicy.obscures(panelBounds,patient:body,camera:camera)
            || store.replayObstacles.contains { body.intersects($0,margin:0.12) }
        opacity = ReplayPlacementPolicy.opacity(opacity,obscured:obscured,delta:delta)
        root.components.set(OpacityComponent(opacity:opacity))
        if opacity < 0.15 { stage.components.remove(InputTargetComponent.self) }
        else if opacity > 0.8 { stage.components.set(InputTargetComponent()) }
        panel?.position = placement.panel
        panel?.scale = SIMD3(repeating:1.6)
        let head = camera.columns.3
        panel?.orientation = simd_quatf(angle:atan2(head.x-placement.panel.x,head.z-placement.panel.z),axis:[0,1,0])
        let nextStatus = obscured ? "환자 시야 보호 · 재생 표시 숨김" : "바닥 배치 완료 · 실제 크기 1:1"
        if replay.placementStatus != nextStatus { replay.placementStatus = nextStatus }
        if obscured { replay.pause() }
    }
    func move(translation: SIMD3<Float>, store: ClinicalStore) {
        guard let current = placement, let camera = store.spatialCamera else { return }
        if dragOrigin == nil { dragOrigin = current.ground }
        let proposed = (dragOrigin ?? current.ground) + SIMD3(translation.x,0,translation.z)
        if var next = ReplayPlacementPolicy.placement(near:proposed,camera:camera,floors:store.replayFloors,
            take:store.replay.takeBounds,patient:store.replayPatientBounds,obstacles:store.replayObstacles) {
            next.yaw = current.yaw; placement = next
        }
    }
    func endMove() { dragOrigin = nil }
    func rotate(radians: Float) {
        guard var current = placement else { return }
        if rotationOrigin == nil { rotationOrigin = current.yaw }
        current.yaw = (rotationOrigin ?? current.yaw) + radians; placement = current
    }
    func endRotation() { rotationOrigin = nil }
}
